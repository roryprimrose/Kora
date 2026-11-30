using Avalonia.Threading;
using System.Text;

using Kora.Application.Hosting;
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
    private ConversationPendingClearReview? pendingClearReview;
    private string pendingClearText = string.Empty;
    public string PendingClearText => !closed && access.CanInspect ? pendingClearText : string.Empty;
    public bool CanReviewPendingClear => CanRefreshPendingConversation && access.CanControl && selected?.Authority.IsActive == true;
    public bool CanConfirmPendingClear => CanReviewPendingClear && pendingClearReview is not null;
    public bool CanDiscardPendingClear => !changingPendingConversation && pendingClearReview is not null;
    public IReadOnlyList<ConversationPendingTurn> PendingConversationTurns => pendingConversation is { } snapshot
        && !closed && access.CanInspect && snapshot.Session == selected?.Authority.SessionId
        ? pendingConversationTurns : [];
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
    public string PendingConversationStatus => pendingConversation is { } snapshot && access.CanInspect && !closed
        ? snapshot.DispatchControl is null
            ? "Earlier work is still finishing; queue controls are unavailable."
            : (snapshot.ManualHoldReason == ConversationDispatchHoldReason.OriginalUser
            ? "Manual hold: queued messages won't start until you release it. "
            : string.Empty) + (snapshot.Paused
            ? "Sending is held after a failure or stop. Resume to continue."
            : "Queued: " + PendingConversationTurns.Count + (PendingConversationTurns.Count == 1 ? " message" : " messages") + " waiting to send.")
        : "Refresh submitted work for this exact conversation. Unsent input is not queued.";
    public bool CanRefreshPendingConversation => CanReadConversation && !changingPendingConversation;
    public bool CanCancelPendingConversation => CanRefreshPendingConversation && access.CanControl
        && selectedPendingConversation is not null && PendingConversationTurns.Contains(selectedPendingConversation);
    public bool CanResumePendingConversation => CanRefreshPendingConversation && access.CanControl && pendingConversation?.Paused == true;
    public bool CanHoldConversationDispatch => CanRefreshPendingConversation && access.CanControl
        && selected?.Authority.IsActive == true && pendingConversation?.DispatchControl?.Target == selected
        && pendingConversation.ManualHoldReason == ConversationDispatchHoldReason.None;
    public bool CanReleaseConversationDispatch => CanRefreshPendingConversation && access.CanControl
        && selected?.Authority.IsActive == true && pendingConversation?.DispatchControl?.Target == selected
        && pendingConversation.ManualHoldReason == ConversationDispatchHoldReason.OriginalUser;

    private Func<PromptSubmissionDefaults?> promptSubmissionDefaults = static () => PromptSubmissionDefaults.Default;

    /// <summary>Binds the confirmed device defaults; a null result refuses default submission until Settings is repaired.</summary>
    internal void BindPromptSubmissionDefaults(Func<PromptSubmissionDefaults?> defaults) => promptSubmissionDefaults = defaults;

    private async Task SubmitOrdinaryConversationAsync(bool localAnswer, PromptSubmissionMode mode)
    {
        if (!CanSubmitConversation) { return; }
        var target = RequireSelected();
        var body = composerBody;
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
                if (composerBufferRevision == buffer && string.Equals(composerBody, body, StringComparison.Ordinal))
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
                questionPresenter: localAnswer || questionPresenter is null ? null : PresentQuestion, mode: mode);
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
                    conversationStatus = "Message accepted at position " + submitted.Position + ", but the running answer could not be stopped. "
                        + "It continues first; use Stop to cancel it.";
                }
                else
                {
                    var accepted = submitted.Stop == ConversationStopOutcome.Stopped
                        ? "Stopping the running answer. This message runs next; any later queued messages keep their order."
                        : submitted.Position > 0
                            ? "Submitted and queued at position " + submitted.Position + ". Original request retained; no provider execution yet."
                            : "Original request accepted. Running or waiting for admitted resources; another ordinary request may now be submitted.";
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
                conversationHeld |= exception is ConversationSubmissionUnconfirmedException;
                conversationStatus = "Submission unconfirmed: " + exception.Message
                    + " Unsent input is preserved unless real acceptance was confirmed. Inspect exact retained requests; never retry automatically.";
            }
            else if (!sourceAccepted && !closed && access.CanInspect && access.ControlRevision == control && selected == target)
            {
                conversationHeld = true;
                conversationStatus = "The original selection changed during admission; its memory draft remains held, never retargeted. Inspect exact receipts.";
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

    private static string TerminalConversationStatus(ConversationSubmissionReceipt receipt) =>
        "Original user message retained exactly | HOST " + receipt.Message.Outcome + " / " + receipt.Message.Reason
        + " | task " + receipt.Task.State
        + (receipt.Message.AssistantResponse is null ? ". No assistant answer retained." : ". Genuine ASSISTANT answer retained separately.")
        + " No fallback or automatic retry. Read latest messages for a fresh bounded page; the earlier page is unchanged.";

    /// <summary>A turn that produced its answer is routine; one without an answer stays visible in the chat.</summary>
    private void PresentTerminalConversationStatus(ConversationSubmissionReceipt receipt, string suffix = "")
    {
        var terminal = TerminalConversationStatus(receipt) + suffix;
        if (receipt.Message.AssistantResponse is null) { conversationStatus = terminal; }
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
            { MarkAttention(target.Authority.SessionId, SessionAttentionReason.Reply); return; }
            if (closed || !access.CanInspect || access.ControlRevision != control || selectionEpoch != epoch
                || selected != source || source != target) { return; }
            if (completion.Receipt is { } receipt)
            {
                if (completedConversationMessage == receipt.Message
                    || conversationPage?.Messages.Any(message => message == receipt.Message) == true) { return; }
                if (!PublishConversationCompletion(receipt.Message)) { return; }
                PresentTerminalConversationStatus(receipt);
            }
            else
            {
                conversationHeld = true;
                conversationStatus = "Submitted work has an unconfirmed terminal outcome. Inspect this conversation's exact task receipts; no answer, rollback or retry is inferred.";
            }
            NotifyConversation();
        }
        if (Dispatcher.UIThread.CheckAccess()) { Present(); }
        else { conversationDispatcher.Post(Present); }
    }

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
            pendingConversation = snapshot;
            pendingConversationTurns = [.. snapshot.Turns.Where(item => item.Phase == ConversationPendingPhase.Pending
                && item.Submission.Message.Generation == selected.Authority.Generation)];
            selectedPendingConversation = null;
            NotifyPendingConversation();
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
        if (pendingConversation is not { } snapshot || selectedPendingConversation is not { } exact)
        { throw new InvalidOperationException("Select an actual submitted pending request before cancelling."); }
        await conversation!.CancelPendingConversationAsync(target, exact, snapshot.Revision, live, lifetime.Token);
    });
    public Task ResumePendingConversationAsync() => ChangePendingConversationAsync(async (target, live) =>
    {
        if (pendingConversation is not { } snapshot) { throw new InvalidOperationException("Refresh submitted work before resuming."); }
        await conversation!.ResumePendingConversationAsync(target, snapshot.Revision, live, lifetime.Token);
    });
    public Task HoldConversationDispatchAsync() => ChangeManualDispatchAsync(ConversationDispatchHoldReason.OriginalUser);
    public Task ReleaseConversationDispatchAsync() => ChangeManualDispatchAsync(ConversationDispatchHoldReason.None);

    private Task ChangeManualDispatchAsync(ConversationDispatchHoldReason reason) => ChangePendingConversationAsync(async (target, live) =>
    {
        var exact = pendingConversation?.DispatchControl;
        if (exact is null || exact.Target != target)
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
                new(result.Outcome, "Actual per-entry retention/readback outcomes. RemainingPending describes the host lane, not durable all-clear for unconfirmed originals.")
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
            if (Live()) { conversationStatus = "Submitted-work control unconfirmed: " + exception.Message + " Refresh exact work; nothing was retried."; }
        }
        finally { changingPendingConversation = false; NotifyConversation(); }
    }

    private void NotifyPendingConversation()
    {
        foreach (var name in new[] { nameof(PendingConversationTurns), nameof(SelectedPendingConversation), nameof(PendingConversationStatus),
            nameof(CanRefreshPendingConversation), nameof(CanCancelPendingConversation), nameof(CanResumePendingConversation),
            nameof(PendingClearText), nameof(CanReviewPendingClear), nameof(CanConfirmPendingClear), nameof(CanDiscardPendingClear),
            nameof(CanHoldConversationDispatch), nameof(CanReleaseConversationDispatch) })
        { OnPropertyChanged(name); }
    }
}
