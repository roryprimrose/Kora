using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private bool rateControlActive;
    private Func<bool> windowsSpeechRateNativeLifetime = static () => false;

    public int? SavedWindowsSpeechRate => audioPlaybackSettings.RateState?.Effective?.Value;
    public void BindWindowsSpeechRateNativeLifetime(Func<bool> lifetime)
    {
        windowsSpeechRateNativeLifetime = lifetime;
        OnPropertyChanged(nameof(CanInspectWindowsSpeechRateNative));
        OnPropertyChanged(nameof(CanChangeWindowsSpeechRateNative));
    }

    public IReadOnlyList<int> WindowsSpeechRateChoices => audioPlaybackSettings.WindowsSpeechRateChoices;
    public int SelectedWindowsSpeechRate
    {
        get => audioPlaybackSettings.SelectedWindowsSpeechRate;
        set
        {
            var previous = audioPlaybackSettings.SelectedWindowsSpeechRate;
            audioPlaybackSettings.SelectedWindowsSpeechRate = value;
            if (previous != value) { OnPropertyChanged(); }
        }
    }
    public AsyncCommand RefreshWindowsSpeechRateCommand { get; }
    public AsyncCommand SaveWindowsSpeechRateCommand { get; }

    /// <summary>Saves the slider's speed when the user lets go, only if it differs from the saved speed.</summary>
    public AsyncCommand ApplyWindowsSpeechRateCommand { get; private set; } = null!;
    public AsyncCommand ResetWindowsSpeechRateCommand { get; }
    public bool CanInspectWindowsSpeechRate => audioPlaybackSettings.RateState is not null && IsCallMutationHostEligible
        && !rateControlActive && !IsResponseInteractionPending;
    public bool CanChangeWindowsSpeechRate => CanInspectWindowsSpeechRate && audioPlaybackSettings.RateState!.Available;
    public bool CanInspectWindowsSpeechRateNative => CanInspectWindowsSpeechRate && windowsSpeechRateNativeLifetime();
    public bool CanChangeWindowsSpeechRateNative => CanChangeWindowsSpeechRate && windowsSpeechRateNativeLifetime();
    public string WindowsSpeechRateStatus => audioPlaybackSettings.WindowsSpeechRateStatus;

    private bool IsWindowsSpeechRateOutputEligible => audioPlaybackSettings.RateState is null
        || audioPlaybackSettings.RateState.AllowsProviderOutput(activeSpeechVoice!.ProviderId);

    private void SynchronizeWindowsSpeechRate()
    {
        if (disposed) { return; }
        OnPropertyChanged(nameof(SelectedWindowsSpeechRate));
        OnPropertyChanged(nameof(WindowsSpeechRateStatus));
        OnPropertyChanged(nameof(SavedWindowsSpeechRate));
        OnPropertyChanged(nameof(CanInspectWindowsSpeechRate));
        OnPropertyChanged(nameof(CanChangeWindowsSpeechRate));
        OnPropertyChanged(nameof(CanInspectWindowsSpeechRateNative));
        OnPropertyChanged(nameof(CanChangeWindowsSpeechRateNative));
        NotifyOutputPolicyChanged();
    }

    internal async Task ExecuteWindowsSpeechRateCommandAsync(WindowsSpeechRateCommand command, SecurityAuditInitiator initiator,
        CancellationToken cancellationToken = default)
    {
        var nativeLifetime = windowsSpeechRateNativeLifetime;
        if (!CanInspectWindowsSpeechRate || initiator == SecurityAuditInitiator.LocalUser && !nativeLifetime())
        {
            if (!disposed) { Transcript = "To change speech speed, finish the pending question or approval and use the unlocked window that owns the audio request."; }
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            ShowFailure("Clarify the Windows rate setting.", command.Error!);
            return;
        }
        var origin = OriginalOrigin(initiator);
        if (initiator == SecurityAuditInitiator.VoiceCommand && HostActivity.Current is null) { origin = RequestOrigin.ActivatedVoice; }
        var hostEligible = CaptureAudioControlEligibility(origin);
        var nameRevision = assistantNameConfiguration.Get().Revision;
        var generation = voiceRecognition.Generation;
        bool Eligible() => hostEligible() && (initiator != SecurityAuditInitiator.LocalUser
            || ReferenceEquals(nativeLifetime, windowsSpeechRateNativeLifetime) && nativeLifetime())
            && assistantNameConfiguration.Get().Revision == nameRevision
            && (origin != RequestOrigin.ActivatedVoice || voiceRecognition.Generation == generation);
        Func<bool> eligible = Eligible;
        var preserveResponse = IsSpeaking;
        rateControlActive = true;
        OnPropertyChanged(nameof(CanInspectWindowsSpeechRate));
        OnPropertyChanged(nameof(CanChangeWindowsSpeechRate));
        try
        {
            var change = await audioPlaybackSettings.ExecuteRateAsync(command, origin, initiator,
                communicationPolicy, eligible, cancellationToken);
            if (!eligible()) { return; }
            if (change.Saved && IsSpeaking) { await textToSpeech.StopAsync(CancellationToken.None); }
            if (!eligible()) { return; }
            var result = WindowsSpeechRateState.Serialize(audioPlaybackSettings.RateState!, CallPolicyRevision, change.Outcome, change.PreviousDesired);
            if (preserveResponse)
            {
                Transcript = result;
                PreserveSpokenResponseFailure("Windows rate result is in status; the complete interrupted response remains visual.");
            }
            else
            {
                PresentSettingResult(initiator, WindowsSpeechRateCommand.OptionId, command.Operation, change.Saved,
                    "Windows-native speech rate.", result);
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            if (!disposed)
            {
                if (preserveResponse || IsResponseInteractionPending)
                {
                    Transcript = "Use one canonical Windows-native rate from -10 through 10. " + "Enter a whole-number Windows voice speed from -10 through 10. The invalid request changed no setting.";
                    PreserveSpokenResponseFailure("The invalid rate request changed no preference; the complete original response remains visual.");
                }
                else { ShowSettingFailure(initiator, WindowsSpeechRateCommand.OptionId, "Choose a Windows-native integer rate from -10 through 10.", "Enter a whole-number Windows voice speed from -10 through 10. The invalid request changed no setting."); }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException
            or OperationCanceledException or TimeoutException)
        {
            audioPlaybackSettings.HoldRateUnavailable();
            if (disposed) { return; }
            if (preserveResponse || IsResponseInteractionPending)
            {
                Transcript = "Windows rate preference not confirmed. " + "The cause is unknown. No safe recovery is currently available from this message.";
                PreserveSpokenResponseFailure("Windows rate preference was not confirmed; the complete interrupted response remains visual.");
            }
            else { ShowSettingFailure(initiator, WindowsSpeechRateCommand.OptionId, "Windows rate preference not confirmed.", "The cause is unknown. No safe recovery is currently available from this message."); }
        }
        finally
        {
            rateControlActive = false;
            SynchronizeWindowsSpeechRate();
        }
    }
}
