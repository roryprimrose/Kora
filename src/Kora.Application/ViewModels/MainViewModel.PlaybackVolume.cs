using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly AudioPlaybackSettings audioPlaybackSettings;
    private bool volumeControlActive;
    private Func<bool> playbackVolumeNativeLifetime = static () => false;

    public void BindPlaybackVolumeNativeLifetime(Func<bool> lifetime)
    {
        playbackVolumeNativeLifetime = lifetime;
        OnPropertyChanged(nameof(CanChangePlaybackVolumeNative));
    }

    public int? SavedPlaybackVolume => audioPlaybackSettings.VolumeState?.Effective?.Percent;
    public IReadOnlyList<int> PlaybackVolumeChoices => audioPlaybackSettings.PlaybackVolumeChoices;
    public int SelectedPlaybackVolume
    {
        get => audioPlaybackSettings.SelectedPlaybackVolume;
        set
        {
            var previous = audioPlaybackSettings.SelectedPlaybackVolume;
            audioPlaybackSettings.SelectedPlaybackVolume = value;
            if (previous != value) { OnPropertyChanged(); }
        }
    }
    public AsyncCommand RefreshPlaybackVolumeCommand { get; }
    public AsyncCommand SavePlaybackVolumeCommand { get; }
    public AsyncCommand ResetPlaybackVolumeCommand { get; }
    public bool CanChangePlaybackVolume => audioPlaybackSettings.VolumeState is not null && IsCallMutationHostEligible
        && !volumeControlActive && !IsResponseInteractionPending;
    public bool CanChangePlaybackVolumeNative => CanChangePlaybackVolume && playbackVolumeNativeLifetime();
    public string PlaybackVolumeStatus => audioPlaybackSettings.PlaybackVolumeStatus;

    private void OnAudioPlaybackOutputInvalidated(object? sender, EventArgs args)
    {
        if (IsSpeaking) { forceVisualResponse = true; }
    }

    private void OnAudioPlaybackSettingsChanged(object? sender, AudioPlaybackSetting setting)
    {
        if (setting == AudioPlaybackSetting.Volume) { SynchronizePlaybackVolume(); }
        else { SynchronizeWindowsSpeechRate(); }
    }

    private void SynchronizePlaybackVolume()
    {
        if (disposed) { return; }
        OnPropertyChanged(nameof(SelectedPlaybackVolume));
        OnPropertyChanged(nameof(PlaybackVolumeStatus));
        OnPropertyChanged(nameof(SavedPlaybackVolume));
        OnPropertyChanged(nameof(CanChangePlaybackVolume));
        OnPropertyChanged(nameof(CanChangePlaybackVolumeNative));
        NotifyOutputPolicyChanged();
    }

    internal async Task ExecutePlaybackVolumeCommandAsync(PlaybackVolumeCommand command, SecurityAuditInitiator initiator,
        CancellationToken cancellationToken = default)
    {
        var nativeLifetime = playbackVolumeNativeLifetime;
        bool NativeCurrent() => ReferenceEquals(nativeLifetime, playbackVolumeNativeLifetime) && nativeLifetime();
        if (!CanChangePlaybackVolume || initiator == SecurityAuditInitiator.LocalUser && !NativeCurrent())
        {
            if (!disposed) { Transcript = "To change volume, finish the pending question or approval and use the unlocked window that owns the audio request."; }
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            ShowFailure("Clarify the volume setting.", command.Error!);
            return;
        }
        var origin = OriginalOrigin(initiator);
        if (initiator == SecurityAuditInitiator.VoiceCommand && HostActivity.Current is null) { origin = RequestOrigin.ActivatedVoice; }
        var hostEligible = CaptureAudioControlEligibility(origin);
        var nameRevision = assistantNameConfiguration.Get().Revision;
        var generation = voiceRecognition.Generation;
        bool Eligible() => hostEligible() && (initiator != SecurityAuditInitiator.LocalUser || NativeCurrent())
            && assistantNameConfiguration.Get().Revision == nameRevision
            && (origin != RequestOrigin.ActivatedVoice || voiceRecognition.Generation == generation);
        Func<bool> eligible = Eligible;
        var preserveResponse = IsSpeaking;
        volumeControlActive = true;
        OnPropertyChanged(nameof(CanChangePlaybackVolume));
        OnPropertyChanged(nameof(CanChangePlaybackVolumeNative));
        try
        {
            var change = await audioPlaybackSettings.ExecuteVolumeAsync(command, origin, initiator,
                communicationPolicy, eligible, cancellationToken);
            if (!eligible()) { return; }
            if (change.Saved && IsSpeaking) { await textToSpeech.StopAsync(CancellationToken.None); }
            if (!eligible()) { return; }
            var result = PlaybackVolumeState.Serialize(audioPlaybackSettings.VolumeState!, CallPolicyRevision, change.Outcome, change.PreviousDesired);
            if (preserveResponse)
            {
                Transcript = result;
                PreserveSpokenResponseFailure("Volume preference result is in status; the complete interrupted response remains visual.");
            }
            else
            {
                PresentSettingResult(initiator, PlaybackVolumeCommand.OptionId, command.Operation, change.Saved,
                    $"{AssistantName} playback volume.", result);
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            if (!disposed && (initiator != SecurityAuditInitiator.LocalUser || NativeCurrent()))
            {
                if (preserveResponse || IsResponseInteractionPending)
                {
                    Transcript = "Use one exact playback percent from 0 through 100. " + "Enter a whole-number volume from 0 through 100. The invalid request changed no setting.";
                    PreserveSpokenResponseFailure("The invalid volume request changed no preference; the complete original response remains visual.");
                }
                else { ShowSettingFailure(initiator, PlaybackVolumeCommand.OptionId, "Choose an exact playback percent from 0 through 100.", "Enter a whole-number volume from 0 through 100. The invalid request changed no setting."); }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException
            or OperationCanceledException or TimeoutException)
        {
            audioPlaybackSettings.HoldVolumeUnavailable();
            if (disposed || initiator == SecurityAuditInitiator.LocalUser && !NativeCurrent()) { return; }
            if (preserveResponse || IsResponseInteractionPending)
            {
                Transcript = "Volume preference not confirmed. " + "The cause is unknown. No safe recovery is currently available from this message.";
                PreserveSpokenResponseFailure("Volume preference was not confirmed; the complete interrupted response remains visual.");
            }
            else { ShowSettingFailure(initiator, PlaybackVolumeCommand.OptionId, "Volume preference not confirmed.", "The cause is unknown. No safe recovery is currently available from this message."); }
        }
        finally
        {
            volumeControlActive = false;
            SynchronizePlaybackVolume();
        }
    }
}
