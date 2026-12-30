using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal Task OutputVisibilityOperation { get; private set; } = Task.CompletedTask;

    internal HostId<RequestIdentity>? UnseenOutput => !closed && access.CanInspect && access.CanControl
        // A page positioned at a search hit is not the live tail, even when it fits the viewport.
        && (locatedContentPage is null || !ReferenceEquals(conversationPage, locatedContentPage))
        && visibilityControl == access.ControlRevision && selected is { } entry
        && unseenOutputs.TryGetValue(entry.Authority.SessionId, out var request) ? request : null;

    private void RetireOutputVisibility()
    {
        attentionRead++;
        visibilityRevision++;
        unseenOutputs = new Dictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>();
    }

    internal void ObserveVisibleOutput(ConversationMessage message, Func<bool> visible)
    {
        if (!OutputVisibilityOperation.IsCompleted || selected is not { } target || !message.HasAssistantResponse
            || message.Request.SessionId != target.Authority.SessionId || message.Request.RequestId != UnseenOutput
            || !ObservedConversationMessages.Contains(message) || !IsActiveConversationMessage(message)) { return; }
        var admitted = CaptureDraftPresentationEligibility();
        OutputVisibilityOperation = SaveVisibleOutputAsync(target, message, () => admitted() && visible(), lifetime.Token);
    }

    private async Task SaveVisibleOutputAsync(SessionWorkspaceEntry target, ConversationMessage message,
        Func<bool> visible, CancellationToken token)
    {
        using var activity = HostActivity.BeginRoot(message.Request, HostActivityLayer.Desktop, HostOperation.Presentation);
        try
        {
            var saved = await service.MarkOutputVisibleAsync(target, message, visible, token);
            if (saved && !closed && access.CanInspect && access.ControlRevision == visibilityControl
                && unseenOutputs.GetValueOrDefault(message.Request.SessionId) == message.Request.RequestId)
            {
                visibilityRevision++;
                var remaining = new Dictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>(unseenOutputs);
                remaining.Remove(message.Request.SessionId);
                unseenOutputs = remaining;
                NotifyOutputVisibility();
            }
            activity.Complete(saved ? HostOperationOutcome.Completed : HostOperationOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (token.IsCancellationRequested || !visible())
            { activity.Complete(HostOperationOutcome.Cancelled); return; }
            activity.Complete(HostOperationOutcome.Failed);
            Failure(logger, exception.GetType().Name);
            status = "Kora couldn't confirm that this reply was shown. The title may stay bold until you reopen the conversation.";
            OnPropertyChanged(nameof(Status));
        }
    }
}
