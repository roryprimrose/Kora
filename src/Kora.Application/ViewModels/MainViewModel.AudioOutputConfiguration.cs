using Kora.Application.Configuration;
using Kora.Core;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Platform;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly OutputDeviceConfigurationService? outputConfiguration;
    private OutputDeviceChoice? selectedOutputChoice;
    private bool synchronizingOutput;
    private bool outputControlActive;
    private long audioOutputFeedbackRevision;
    public Presentation.SettingsFeedbackActions? AudioOutputConfigurationStatusFeedback { get; private set; }

    public AsyncCommand RefreshOutputDevicesCommand { get; }
    public AsyncCommand SaveOutputDeviceCommand { get; }
    public AsyncCommand ResetOutputDeviceCommand { get; }

    /// <summary>Loads the speaker choices when Settings shows them or their dropdown opens empty.</summary>
    public AsyncCommand PrepareOutputDeviceChoicesCommand { get; private set; } = null!;
    public IReadOnlyList<OutputDeviceChoice> OutputDeviceChoices => outputConfiguration?.Choices ?? [];
    public bool CanChangeAudioOutputDevice => outputConfiguration is not null && IsCallMutationHostEligible
        && !outputControlActive && !IsResponseInteractionPending;
    public OutputDeviceChoice? SelectedOutputChoice
    {
        get => selectedOutputChoice;
        set => SetProperty(ref selectedOutputChoice, value);
    }
    public string AudioOutputConfigurationStatus => outputConfiguration?.Get(CallPolicyRevision) switch
    {
        null => "Speaker settings are unavailable. Your saved speaker choice is unchanged. " + OutputDeviceAvailabilityMessage,
        { Available: false } state => SettingsText.Describe(state),
        _ => OutputDeviceAvailabilityMessage,
    };

    private void OnOutputConfigurationChanged(object? sender, EventArgs args)
    {
        Interlocked.Increment(ref audioOutputFeedbackRevision);
        AudioOutputConfigurationStatusFeedback = null;
        if (IsSpeaking)
        {
            forceVisualResponse = true;
        }
        uiDispatcher.Post(SynchronizeOutputConfiguration);
    }

    private void SynchronizeOutputConfiguration()
    {
        if (disposed || outputConfiguration is null) { return; }
        var current = outputConfiguration.Get(CallPolicyRevision);
        synchronizingOutput = true;
        try
        {
            OutputDevices.Clear();
            OutputDevices.Add(SystemAudioDevices.Output);
            foreach (var endpoint in outputConfiguration.Metadata?.Devices ?? [])
            {
                OutputDevices.Add(endpoint);
            }
            systemDefaultOutputDevice = outputConfiguration.Metadata?.Default;
            var device = current.Desired is { } id
                ? string.Equals(id, SystemAudioDevices.Output.Id, StringComparison.Ordinal) ? SystemAudioDevices.Output
                    : OutputDevices.FirstOrDefault(endpoint => string.Equals(endpoint.Id, id, StringComparison.Ordinal))
                        ?? new AudioOutputDevice(id, "Unavailable saved output")
                : null;
            SetOutputDeviceSnapshot(device);
            // Publish the new choices first: a selector given a choice from a list it has not received yet shows no selection.
            OnPropertyChanged(nameof(OutputDeviceChoices));
            SelectedOutputChoice = outputConfiguration.Choices.FirstOrDefault(choice => string.Equals(choice.Id, current.Desired, StringComparison.Ordinal));
            OnPropertyChanged(nameof(AudioOutputConfigurationStatus));
            OnPropertyChanged(nameof(AudioOutputConfigurationStatusFeedback));
            OnPropertyChanged(nameof(CanChangeAudioOutputDevice));
            UpdateOutputDeviceAvailability();
        }
        finally { synchronizingOutput = false; }
        NotifyOutputPolicyChanged();
    }

    private Func<bool> CaptureAudioControlEligibility(RequestOrigin origin)
        => CaptureConfigurationControlEligibility(origin);

    private Func<bool> CaptureConfigurationControlEligibility(RequestOrigin origin)
    {
        var call = CallPolicyRevision;
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var privacy = privacyObservation.Current;
        return () => IsCallMutationHostEligible && CallPolicyRevision == call
            && privacyObservation.Current.SessionState == WindowsSessionState.Unlocked
            && privacyObservation.Current.TopologyRevision == privacy.TopologyRevision
            && !IsResponseInteractionPending
            && (origin != RequestOrigin.ActivatedVoice || IsVoiceEnabled && HasVoiceConsent
                && privacyObservation.Current.CanCapture
                && Interlocked.Read(ref voiceRecoveryRevision) == recovery);
    }

    private async Task RefreshOutputConfigurationAsync() =>
        await RunOutputControlAsync(async (service, origin, eligible) =>
            await service.RefreshAsync(origin, eligible, CancellationToken.None));

    /// <summary>
    /// Loads the speaker choices when Settings shows them, without showing a result. Each choice carries the
    /// admission of the user request that loaded it, so they load on the user's request rather than at startup.
    /// While Kora is speaking the choices are left for the user's next request, so showing Settings never
    /// interrupts playback.
    /// </summary>
    private async Task PrepareOutputDeviceChoicesAsync()
    {
        if (outputConfiguration is not { } service || service.Choices.Count > 0 || !CanChangeAudioOutputDevice || IsSpeaking)
        { return; }
        var origin = HostActivity.RequireCurrent().Request.Origin;
        var eligible = CaptureAudioControlEligibility(origin);
        outputControlActive = true;
        OnPropertyChanged(nameof(CanChangeAudioOutputDevice));
        try { await service.RefreshAsync(origin, () => !disposed && eligible(), CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException or TimeoutException)
        {
            Diagnostics.ApplicationLog.Error(logger, exception, "Loading speaker choices");
        }
        finally
        {
            outputControlActive = false;
            SynchronizeOutputConfiguration();
        }
    }

    private async Task SaveOutputChoiceAsync(bool reset)
    {
        await RunOutputControlAsync(async (service, origin, eligible) =>
        {
            if (reset) { await service.RefreshAsync(origin, eligible, CancellationToken.None); }
            var choice = reset
                ? service.Choices.FirstOrDefault(item => item.Device.IsSystemDefault)
                : SelectedOutputChoice;
            if (choice is null) { throw new InvalidOperationException("Refresh output metadata and choose one exact presented endpoint."); }
            if (!await service.SelectAsync(choice, CallPolicyRevision, origin, SecurityAuditInitiator.LocalUser,
                communicationPolicy, eligible, CancellationToken.None))
            {
                throw new InvalidOperationException("The original channel or current call policy denies this output preference change.");
            }
        });
    }

    private async Task RunOutputControlAsync(Func<OutputDeviceConfigurationService, RequestOrigin, Func<bool>, Task> operation)
    {
        if (outputControlActive || disposed || outputConfiguration is null || !IsCallMutationHostEligible || IsResponseInteractionPending)
        {
            if (!disposed) { Transcript = "To change speakers, use the unlocked window that owns this request and wait for the current audio operation to finish."; }
            return;
        }
        var origin = OriginalOrigin();
        var eligible = CaptureAudioControlEligibility(origin);
        var preserveResponse = IsSpeaking;
        outputControlActive = true;
        OnPropertyChanged(nameof(CanChangeAudioOutputDevice));
        try
        {
            await operation(outputConfiguration, origin, eligible);
            if (IsSpeaking) { await textToSpeech.StopAsync(CancellationToken.None); }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException
            or OperationCanceledException or TimeoutException)
        {
            outputConfiguration.HoldUnavailable("Output preference or its admission/evidence was not confirmed. Inspect saved state and refresh; no automatic retry or substitution. " + "The cause is unknown.");
            var revision = Interlocked.Increment(ref audioOutputFeedbackRevision);
            var call = CallPolicyRevision;
            AudioOutputConfigurationStatusFeedback = new(
                [new(ResponseActionKind.OpenSettings, "Open speaker settings", "settings.speech-audio.output.device")],
                () => !disposed && revision == Interlocked.Read(ref audioOutputFeedbackRevision) && call == CallPolicyRevision);
            OnPropertyChanged(nameof(AudioOutputConfigurationStatusFeedback));
            if (!disposed) { ReportOutputControlFailure(exception, preserveResponse); }
        }
        finally
        {
            outputControlActive = false;
            SynchronizeOutputConfiguration();
        }
    }

    internal async Task ExecuteOutputDeviceCommandAsync(OutputDeviceCommand command, SecurityAuditInitiator initiator,
        CancellationToken cancellationToken = default)
    {
        if (outputConfiguration is null || !IsCallMutationHostEligible || IsResponseInteractionPending)
        {
            Transcript = "To change speakers, finish the pending question or approval and use the unlocked window that owns the audio request.";
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            ShowFailure("Clarify the output setting.", command.Error!);
            return;
        }
        var origin = OriginalOrigin(initiator);
        if (initiator == SecurityAuditInitiator.VoiceCommand && HostActivity.Current is null) { origin = RequestOrigin.ActivatedVoice; }
        var eligible = CaptureAudioControlEligibility(origin);
        var preserveResponse = IsSpeaking;
        try
        {
            if (command.Operation is AppearanceCommandOperation.List or AppearanceCommandOperation.Get or AppearanceCommandOperation.Reset)
            {
                await outputConfiguration.RefreshAsync(origin, eligible, cancellationToken);
            }
            var saved = false;
            if (command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                var id = command.Operation == AppearanceCommandOperation.Reset ? SystemAudioDevices.Output.Id : command.Value;
                var choice = outputConfiguration.Choices.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal))
                    ?? throw new InvalidOperationException("Use one exact presented endpoint ID; names, indices and unavailable pins cannot select output.");
                saved = await outputConfiguration.SelectAsync(choice, CallPolicyRevision, origin, initiator,
                    communicationPolicy, eligible, cancellationToken);
            }
            if (!IsCallMutationHostEligible || saved && !eligible()) { return; }
            if (saved && IsSpeaking) { await textToSpeech.StopAsync(CancellationToken.None); }
            SynchronizeOutputConfiguration();
            var result = outputConfiguration.Get(CallPolicyRevision,
                command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset ? saved ? "saved" : "denied" : "observed");
            var resultText = OutputDeviceCommandResult.Serialize(result);
            // Configuration inspection/mutation never speaks its result or answers a pending question.
            if (preserveResponse || IsResponseInteractionPending)
            {
                Transcript = resultText;
                PreserveSpokenResponseFailure("Output preference result is in the transcript/status; the complete interrupted response remains visual.");
            }
            else if (string.Equals(result.Outcome, "denied", StringComparison.Ordinal)) { ShowFailure("Output preference denied.", resultText); }
            else
            {
                PresentResponse(AssistantState.Information, "Output configuration.", resultText,
                    refreshOutput: false);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException
            or OperationCanceledException or TimeoutException)
        {
            outputConfiguration.HoldUnavailable("Output preference or evidence not confirmed. Refresh and inspect saved state before a fresh request.");
            if (!disposed) { ReportOutputControlFailure(exception, preserveResponse); }
        }
    }

    private void ReportOutputControlFailure(Exception exception, bool preserveResponse)
    {
        Diagnostics.ApplicationLog.Error(logger, exception, "Changing the speaker preference");
        const string recovery = "The speaker choice or its saved result could not be confirmed. Use Refresh from the speaker setting's menu, then check the saved choice and audit result before making another change.";
        ResponseAction[] actions = [new(ResponseActionKind.OpenSettings, "Open speaker settings", "settings.speech-audio.output.device")];
        if (preserveResponse || IsResponseInteractionPending)
        {
            ReportTranscriptFeedback("Output preference not confirmed. " + recovery, actions);
            PreserveSpokenResponseFailure("Output preference was not confirmed; the complete interrupted response remains visual.");
        }
        else { ShowFailure("Output preference not confirmed.", recovery, actions); }
    }

    private void SetOutputDeviceSnapshot(AudioOutputDevice? value)
    {
        if (SetProperty(ref selectedOutputDevice, value, nameof(SelectedOutputDevice)))
        {
            PreviewVoiceCommand.NotifyCanExecuteChanged();
            NotifyOutputPolicyChanged();
            UpdateOutputDeviceAvailability();
        }
    }
}