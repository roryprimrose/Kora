using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly ResponseModeConfigurationService? responseModeConfiguration;
    private ResponseModeChoice? selectedResponseModeChoice;
    private bool responseModeControlActive;

    public AsyncCommand RefreshResponseModeCommand { get; }
    public AsyncCommand SaveResponseModeCommand { get; }
    public AsyncCommand ResetResponseModeCommand { get; }
    public IReadOnlyList<ResponseModeChoice> ResponseModeChoices => responseModeConfiguration?.Choices ?? [];
    public ResponseModeChoice? SelectedResponseModeChoice
    {
        get => selectedResponseModeChoice;
        set => SetProperty(ref selectedResponseModeChoice, value);
    }
    public bool CanChangeResponseMode => responseModeConfiguration is not null && !disposed
        && IsCallMutationHostEligible && !responseModeControlActive && !IsResponseInteractionPending;
    public string ResponseModeConfigurationStatus => responseModeConfiguration is null
        ? "Response mode settings are unavailable. Your saved choice is unchanged."
        : SettingsText.Describe(DescribeResponseMode());

    private ResponseModeCommandResult DescribeResponseMode(string outcome = "observed") =>
        responseModeConfiguration!.Get(CallPolicyRevision, outcome, QueueResponseMode, TaskResponseMode) with
        {
            SpeechEligible = IsSpeechResponseEnabled,
            MandatoryVisual = IsCallVisualOverrideActive || forceVisualResponse || !IsSpeechOutputAvailable,
            OutputPolicy = ResponseOutputStatus,
            Effective = responseModeConfiguration.Get().Available ? EffectiveResponseMode : null,
        };

    private void OnResponseModeConfigurationChanged(object? sender, EventArgs args)
    {
        if (IsSpeaking) { forceVisualResponse = true; }
        uiDispatcher.Post(SynchronizeResponseModeConfiguration);
    }

    private void SynchronizeResponseModeConfiguration()
    {
        if (disposed) { return; }
        var current = responseModeConfiguration!.Get();
        if (current.Available && current.Desired is { } mode)
        {
            suppressResponseModeSave = true;
            try { DefaultResponseMode = mode; }
            finally { suppressResponseModeSave = false; }
        }
        // Publish the new choices first: a selector given a choice from a list it has not received yet shows no selection.
        OnPropertyChanged(nameof(ResponseModeChoices));
        SelectedResponseModeChoice = ResponseModeChoices.FirstOrDefault(choice => choice.Mode == current.Desired);
        OnPropertyChanged(nameof(ResponseModeConfigurationStatus));
        OnPropertyChanged(nameof(CanChangeResponseMode));
        NotifyOutputPolicyChanged();
    }

    private async Task RunNativeResponseModeAsync(AppearanceCommandOperation operation)
    {
        var selected = operation == AppearanceCommandOperation.Set ? SelectedResponseModeChoice : null;
        await ExecuteResponseModeCommandAsync(new(operation), SecurityAuditInitiator.LocalUser,
            selected, CancellationToken.None);
    }

    internal async Task ExecuteResponseModeCommandAsync(ResponseModeCommand command, SecurityAuditInitiator initiator,
        ResponseModeChoice? nativeChoice = null, CancellationToken cancellationToken = default)
    {
        if (!CanChangeResponseMode)
        {
            if (!disposed) { Transcript = "To change response output, finish the pending question or approval and use the unlocked window that owns the audio request."; }
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            ShowFailure("Clarify the response setting.", command.Error!);
            return;
        }
        var service = responseModeConfiguration!;
        var origin = OriginalOrigin(initiator);
        if (initiator == SecurityAuditInitiator.VoiceCommand && HostActivity.Current is null) { origin = RequestOrigin.ActivatedVoice; }
        var remainsAdmitted = CaptureAudioControlEligibility(origin);
        bool Eligible() => !disposed && remainsAdmitted();
        var callRevision = CallPolicyRevision;
        var preserveResponse = IsSpeaking;
        responseModeControlActive = true;
        OnPropertyChanged(nameof(CanChangeResponseMode));
        try
        {
            if (nativeChoice is null) { await service.RefreshAsync(origin, Eligible, cancellationToken); }
            var saved = false;
            if (command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                saved = command.Operation == AppearanceCommandOperation.Reset
                    ? await service.ResetAsync(callRevision, origin, initiator, communicationPolicy, Eligible, cancellationToken)
                    : await service.SelectAsync(nativeChoice ?? service.Choices.Single(item => item.Mode == command.Value),
                        callRevision, origin, initiator, communicationPolicy, Eligible, cancellationToken);
            }
            if (!Eligible()) { throw new InvalidOperationException("Response-mode host admission changed before presentation."); }
            preserveResponse |= IsSpeaking;
            if (saved && IsSpeaking) { await textToSpeech.StopAsync(CancellationToken.None); }
            SynchronizeResponseModeConfiguration();
            var result = ResponseModeCommandResult.Serialize(DescribeResponseMode(
                command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset ? saved ? "saved" : "denied" : "observed"));
            if (preserveResponse)
            {
                Transcript = result;
                PreserveSpokenResponseFailure("Response preference result is in Settings/transcript; the complete interrupted response remains visual.");
            }
            else
            {
                PresentResponse(AssistantState.Information, "Response configuration.", result, refreshOutput: false);
                forceVisualResponse = true;
                NotifyOutputPolicyChanged();
                if (CanRevealPrivatePresentation) { WindowActionRequested?.Invoke(this, WindowAction.Show); }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException or TimeoutException or ArgumentOutOfRangeException)
        {
            service.HoldUnavailable();
            ApplicationLog.Error(logger, exception, "Inspecting or saving device-default response mode");
            if (!disposed)
            {
                if (preserveResponse || IsResponseInteractionPending)
                {
                    ReportTranscriptFeedback("Response preference not confirmed. The choice, saved setting or app access may have changed. "
                        + "Inspect and choose again in response output settings; check the saved value and audit records before saving.",
                        actions: [new(ResponseActionKind.OpenSettings, "Open response output", ResponseModeCommand.OptionId)]);
                    PreserveSpokenResponseFailure("Response preference not confirmed; the complete response remains visual.");
                }
                else
                {
                    ShowFailure("Response preference not confirmed.",
                        "The choice, saved setting or app access may have changed. Inspect and choose again in response output settings; "
                        + "check the saved value and audit records before saving.",
                        actions: [new(ResponseActionKind.OpenSettings, "Open response output", ResponseModeCommand.OptionId)]);
                }
            }
        }
        finally
        {
            responseModeControlActive = false;
            SynchronizeResponseModeConfiguration();
        }
    }
}
