using Avalonia.Threading;
using System.Text;

using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Conversation;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private ConversationPendingSnapshot? pendingConversation;
    private IReadOnlyList<ConversationPendingTurn> pendingConversationTurns = [];
    private ConversationPendingTurn? selectedPendingConversation;
    private bool changingPendingConversation;
    private HostRequest? unconfirmedRequest;
    private ConversationPendingClearReview? pendingClearReview;
    private string pendingClearText = string.Empty;
    public string PendingClearText => !closed && access.CanInspect ? pendingClearText : string.Empty;
    public bool CanReviewPendingClear => CanRefreshPendingConversation && access.CanControl && selected?.Authority.IsActive == true;
    public bool CanConfirmPendingClear => CanReviewPendingClear && pendingClearReview is not null;
    public bool CanDiscardPendingClear => !changingPendingConversation && pendingClearReview is not null;
    private ConversationPendingSnapshot? CurrentPending => pendingConversation is { } snapshot
        && !closed && access.CanInspect && snapshot.ControlRevision == access.ControlRevision
        && snapshot.Session == selected?.Authority.SessionId
        && (snapshot.DispatchControl is null || snapshot.DispatchControl.Target.Authority == selected.Authority)
        ? snapshot : null;
    public IReadOnlyList<ConversationPendingTurn> PendingConversationTurns => CurrentPending is null ? [] : pendingConversationTurns;
    public bool HasWaitingMessages => PendingConversationTurns.Count != 0;
    private bool UncertainCopilotReply => ObservedConversationMessages.Any(message =>
        message is { Outcome: ModelTurnOutcome.Unknown, Execution.Selection.Provider: ModelProviderIdentity.Copilot })
        || independentMessageAdmission is not null;
    private bool DispatchBlocked => conversationHeld || conversationSourceHeld || UncertainCopilotReply
        || runningConversation?.Phase == ConversationExecutionPhase.Unconfirmed;
    public bool ShowsPendingConversation => HasWaitingMessages || PendingClearText.Length != 0
        || !DispatchBlocked && CurrentPending is { Paused: true } or { ManualHoldReason: ConversationDispatchHoldReason.OriginalUser }
            or { DispatchControl: null };
    public ConversationPendingTurn? SelectedPendingConversation
    {
        get => selectedPendingConversation;
        set
        {
            var exact = value is not null && PendingConversationTurns.Any(item => ReferenceEquals(item, value)) ? value : null;
            if (ReferenceEquals(exact, selectedPendingConversation)) { return; }
            selectedPendingConversation = exact;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanCancelPendingConversation));
        }
    }
    public string PendingConversationStatus => CurrentPending switch
    {
        null => "Refresh to see messages waiting to send.",
        { DispatchControl: null } => "Earlier work is still finishing; queue controls are unavailable.",
        _ when DispatchBlocked => "Waiting messages are held while this conversation is unconfirmed.",
        { Paused: true, ManualHoldReason: ConversationDispatchHoldReason.OriginalUser } =>
            "Sending is held. Check waiting messages before choosing Resume after a problem and Resume sending. Waiting messages may start, but the failed request won't repeat.",
        { Paused: true } => HasWaitingMessages
            ? "Sending is held. Check waiting messages before choosing Resume after a problem. They may start, but the failed request won't repeat."
            : "Sending is held. Choose Resume after a problem to send a new message. This won't resend the last request.",
        { ManualHoldReason: ConversationDispatchHoldReason.OriginalUser } => "Manual hold: choose Resume sending to lift it. Waiting messages may start.",
        _ => "Queued: " + PendingConversationTurns.Count + (PendingConversationTurns.Count == 1 ? " message" : " messages") + " waiting to send.",
    };
    public bool ShowsPendingRefresh => HasWaitingMessages || CurrentPending is not { Paused: true, DispatchControl: not null };
    public bool CanRefreshPendingConversation => CanReadConversation && !changingPendingConversation;
    public bool CanCancelPendingConversation => CanRefreshPendingConversation && access.CanControl
        && selectedPendingConversation is not null && PendingConversationTurns.Contains(selectedPendingConversation);
    public bool CanResumePendingConversation => CanRefreshPendingConversation && access.CanControl && !DispatchBlocked
        && selected?.Authority.IsActive == true && CurrentPending is { Paused: true, DispatchControl: not null };
    public bool CanHoldConversationDispatch => CanRefreshPendingConversation && access.CanControl && !DispatchBlocked
        && selected?.Authority.IsActive == true && CurrentPending is { Paused: false, ManualHoldReason: ConversationDispatchHoldReason.None } snapshot
        && snapshot.DispatchControl?.Target == selected;
    public bool CanReleaseConversationDispatch => CanRefreshPendingConversation && access.CanControl && !DispatchBlocked
        && selected?.Authority.IsActive == true && CurrentPending is { ManualHoldReason: ConversationDispatchHoldReason.OriginalUser } snapshot
        && snapshot.DispatchControl?.Target == selected;

    private Func<PromptSubmissionDefaults?> promptSubmissionDefaults = static () => PromptSubmissionDefaults.Default;
    internal bool EnterSubmitsPrompt => promptSubmissionDefaults()?.EnterSubmits == true;

    /// <summary>Binds the confirmed device defaults; a null result refuses default submission until Settings is repaired.</summary>
    internal void BindPromptSubmissionDefaults(Func<PromptSubmissionDefaults?> defaults) => promptSubmissionDefaults = defaults;

    private async Task SubmitOrdinaryConversationAsync(bool localAnswer, PromptSubmissionMode mode)
    {
        if (!CanSubmitConversation) { return; }
        var target = RequireSelected();
        var body = composerBody;
        var independent = CurrentContinuation;
        var buffer = composerBufferRevision;
        var control = access.ControlRevision;
        var epoch = selectionEpoch;
        var token = lifetime.Token;
        var sourceAccepted = false;
        bool SourceLive() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control
            && (sourceAccepted || selected == target && selectionEpoch == epoch);
        bool PresentLive() => SourceLive() && selected == target && selectionEpoch == epoch;
        var released = false;
        var automatic = CaptureAutomaticDetails();
        var questionPresenter = QuestionPresenter;
        async Task<ConversationQuestionPresentation> PresentQuestion(HostRequest request, HostRevision generation,
            Kora.Core.Interaction.QuestionSpec spec, DateTimeOffset expiry, Func<bool> admitted, CancellationToken cancellation)
        {
            return await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (!SourceLive() || !admitted() || cancellation.IsCancellationRequested
                    || request.SessionId != target.Authority.SessionId || generation != target.Authority.Generation
                    || request.Origin != RequestOrigin.LocalUi)
                { throw new OperationCanceledException("Original ordinary clarification admission changed.", cancellation); }
                sourceAccepted = true;
                if (selected == target && composerBufferRevision == buffer && string.Equals(composerBody, body, StringComparison.Ordinal))
                { composerBody = string.Empty; }
                RememberUnsent();
                conversationBusy = false;
                busy = false;
                released = true;
                Notify();
                return await questionPresenter!(request, generation, spec, expiry, admitted, cancellation);
            });
        }
        conversationBusy = true;
        busy = true;
        Notify();
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        try
        {
            var submitted = await conversation!.SubmitQueuedAsync(target, body, SourceLive, token, localAnswer: localAnswer,
                questionPresenter: localAnswer || questionPresenter is null ? null : PresentQuestion, mode: mode,
                continuation: independent);
            if (!PresentLive()) { throw new OperationCanceledException("Original private submission presentation changed."); }
            sourceAccepted = true;
            if (composerBufferRevision == buffer && string.Equals(composerBody, body, StringComparison.Ordinal))
            { composerBody = string.Empty; }
            RememberUnsent();
            if (submitted.Position == 0) { BindAutomaticDetails(submitted.Receipt.Message, automatic); }
            if (PublishConversationCompletion(submitted.Receipt.Message))
            {
                if (submitted.Receipt.Message.Outcome is not null) { PresentTerminalConversationStatus(submitted.Receipt); }
                else if (submitted.Stop == ConversationStopOutcome.NotStopped)
                {
                    // The running answer continues first, so this stays visible rather than routine.
                    conversationStatus = $"Your message is queued, but {AssistantNameDisplay.Current.Name} couldn't stop the current answer. "
                        + "That answer finishes first; choose Stop to cancel it.";
                }
                else
                {
                    var accepted = submitted.Stop == ConversationStopOutcome.Stopped
                        ? "Stopping the current answer. Your message is next."
                        : submitted.Position > 0
                            ? "Your message is queued."
                            : "Preparing your message.";
                    // Running and queued work has its own visible status and queue; this receipt is routine.
                    SetRoutineConversationStatus(accepted);
                }
            }
            await PresentAutomaticDetailsAsync(submitted.Receipt.Message);
            conversationBusy = false;
            busy = false;
            released = true;
            Notify();
            if (submitted.Position == 0)
            {
                var completed = (await submitted.Completion.WaitAsync(token)).RequireReceipt();
                if (PresentLive() && PublishConversationCompletion(completed.Message))
                {
                    PresentTerminalConversationStatus(completed);
                }
                if (PresentLive()) { await PresentAutomaticDetailsAsync(completed.Message); }
            }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            if (PresentLive())
            {
                if (exception is ConversationSubmissionUnconfirmedException unconfirmed) { HoldUnconfirmedConversation(unconfirmed); }
                else
                {
                    SetConversationFailure(exception switch
                    {
                        ConversationCredentialException => "Not sent. Remove possible passwords or keys from the message.",
                        ConversationCapacityException => "Not sent. This conversation has reached its message limit. Start a new chat.",
                        SessionConversationService.SubmissionTargetChangedException => "Not sent. This conversation changed. Select it again to check its current state. Your text is still here.",
                        ISessionConversationStore.PermissionChangedException => "Not sent. Review the current permissions for this chat.",
                        _ => "Kora couldn't confirm this request. Check this chat and its waiting messages before sending again.",
                    });
                }
            }
            else if (!sourceAccepted && !closed && access.CanInspect && access.ControlRevision == control && selected == target)
            {
                conversationHeld = true;
                conversationStatus = $"You changed sessions before {AssistantNameDisplay.Current.Name} finished sending. The message is kept with its original session; check that conversation before sending again.";
                RememberUnsent();
            }
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        }
        finally
        {
            if (!released) { conversationBusy = false; busy = false; }
            Notify();
        }
    }

    private const string UnconfirmedSend = "Kora couldn't confirm whether this request finished. Sending is blocked to avoid a duplicate. Choose Reload messages to see the latest saved result.";

    private void HoldUnconfirmedConversation(ConversationSubmissionUnconfirmedException failure)
    {
        conversationHeld = true;
        unconfirmedRequest = failure.Request;
        RememberUnsent();
        SetConversationFailure(UnconfirmedSend);
    }

    // Only the host's own recovery sentences are kept, never the message they describe.
    private string? statusRecoveryShown;
    private string? statusRecoveryThroughWorkbench;
    private long statusRecoveryRevision;

    // Every writer assigns the status once, straight after this call, so the recovery sentence belongs only to the next revision.
    private string TerminalConversationStatus(ConversationSubmissionReceipt receipt)
    {
        completedClarifications.UnionWith(receipt.Clarifications);
        statusRecoveryShown = null;
        statusRecoveryThroughWorkbench = null;
        if (receipt.Message.AssistantResponse is not null) { return $"{AssistantNameDisplay.Current.Name} answered your message."; }
        var shown = ConversationMessageStatus.Describe(receipt.Message);
        statusRecoveryShown = shown;
        statusRecoveryThroughWorkbench = ConversationMessageStatus.Describe(receipt.Message, ConversationActivityRoute.ThroughWorkbench);
        statusRecoveryRevision = Interlocked.Read(ref conversationStatusRevision) + 1;
        return shown;
    }

    /// <summary>
    /// Shows <paramref name="status"/> for a presenter. Only the recovery sentence written into the current status is reworded;
    /// an older, newer or different status is shown unchanged.
    /// </summary>
    internal string RouteConversationStatus(string status, ConversationActivityRoute route) =>
        route == ConversationActivityRoute.ThroughWorkbench
            && Interlocked.Read(ref conversationStatusRevision) == statusRecoveryRevision
            && string.Equals(status, conversationStatus, StringComparison.Ordinal)
            ? ConversationMessageStatus.ForRoute(status, statusRecoveryShown, statusRecoveryThroughWorkbench)
            : status;

    /// <summary>Only an answer without additional context or one-message output feedback is routine.</summary>
    private void PresentTerminalConversationStatus(ConversationSubmissionReceipt receipt, string suffix = "")
    {
        var terminal = TerminalConversationStatus(receipt) + suffix;
        if (receipt.Message.AssistantResponse is not null
            && receipt.HistoryUsage is { } history && (history.Omitted > 0 || history.Ineligible > 0))
        {
            conversationStatus = terminal + " Some earlier context was left out: "
                + history.Omitted.ToString(System.Globalization.CultureInfo.InvariantCulture) + " messages to fit the input limit and "
                + history.Ineligible.ToString(System.Globalization.CultureInfo.InvariantCulture) + " unavailable messages. "
                + "Use Review earlier messages for a follow-up to choose the context explicitly.";
            return;
        }
        if (receipt.Message.AssistantResponse is null) { SetConversationFailure(terminal); }
        else if (suffix.Length != 0) { conversationStatus = terminal; }
        else { SetRoutineConversationStatus(terminal); }
    }

    private void PresentSubmittedConversation(SessionWorkspaceEntry target, ConversationTurnCompletion completion)
    {
        var control = access.ControlRevision;
        var epoch = selectionEpoch;
        var source = selected;
        void Present()
        {
            if (!closed && access.CanInspect && target.Authority.SessionId != selected?.Authority.SessionId)
            {
                RememberAttentionSession(target);
                MarkAttention(target.Authority.SessionId, CompletionAttention(completion));
                return;
            }
            if (closed || !access.CanInspect || access.ControlRevision != control || selectionEpoch != epoch
                || selected != source || source != target) { return; }
            if (completion.Receipt is { } receipt)
            {
                if (completedConversationMessage == receipt.Message
                    || conversationPage?.Messages.Any(message => message == receipt.Message) == true) { return; }
                if (!PublishConversationCompletion(receipt.Message)) { return; }
                PresentTerminalConversationStatus(receipt);
            }

            else if (completion.Failure is ConversationSubmissionUnconfirmedException failure)
            {
                HoldUnconfirmedConversation(failure);
            }
            NotifyConversation();
        }
        if (Dispatcher.UIThread.CheckAccess()) { Present(); }
        else { conversationDispatcher.Post(Present); }
    }

    internal static SessionAttentionReason CompletionAttention(ConversationTurnCompletion completion) =>
        completion.Receipt?.Message is not { } message || completion.Failure is not null
            || message.Outcome is null or ModelTurnOutcome.Unknown
            ? SessionAttentionReason.Unconfirmed
            : message.Outcome == ModelTurnOutcome.Succeeded && message.AssistantResponse is not null
                ? SessionAttentionReason.Reply
                : message.Outcome == ModelTurnOutcome.Cancelled
                    ? SessionAttentionReason.Cancelled : SessionAttentionReason.Failed;

    private void PresentPendingConversation(ConversationPendingSnapshot snapshot)
    {
        var control = access.ControlRevision;
        var epoch = selectionEpoch;
        var source = selected;
        void Present()
        {
            if (closed || !access.CanInspect || access.ControlRevision != control || snapshot.ControlRevision != control
                || selectionEpoch != epoch || selected != source || snapshot.Session != source?.Authority.SessionId
                || snapshot.Session != selected?.Authority.SessionId
                || pendingConversation is { } prior && prior.Session == snapshot.Session && prior.Revision > snapshot.Revision) { return; }
            var changed = pendingConversation?.DispatchControl != snapshot.DispatchControl;
            pendingConversation = snapshot;
            pendingConversationTurns = [.. snapshot.Turns.Where(item => item.Phase == ConversationPendingPhase.Pending
                && item.Submission.Message.Generation == selected.Authority.Generation)];
            selectedPendingConversation = null;
            if (changed) { CheckContinuation(); }
            NotifyPendingConversation();
            OnPropertyChanged(nameof(CanSubmitConversation));
        }
        if (Dispatcher.UIThread.CheckAccess()) { Present(); }
        else { conversationDispatcher.Post(Present); }
    }

    public Task RefreshPendingConversationAsync() => ChangePendingConversationAsync(async (target, live) =>
    {
        var snapshot = await conversation!.ReadPendingConversationAsync(target, live, lifetime.Token);
        if (live()) { PresentPendingConversation(snapshot); }
    });
    public Task CancelPendingConversationAsync() => ChangePendingConversationAsync(async (target, live) =>
    {
        if (CurrentPending is not { } snapshot || selectedPendingConversation is not { } exact)
        { throw new InvalidOperationException("Select an actual submitted pending request before cancelling."); }
        await conversation!.CancelPendingConversationAsync(target, exact, snapshot.Revision, live, lifetime.Token);
    });
    public Task ResumePendingConversationAsync() => ChangePendingConversationAsync(async (target, live) =>
    {
        if (DispatchBlocked || CurrentPending is not { Paused: true, DispatchControl: not null } snapshot)
        { throw new InvalidOperationException("Choose Refresh before resuming."); }
        await conversation!.ResumePendingConversationAsync(target, snapshot.Revision, live, lifetime.Token);
    });
    public Task HoldConversationDispatchAsync() => ChangeManualDispatchAsync(ConversationDispatchHoldReason.OriginalUser);
    public Task ReleaseConversationDispatchAsync() => ChangeManualDispatchAsync(ConversationDispatchHoldReason.None);

    private Task ChangeManualDispatchAsync(ConversationDispatchHoldReason reason) => ChangePendingConversationAsync(async (target, live) =>
    {
        var exact = CurrentPending?.DispatchControl;
        if (DispatchBlocked || exact is null || exact.Target != target)
        { throw new InvalidOperationException("Refresh this exact conversation before changing its manual hold."); }
        var snapshot = await conversation!.SetManualDispatchHoldAsync(exact, reason, live, lifetime.Token);
        if (live()) { PresentPendingConversation(snapshot); }
    });

    public Task ReviewPendingClearAsync() => ChangePendingConversationAsync(async (target, live) =>
    {
        DiscardPendingClear();
        var composer = composerBufferRevision;
        var review = await conversation!.ReviewPendingClearAsync(target, RequestOrigin.LocalUi,
            () => live() && composer == composerBufferRevision, lifetime.Token);
        if (!live()) { conversation.DiscardPendingClearReview(review); return; }
        pendingClearReview = review;
        pendingClearText = Encoding.UTF8.GetString(SessionCommandResult.Serialize(
            new("review", SessionConversationService.PendingClearImpact) { PendingClearReview = review.Snapshot }));
    });

    public Task ConfirmPendingClearAsync() => ChangePendingConversationAsync(async (_, live) =>
    {
        var review = pendingClearReview ?? throw new InvalidOperationException("Review ALL current pending requests before confirming Clear pending only.");
        pendingClearReview = null;
        var result = await conversation!.ConfirmPendingClearAsync(review, live, lifetime.Token);
        if (live())
        {
            pendingClearText = Encoding.UTF8.GetString(SessionCommandResult.Serialize(
                new(result.Outcome, $"Result for each message. Messages {AssistantNameDisplay.Current.Name} isn't sure about may still be waiting.")
                { PendingClearResult = result }));
        }
    });

    public void DiscardPendingClear()
    {
        if (pendingClearReview is { } review) { conversation!.DiscardPendingClearReview(review); }
        pendingClearReview = null;
        pendingClearText = string.Empty;
        NotifyPendingConversation();
    }

    private async Task ChangePendingConversationAsync(Func<SessionWorkspaceEntry, Func<bool>, Task> operation)
    {
        if (!CanRefreshPendingConversation) { return; }
        var target = RequireSelected();
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        bool Live() => !closed && access.CanInspect && access.ControlRevision == control && selected == target && selectionEpoch == epoch;
        changingPendingConversation = true;
        NotifyPendingConversation();
        try { await operation(target, Live); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            if (Live()) { conversationStatus = "The waiting-message change could not be confirmed. Refresh the conversation and inspect each message before another change."; }
        }
        finally { changingPendingConversation = false; NotifyConversation(); }
    }

    private void NotifyPendingConversation()
    {
        foreach (var name in new[] { nameof(PendingConversationTurns), nameof(HasWaitingMessages), nameof(ShowsPendingConversation),
            nameof(SelectedPendingConversation), nameof(PendingConversationStatus),
            nameof(CanRefreshPendingConversation), nameof(ShowsPendingRefresh), nameof(CanCancelPendingConversation), nameof(CanResumePendingConversation),
            nameof(PendingClearText), nameof(CanReviewPendingClear), nameof(CanConfirmPendingClear), nameof(CanDiscardPendingClear),
            nameof(CanHoldConversationDispatch), nameof(CanReleaseConversationDispatch) })
        { OnPropertyChanged(name); }
    }
}
