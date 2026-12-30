using Avalonia.Threading;

using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private readonly Kora.Application.IUiDispatcher conversationDispatcher =
        conversationPresentationDispatcher ?? new AvaloniaUiDispatcher();
    private ConversationExecutionStatus? runningConversation;
    private bool observingConversationCancellation;
    private bool cancellingConversation;
    private long runningInspectionEpoch;
    private string conversationWorkCheck = string.Empty;
    private long workCheckControl;
    private bool checkingConversationWork;
    private const string IdleRunningConversationStatus = "Nothing is running in this session.";
    private string runningConversationStatus = IdleRunningConversationStatus;
    // Idle and terminal running-work receipts are routine; waiting, running, cancelling and failures stay visible.
    private string? routineRunningConversationStatus = IdleRunningConversationStatus;
    private ConversationAnswerPresentation? provisionalAnswer;
    private long provisionalEpoch;
    private long provisionalControl;
    public string ProvisionalAnswer => provisionalAnswer is { } answer && !closed && access.CanInspect
        && access.ControlRevision == provisionalControl && selectionEpoch == provisionalEpoch
        && answer.Target.Request.SessionId == selected?.Authority.SessionId
        && answer.Target.Generation == selected.Authority.Generation && answer.IsCurrent()
        ? answer.Update.Answer : string.Empty;
    public bool HasProvisionalAnswer => ProvisionalAnswer.Length != 0;

    internal const string SlowOnDeviceText =
        " The on-device model is slow on this computer. For faster answers, choose an online model in this chat's model picker.";

    // Suggests an online model only when this chat may use one; it never changes the model or resends anything.
    private string SlowOnDeviceSuggestion(ConversationExecutionStatus observation) =>
        observation is { SlowOnDevice: true, Phase: ConversationExecutionPhase.Running }
        && providers?.OnDeviceOnly(observation.Target.Request.SessionId) != true
            ? SlowOnDeviceText : string.Empty;

    public string RunningConversationStatus => closed || !access.CanInspect
        || runningConversation is { Phase: ConversationExecutionPhase.Waiting or ConversationExecutionPhase.Running } observed
            && conversation?.IsExecutionProgressCurrent(observed) != true
        ? string.Empty : runningConversationStatus;
    public bool ShowsRunningConversationStatus => RunningConversationStatus is { Length: > 0 } status
        && !(conversationHeld && runningConversation?.Phase == ConversationExecutionPhase.Unconfirmed)
        && !string.Equals(status, routineRunningConversationStatus, StringComparison.Ordinal);

    internal bool HasMessageProgress(ConversationMessage message) => message.Outcome is null
        && (conversationHeld && unconfirmedRequest == message.Request
            || runningConversation?.Target.Request == message.Request && ShowsRunningConversationStatus
            || CurrentPending?.Turns.Any(turn => turn.Submission.Message.Request == message.Request) == true);

    /// <summary>The plain chat description of running work; the full receipt stays in <see cref="RunningConversationStatus"/>.</summary>
    public string RunningConversationSummary => !ShowsRunningConversationStatus ? string.Empty
        : runningConversation?.Phase switch
        {
            ConversationExecutionPhase.Waiting => "Waiting to start…",
            ConversationExecutionPhase.Running => runningConversation.Progress?.Step switch
            {
                ConversationExecutionStep.GeneratingAnswer => "Thinking…",
                ConversationExecutionStep.ReadingObservation => "Reading results…",
                _ => "Working…",
            } + SlowOnDeviceSuggestion(runningConversation),
            ConversationExecutionPhase.Cancelling => "Stopping…",
            ConversationExecutionPhase.Completing => "Finishing…",
            ConversationExecutionPhase.Unconfirmed => "Kora couldn't confirm how this reply ended. Don't resend it. Choose Reload messages to see the latest saved result.",
            _ => RunningConversationStatus,
        };
    public bool CanRefreshRunningConversation => !closed && access.CanInspect && selected is { Authority.IsActive: true }
        && conversation is not null && !cancellingConversation;
    public bool CanCheckConversationWork => CanRefreshRunningConversation && CanRefreshPendingConversation && !checkingConversationWork;
    public bool NeedsConversationWorkCheck => CanRefreshRunningConversation && (conversationHeld || conversationSourceHeld
        || runningConversation?.Phase == ConversationExecutionPhase.Unconfirmed
        || runningConversation is null && ShowsRunningConversationStatus);
    public string ConversationWorkCheck => !closed && access.CanInspect && workCheckControl == access.ControlRevision
        ? conversationWorkCheck : string.Empty;
    public bool CanCancelRunningConversation => CanRefreshRunningConversation && access.CanControl
        && runningConversation is { Phase: ConversationExecutionPhase.Running or ConversationExecutionPhase.Waiting } current
        && current.Target.Request.SessionId == selected?.Authority.SessionId
        && current.Target.Generation == selected.Authority.Generation
        && conversation!.IsExecutionProgressCurrent(current);

    private void ObserveConversationCancellation()
    {
        if (closed || conversation is null || observingConversationCancellation) { return; }
        observingConversationCancellation = true;
        conversation.RunningConversationChanged += PresentConversationExecution;
        conversation.ProvisionalAnswerChanged += PresentProvisionalAnswerAsync;
        conversation.PendingConversationChanged += PresentPendingConversation;
        conversation.SubmittedConversationCompleted += PresentSubmittedConversation;
        conversation.AutomaticSessionNameChanged += PresentAutomaticName;
    }

    private async ValueTask PresentProvisionalAnswerAsync(ConversationAnswerPresentation answer, CancellationToken token)
    {
        var epoch = selectionEpoch;
        var revision = access.ControlRevision;
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            token.ThrowIfCancellationRequested();
            if (closed || !access.CanInspect || access.ControlRevision != revision || selectionEpoch != epoch
                || answer.Target.Request.SessionId != selected?.Authority.SessionId
                || answer.Target.Generation != selected.Authority.Generation || !answer.IsCurrent()) { return; }
            var previous = provisionalAnswer?.Target.LeaseId == answer.Target.LeaseId
                ? ProvisionalAnswer : string.Empty;
            provisionalAnswer = answer;
            provisionalEpoch = epoch;
            provisionalControl = revision;
            if (string.Equals(previous, answer.Update.Answer, StringComparison.Ordinal)) { return; }
            OnPropertyChanged(nameof(ProvisionalAnswer));
            if (previous.Length == 0) { OnPropertyChanged(nameof(HasProvisionalAnswer)); }
        });
    }

    private void PresentConversationExecution(ConversationExecutionStatus observation)
    {
        var epoch = selectionEpoch;
        var revision = access.ControlRevision;
        var target = selected;
        void Present()
        {
            if (!closed && access.CanInspect && access.ControlRevision == revision
                && observation.Target.Request.SessionId != selected?.Authority.SessionId)
            { NotifyOutputVisibility(); }
            if (closed || !access.CanInspect || access.ControlRevision != revision
                || selectionEpoch != epoch || selected != target
                || observation.Target.Request.SessionId != selected?.Authority.SessionId
                || observation.Target.Generation != selected.Authority.Generation) { return; }
            // Provisional publication can overtake a previous turn's posted terminal notification.
            if (provisionalAnswer is { } answer
                && (answer.Target.LeaseId != observation.Target.LeaseId || answer.Target.Request != observation.Target.Request)
                && answer.IsCurrent()) { return; }
            if (observation.Phase is ConversationExecutionPhase.Waiting or ConversationExecutionPhase.Running
                && conversation?.IsExecutionProgressCurrent(observation) != true)
            {
                // Retirement also uses this notification to invalidate already-bound provisional output.
                NotifyConversationCancellation();
                return;
            }
            if (runningConversation is { } current && current.Target.LeaseId == observation.Target.LeaseId
                && current.Target.Request == observation.Target.Request
                && current.Phase > observation.Phase) { return; }
            runningInspectionEpoch++;
            conversationWorkCheck = string.Empty;
            runningConversation = observation;
            if (observation.Phase != ConversationExecutionPhase.Running) { provisionalAnswer = null; }
            runningConversationStatus = (observation.Phase switch
            {
                ConversationExecutionPhase.Waiting => "Waiting to start. Cancel stops only this message.",
                ConversationExecutionPhase.Running => observation.Progress is { } progress
                    ? (progress.Step == ConversationExecutionStep.ReadingObservation
                        ? "Reading results (" + progress.ObservationCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + " so far). "
                        : "Writing an answer. ")
                        + "Cancel stops only this message."
                    : "Working on your message. Cancel stops only this message.",
                ConversationExecutionPhase.Cancelling => $"Stopping. {AssistantNameDisplay.Current.Name} is waiting for the work to stop.",
                ConversationExecutionPhase.Completing => "Finishing. It's too late to cancel this answer.",
                ConversationExecutionPhase.Terminal => "Finished: " + observation.Outcome + ".",
                _ => $"{AssistantNameDisplay.Current.Name} isn't sure how this message ended. Check the conversation before sending it again.",
            }) + (observation.Resources is { } resources
                ? $" Running now: {resources.OwnedLeases} of {resources.EffectiveCeiling} allowed at once; waiting: {resources.WaitingRequests}."
                : string.Empty) + SlowOnDeviceSuggestion(observation);
            // The conversation status reports a terminal turn that produced no answer.
            if (observation.Phase == ConversationExecutionPhase.Terminal) { routineRunningConversationStatus = runningConversationStatus; }
            NotifyOutputVisibility();
            NotifyConversationCancellation();
        }
        if (Dispatcher.UIThread.CheckAccess()) { Present(); }
        else { conversationDispatcher.Post(Present); }
    }

    internal async Task CheckConversationWorkAsync(Func<bool> presented)
    {
        if (!CanCheckConversationWork || !presented()) { return; }
        var target = RequireSelected();
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        var inspection = ++runningInspectionEpoch;
        bool Current() => !closed && access.CanInspect && access.ControlRevision == control
            && selected == target && selectionEpoch == epoch && presented();
        bool Live() => Current() && inspection == runningInspectionEpoch;
        string? result = null;
        checkingConversationWork = true;
        workCheckControl = control;
        conversationWorkCheck = "Checking this conversation's requests…";
        NotifyConversationCancellation();
        try
        {
            if (passiveObservationIdle is { } idle)
            {
                try { await idle.Task.WaitAsync(TimeSpan.FromSeconds(10), lifetime.Token); }
                catch (TimeoutException) { return; }
                catch (OperationCanceledException) when (closed) { return; }
            }
            if (!Live() || !CanStartPassiveObservation || !CanRefreshPendingConversation) { return; }
            await RunAsync(async () =>
            {
                try
                {
                    var pending = await conversation!.ReadPendingConversationAsync(target, Live, lifetime.Token);
                    if (!Live()) { return; }
                    var running = await conversation.ReadRunningConversationAsync(target, Live, lifetime.Token);
                    if (!Live()) { return; }
                    var work = await service.ReadWorkAsync(target.Authority.SessionId, lifetime.Token);
                    var previous = CurrentPending;
                    if (!Live() || work.Session != target || pending.ControlRevision != control
                        || previous?.Revision > pending.Revision) { return; }
                    if (previous?.Revision != pending.Revision || previous.DispatchControl != pending.DispatchControl)
                    { PresentPendingConversation(pending); }
                    if (!Live()) { return; }
                    PresentRunningInspection(running);
                    if (!Current()) { return; }
                    result = DescribeWorkCheck(work, pending, running);
                }
                catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException
                    or IOException or UnauthorizedAccessException)
                {
                    Failure(logger, exception.GetType().Name);
                }
            }, passive: true);
        }
        finally
        {
            checkingConversationWork = false;
            conversationWorkCheck = Current()
                ? result ?? "Couldn't confirm this conversation's work. Choose Check work again to see its current state."
                : string.Empty;
            NotifyConversationCancellation();
        }
    }

    private string DescribeWorkCheck(Kora.Core.Storage.SessionWorkSnapshot work, ConversationPendingSnapshot pending,
        ConversationExecutionStatus? running)
    {
        var summary = running is null ? "No running reply found." : RunningConversationSummary;
        if (pending.DispatchControl is not null && pending.Turns.IsEmpty) { summary += " No messages waiting to send."; }
        if (pending.Turns.Any(turn => turn.Phase == ConversationPendingPhase.Dispatching) && running is null)
        { summary += " A submitted request is still being processed."; }
        if (CurrentContinuation is not null) { summary += " " + UnconfirmedReplyGuidance; }
        else if (work.Tasks.Any(task => task.Task.State is HostTaskState.Unknown or HostTaskState.Interrupted)
            || conversationHeld || conversationSourceHeld || running?.Phase == ConversationExecutionPhase.Unconfirmed)
        { summary += " Some outcomes are uncertain. Check the original messages before sending again."; }
        if (pending.ManualHoldReason == ConversationDispatchHoldReason.OriginalUser)
        { summary += " You paused sending. Choose Resume sending to let waiting messages start."; }
        if (!work.PendingQuestions.IsEmpty) { summary += " Check the questions waiting for you in this conversation."; }
        if (work.OmittedTasks != 0 || work.OmittedQuestions != 0 || work.OmittedQueueRecords != 0)
        { summary += " Some records weren't included."; }
        return $"Checked this conversation at {LocalTimeDisplay.Format(work.ObservedAt)}. {summary}";
    }

    private void PresentRunningInspection(ConversationExecutionStatus? observed)
    {
        if (observed is not null) { PresentConversationExecution(observed); }
        else
        {
            runningConversation = null;
            provisionalAnswer = null;
            runningConversationStatus = routineRunningConversationStatus = IdleRunningConversationStatus;
            NotifyConversationCancellation();
        }
    }

    public async Task RefreshRunningConversationAsync()
    {
        if (!CanRefreshRunningConversation) { return; }
        var target = RequireSelected();
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        var inspection = ++runningInspectionEpoch;
        bool Live() => !closed && access.CanInspect && access.ControlRevision == control
            && selectionEpoch == epoch && selected == target && inspection == runningInspectionEpoch;
        try
        {
            var observed = await conversation!.ReadRunningConversationAsync(target, Live, lifetime.Token);
            if (!Live()) { throw new OperationCanceledException("Original running-work selection changed."); }
            PresentRunningInspection(observed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            if (Live())
            {
                runningConversation = null;
                runningConversationStatus = $"{AssistantNameDisplay.Current.Name} could not check the running work. Its current state is unknown. Refresh the conversation before stopping or sending another message.";
                NotifyConversationCancellation();
            }
        }
    }

    public async Task CancelRunningConversationAsync()
    {
        if (!CanCancelRunningConversation || runningConversation is not { } observed) { return; }
        var target = RequireSelected();
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        bool Live() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control
            && selectionEpoch == epoch && selected == target;
        runningInspectionEpoch++;
        cancellingConversation = true;
        NotifyConversationCancellation();
        try
        {
            var accepted = await conversation!.CancelRunningConversationAsync(observed.Target, Live, lifetime.Token);
            if (Live()) { PresentConversationExecution(accepted); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            if (Live() && runningConversation?.Phase is not ConversationExecutionPhase.Terminal)
            {
                runningConversation = null;
                runningConversationStatus = $"{AssistantNameDisplay.Current.Name} could not confirm that this message stopped. Refresh the conversation before another stop or send.";
            }
        }
        finally
        {
            cancellingConversation = false;
            NotifyConversationCancellation();
        }
    }

    private void ClearConversationCancellation()
    {
        runningInspectionEpoch++;
        conversationWorkCheck = string.Empty;
        independentMessageAdmission = null;
        continuationRevision++;
        unconfirmedRequest = null;
        pendingConversation = null;
        pendingConversationTurns = [];
        selectedPendingConversation = null;
        DiscardPendingClear();
        runningConversation = null;
        runningConversationStatus = routineRunningConversationStatus = IdleRunningConversationStatus;
        if (closed && observingConversationCancellation && conversation is not null)
        {
            conversation.RunningConversationChanged -= PresentConversationExecution;
            conversation.ProvisionalAnswerChanged -= PresentProvisionalAnswerAsync;
            conversation.PendingConversationChanged -= PresentPendingConversation;
            conversation.SubmittedConversationCompleted -= PresentSubmittedConversation;
            conversation.AutomaticSessionNameChanged -= PresentAutomaticName;
            observingConversationCancellation = false;
        }
        NotifyConversationCancellation();
    }

    private void NotifyConversationCancellation()
    {
        OnPropertyChanged(nameof(RunningConversationStatus));
        OnPropertyChanged(nameof(ShowsRunningConversationStatus));
        OnPropertyChanged(nameof(RunningConversationSummary));
        OnPropertyChanged(nameof(CanCheckConversationWork));
        OnPropertyChanged(nameof(NeedsConversationWorkCheck));
        OnPropertyChanged(nameof(UnconfirmedReplyGuidance));
        OnPropertyChanged(nameof(ConversationWorkCheck));
        OnPropertyChanged(nameof(CanRefreshRunningConversation));
        OnPropertyChanged(nameof(CanCancelRunningConversation));
        OnPropertyChanged(nameof(ProvisionalAnswer));
        OnPropertyChanged(nameof(HasProvisionalAnswer));
        NotifyTurnCheckIn();
        NotifyPendingConversation();
    }
}