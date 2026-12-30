using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private ConversationContinuation? independentMessageAdmission;
    private long continuationRevision;
    private bool checkingContinuation;
    internal Task ContinuationInspection { get; private set; } = Task.CompletedTask;

    private ConversationContinuation? CurrentContinuation => independentMessageAdmission is { } current
        && !closed && access.CanInspect && access.CanControl && current.Control.ControlRevision == access.ControlRevision
        && current.Control.Target == selected && !conversationHeld && !conversationSourceHeld
        && runningConversation is null or { Phase: ConversationExecutionPhase.Terminal }
        && (CurrentPending is null || CurrentPending.DispatchControl == current.Control)
        ? current : null;

    private bool CanSendIndependentMessage => !assistantReply && !IsComposerChatCommand
        && CurrentContinuation?.IsDistinct(composerBody) == true;

    public string UnconfirmedReplyGuidance => selected is not { Authority.IsActive: true } || !UncertainCopilotReply
        ? string.Empty
        : CurrentContinuation is not null
            ? "You can send a different message. Kora won't send this one again."
        : checkingContinuation ? "Checking whether you can send a new message…"
        : HasWaitingMessages ? "Cancel the waiting messages before sending a new one."
        : runningConversation is { Phase: ConversationExecutionPhase.Running or ConversationExecutionPhase.Waiting }
            ? "Wait for the current reply to finish or choose Stop."
        : "Kora can't verify that earlier work stopped. To avoid a duplicate, start a new session for a different request.";

    // Coalesce notifications into one read and at most one outstanding refresh. Typing never starts an inspection.
    private void CheckContinuation()
    {
        independentMessageAdmission = null;
        continuationRevision++;
        if (closed || !access.CanInspect || !access.CanControl || selected is not { Authority.IsActive: true }
            || conversation is null || conversationHeld || conversationSourceHeld || !UncertainCopilotReply)
        { return; }
        if (ContinuationInspection.IsCompleted) { ContinuationInspection = InspectContinuationAsync(); }
    }

    private async Task InspectContinuationAsync()
    {
        checkingContinuation = true;
        try
        {
            while (true)
            {
                await Task.Yield();
                if (closed || !access.CanInspect || !access.CanControl || selected is not { Authority.IsActive: true } target
                    || conversationHeld || conversationSourceHeld || !UncertainCopilotReply)
                { return; }
                var revision = continuationRevision;
                var control = access.ControlRevision;
                bool Current() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control
                    && selected == target && revision == continuationRevision;
                try
                {
                    var observed = await conversation!.InspectContinuationAsync(target, Current, lifetime.Token);
                    if (Current()) { independentMessageAdmission = observed; }
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    if (Current()) { Failure(logger, exception.GetType().Name); }
                }
                if (revision == continuationRevision) { break; }
            }
        }
        finally
        {
            checkingContinuation = false;
            if (!closed) { NotifyConversation(); }
        }
    }
}
