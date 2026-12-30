using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private MainViewModel? completionVoiceHost;
    internal void BindCompletionNotices(MainViewModel main)
    {
        completionVoiceHost = main;
    }
    public string CompletionNoticeDisclosure => completionVoiceHost?.CompletionNoticeDisclosure
        ?? "Spoken notices when work finishes aren't available. You'll still see them on screen.";
    public string CompletionNoticeStatus => completionVoiceHost?.CompletionNoticeStatus ?? "Spoken notices when work finishes aren't available.";
    public string SessionNoticeDisclosure => completionVoiceHost?.SessionNoticeDisclosure ?? string.Empty;
    public bool CanEnableCompletionNotices => routineSurfaceOpen && CanChangeRoutineQuiet
        && completionVoiceHost?.CanEnableCompletionNotices == true;
    public bool CanDisableCompletionNotices => routineSurfaceOpen && !closed && completionVoiceHost is not null;
    public Task EnableCompletionNoticesAsync() => ChangeCompletionNoticesAsync(true);
    public Task EnableNotificationSpeechAsync() => ChangeCompletionNoticesAsync(true, readNotifications: true);
    public Task DisableCompletionNoticesAsync() => ChangeCompletionNoticesAsync(false);

    private async Task ChangeCompletionNoticesAsync(bool enabled, bool readNotifications = false)
    {
        if (!enabled) { completionVoiceHost?.RetireCompletionNotices(); }
        var epoch = selectionEpoch;
        var surface = Volatile.Read(ref routineSurfaceRevision);
        var original = HostActivity.Current;
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), selected?.Authority.SessionId ?? viewer.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Policy);
        try
        {
            if (original is not null && (original.Request.Origin != RequestOrigin.LocalUi || original.Activity!.IsStopped))
            { throw new InvalidOperationException("Completion notice consent cannot relabel non-native input."); }
            var target = RequireSelected();
            await (completionVoiceHost ?? throw new InvalidOperationException("The completion speech owner is unavailable."))
                .ChangeCompletionNoticesNativeAsync(target.Authority.SessionId, target.Authority.Generation, enabled,
                    () => !closed && routineSurfaceOpen && surface == Volatile.Read(ref routineSurfaceRevision)
                        && access.CanControl && selectionEpoch == epoch && selected?.Authority == target.Authority, lifetime.Token,
                    readNotifications);
            status = string.Empty;
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            status = $"{AssistantNameDisplay.Current.Name} isn't sure whether spoken notices were changed. Check the setting before trying again. You'll still see notices on screen.";
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally { NotifyLocalEvents(); }
    }
}