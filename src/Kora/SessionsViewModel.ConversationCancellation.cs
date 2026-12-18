using Avalonia.Threading;

using Kora.Application.Hosting;
using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private readonly Kora.Application.IUiDispatcher conversationDispatcher =
        conversationPresentationDispatcher ?? new AvaloniaUiDispatcher();
    private ConversationExecutionStatus? runningConversation;
    private bool observingConversationCancellation;
    private bool cancellingConversation;
    private long runningInspectionEpoch;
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

    public string RunningConversationStatus => closed || !access.CanInspect ? string.Empty
        : runningConversation is { Phase: ConversationExecutionPhase.Waiting or ConversationExecutionPhase.Running } observed
            && conversation?.IsExecutionProgressCurrent(observed) != true
            ? $"This may be out of date, and {AssistantNameDisplay.Current.Name} may still be working. Refresh the conversation to check."
            : runningConversationStatus;
    public bool ShowsRunningConversationStatus => !closed && access.CanInspect
        && !string.Equals(RunningConversationStatus, routineRunningConversationStatus, StringComparison.Ordinal);

    /// <summary>The plain chat description of running work; the full receipt stays in <see cref="RunningConversationStatus"/>.</summary>
    public string RunningConversationSummary => !ShowsRunningConversationStatus ? string.Empty
        : runningConversation is { Phase: ConversationExecutionPhase.Waiting or ConversationExecutionPhase.Running } stale
            && conversation?.IsExecutionProgressCurrent(stale) != true ? "Still working…"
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
            ConversationExecutionPhase.Unconfirmed => "Couldn't confirm how this reply ended. Check it in Session management.",
            _ => RunningConversationStatus,
        };
    public bool CanRefreshRunningConversation => !closed && access.CanInspect && selected is { Authority.IsActive: true }
        && conversation is not null && !cancellingConversation;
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
            provisionalAnswer = answer;
            provisionalEpoch = epoch;
            provisionalControl = revision;
            OnPropertyChanged(nameof(ProvisionalAnswer));
            OnPropertyChanged(nameof(HasProvisionalAnswer));
        });
    }

    private void PresentConversationExecution(ConversationExecutionStatus observation)
    {
        var epoch = selectionEpoch;
        var revision = access.ControlRevision;
        var target = selected;
        void Present()
        {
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
            NotifyConversationCancellation();
        }
        if (Dispatcher.UIThread.CheckAccess()) { Present(); }
        else { conversationDispatcher.Post(Present); }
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
            if (observed is not null) { PresentConversationExecution(observed); }
            else
            {
                runningConversation = null;
                provisionalAnswer = null;
                runningConversationStatus = routineRunningConversationStatus = "Nothing is running in this session.";
                NotifyConversationCancellation();
            }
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
        OnPropertyChanged(nameof(CanRefreshRunningConversation));
        OnPropertyChanged(nameof(CanCancelRunningConversation));
        OnPropertyChanged(nameof(ProvisionalAnswer));
        OnPropertyChanged(nameof(HasProvisionalAnswer));
        NotifyTurnCheckIn();
        NotifyPendingConversation();
    }
}