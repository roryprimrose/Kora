using Kora.Application.Communication;
using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Communication;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly CommunicationActivityCallStateService? communicationActivity;
    private readonly CommunicationActivityConfigurationService? communicationActivityConfiguration;
    private bool communicationActivityApplying;

    public AsyncCommand InspectCommunicationActivityCommand { get; }
    public AsyncCommand EnableCommunicationActivityCommand { get; }
    public AsyncCommand DisableCommunicationActivityCommand { get; }
    public bool CanEnableCommunicationActivity => communicationActivity is { IsQualified: true, PreferencesAvailable: true }
        && CanChangeCommunicationActivity;
    public bool CanChangeCommunicationActivity => communicationActivityConfiguration is not null
        && !communicationActivityApplying && IsCallMutationHostEligible && !IsResponseInteractionPending
        && Volatile.Read(ref manualCallNativeAvailable) == 1;

    public string CommunicationActivityStatus
    {
        get
        {
            if (communicationActivity is null) { return "Automatic call detection isn't available in this app instance. You can use Manual call mode in Settings > Calls."; }
            var current = communicationActivity;
            return (!current.IsQualified ? "Automatic call detection isn't available on this PC. You can use Manual call mode in Settings > Calls."
                    : current.Selection == CommunicationActivitySelection.None ? "Call detection is off." : "Call detection is on.")
                + $" Current status: {current.CurrentState}."
                + DescribeCommunicationActivityEvidence(current)
                + $" {AssistantName} only notices that a call app is using audio. It never records.";
        }
    }

    public string CallDetectionSettingsStatus
    {
        get
        {
            var fallback = HasManualCallControl ? " Turn on Manual call mode when you're in a call." : string.Empty;
            if (communicationActivity is not { } current)
            { return "Automatic call detection isn't available in this app instance." + fallback; }

            var status = !current.IsQualified ? "Automatic call detection isn't available on this PC." + fallback
                : current.Selection == CommunicationActivitySelection.None ? "Call detection is off." + fallback
                : current.CurrentState switch
                {
                    CallState.Suspected => "Windows noticed audio from a call app. You might be in a call.",
                    CallState.Clear => "No call is currently detected.",
                    _ => $"{AssistantName} can't tell whether you're in a call. Call protections stay on. Use Refresh in the Call detection menu to check again.",
                };
            return status + DescribeCommunicationActivityEvidence(current) + " Call detection does not record audio.";
        }
    }

    private string DescribeCommunicationActivityEvidence(CommunicationActivityCallStateService current) =>
        (current.PreferencesAvailable ? "" : $" Your saved choice couldn’t be read, so {AssistantName} stays quiet.")
        + (current.ResourceReleaseFailed ? $" Call detection couldn't stop cleanly. Close and reopen {AssistantName} before using it again." : "")
        + (current.Observation is { } observed ? $" Last checked {LocalTimeDisplay.Format(observed.ObservedAt)}." : "");

    private void OnCommunicationActivityChanged(object? sender, EventArgs args) =>
        uiDispatcher.Post(() =>
        {
            if (disposed) { return; }
            OnPropertyChanged(nameof(CommunicationActivityStatus));
            OnPropertyChanged(nameof(CallDetectionSettingsStatus));
            OnPropertyChanged(nameof(IsCommunicationActivityOn));
            OnPropertyChanged(nameof(CanEnableCommunicationActivity));
            OnPropertyChanged(nameof(CanChangeCommunicationActivity));
        });

    internal async Task ExecuteCommunicationActivityAsync(CommunicationActivityCommand command,
        SecurityAuditInitiator initiator)
    {
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            ShowFailure("Clarify the communications observation setting.", command.Error!);
            return;
        }
        if (command.Operation is AppearanceCommandOperation.Get or AppearanceCommandOperation.List)
        {
            if (IsResponseInteractionPending) { Transcript = CommunicationActivityStatus; return; }
            PresentResponse(AssistantState.Information, "Communications activity observations.", CommunicationActivityStatus, refreshOutput: false);
            forceVisualResponse = true;
            NotifyOutputPolicyChanged();
            return;
        }
        if (communicationActivityConfiguration is null || !IsCallMutationHostEligible
            || IsResponseInteractionPending || communicationActivityApplying
            || initiator == SecurityAuditInitiator.LocalUser && Volatile.Read(ref manualCallNativeAvailable) != 1)
        {
            Transcript = "Communication source selection requires the current owning unlocked host and a fresh Settings or typed/activated request; nothing was saved.";
            return;
        }
        var origin = OriginalOrigin(initiator);
        if (!AdmitVoiceOptionMutation("configuration.communication-activity", initiator)) { return; }
        var input = CaptureManualCallInput(origin, CallPolicyRevision);
        var nativeRevision = Interlocked.Read(ref manualCallNativeRevision);
        bool Current() => input.Eligible() && !IsResponseInteractionPending && (initiator != SecurityAuditInitiator.LocalUser
            || nativeRevision == Interlocked.Read(ref manualCallNativeRevision)
                && Volatile.Read(ref manualCallNativeAvailable) == 1);
        var revision = CallPolicyRevision;
        communicationActivityApplying = true;
        try
        {
            var result = await communicationActivityConfiguration.SelectAsync(command.Selection, origin,
                revision, communicationPolicy, Current, CancellationToken.None);
            Transcript = $"{result}. {CommunicationActivityStatus}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Selecting communications activity observations");
            if (!disposed) { Transcript = "Communication activity selection was not confirmed. Inspect preference and resource evidence in Settings. " + CommunicationActivityStatus; }
        }
        finally
        {
            communicationActivityApplying = false;
            OnCommunicationActivityChanged(this, EventArgs.Empty);
        }
    }
}