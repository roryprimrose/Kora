using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal Action<HostId<SessionIdentity>, string, Func<bool>>? InspectPermissionGrants { get; set; }
    public bool CanInspectConversationPermissions => CanControlSessionRows && selected is { Authority.IsActive: true };

    internal async Task OpenConversationPermissionsAsync(Func<bool> opening)
    {
        if (!CanInspectConversationPermissions || selected is not { } target || !opening()) { return; }
        var admitted = CaptureDraftPresentationEligibility();
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
            viewer.TaskId, RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Presentation);
        try
        {
            var current = await service.ReadExactMetadataAsync(target.Authority.SessionId, lifetime.Token);
            if (!admitted() || !opening() || current != target)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                if (admitted() && opening()) { ReportSessionLifecycleStale(); }
                return;
            }
            (InspectPermissionGrants ?? throw new InvalidOperationException("Permission grants navigation is unavailable."))
                (target.Authority.SessionId, target.Metadata?.Name.Value ?? "Unnamed conversation", admitted);
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException
            or UnauthorizedAccessException or ArgumentException or OperationCanceledException)
        {
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            Failure(logger, exception.GetType().Name);
            if (admitted() && opening())
            { ReportNavigationStatus($"{AssistantNameDisplay.Current.Name} couldn't check this conversation's permissions. Select the active conversation again in Sessions."); }
        }
    }
}
