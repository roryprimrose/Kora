using Kora.Application.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private MicrophoneCommandReview? microphoneCommandReview;
    private sealed record MicrophoneCommandReview(MicrophoneVoiceCommand.Operation Operation, MicrophoneDevice Device,
        long Topology, long ConsentRevision, long RecoveryRevision, RequestOrigin Origin, Func<bool> Current,
        Func<bool> PresentationCurrent, string Readback);

    private async Task ExecuteMicrophoneVoiceAsync(MicrophoneVoiceCommand command, SecurityAuditInitiator initiator, bool prefixed)
    {
        if (!timingSuggestionWork.IsCompleted || !consentPersistence.IsCompleted || startupPresentationActive)
        {
            ShowFailure("Microphone review unavailable.", "Wait for the current configuration operation to finish.");
            return;
        }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        timingSuggestionWork = completion.Task;
        try { await ControlMicrophoneVoiceAsync(command, initiator, prefixed); }
        finally { timingSuggestionWork = Task.CompletedTask; completion.SetResult(); }
    }

    private async Task ControlMicrophoneVoiceAsync(MicrophoneVoiceCommand command, SecurityAuditInitiator initiator, bool prefixed)
    {
        var origin = OriginalOrigin(initiator);
        bool Admitted() => !disposed && !lifecycleAdmissionClosed && IsCallMutationHostEligible && !IsProtectedCall
            && !IsResponseInteractionPending && HasVoiceConsent && microphoneCatalogCurrent && !IsRefreshingMicrophones
            && MicrophoneAccessStatus.State == MicrophoneAccessState.Allowed
            && privacyObservation.Current.MicrophoneAccess == MicrophoneAccessState.Allowed
            && privacyObservation.Current.TopologyRevision == catalogPrivacyRevision
            && SelectedMicrophone is { } selected && privacyObservation.Current.CanCaptureFrom(selected)
            && EffectiveMicrophone is not null && voiceOwnershipEligible()
            && (origin != RequestOrigin.ActivatedVoice || prefixed && IsVoiceEnabled && CallObservation.AllowActivation);
        string? refusal = null;
        try
        {
            if (!Admitted())
            { throw new InvalidOperationException("Existing consent and permitted capture are required. First consent or revoked consent can only be granted by the native click."); }
            if (command.Action == MicrophoneVoiceCommand.Operation.Cancel)
            {
                microphoneCommandReview = null;
                ShowInformation("Microphone review cancelled.", "No device, consent or listening change was requested.");
                return;
            }
            if (command.Action == MicrophoneVoiceCommand.Operation.Confirm)
            {
                var review = microphoneCommandReview ?? throw new InvalidOperationException("Review the exact microphone operation first; confirmation is separate.");
                if (review.Origin != origin || !review.Current())
                { throw new InvalidOperationException("The microphone review, consent, channel or device changed."); }
                if (origin == RequestOrigin.ActivatedVoice)
                { await SpeakExactQuestionAsync(review.Readback, () => Admitted() && review.Current(), CancellationToken.None); }
                if (!Admitted() || !review.Current())
                {
                    refusal = "The microphone input or app access changed during the review. Review the current microphone and listening permission before making a new request.";
                    throw new InvalidOperationException("Microphone admission changed during readback.");
                }
                microphoneCommandReview = null;
                var saved = false;
                if (review.Operation == MicrophoneVoiceCommand.Operation.Select)
                {
                    saved = await SelectMicrophonePreferenceAsync(review.Device, review.Topology, initiator, CancellationToken.None);
                }
                else
                {
                    var action = review.Operation == MicrophoneVoiceCommand.Operation.ReconfirmConsent
                        ? "configuration.voice-consent" : "configuration.listening-enabled";
                    var audit = await StartAuditAsync(SecurityAuditCategory.ConfigurationWrite, action, initiator, DeviceLocalPreferencesTarget);
                    try
                    {
                        if (!Admitted() || !review.Current())
                        { throw new InvalidOperationException("Microphone authority changed during requested audit."); }
                        if (review.Operation == MicrophoneVoiceCommand.Operation.ReconfirmConsent)
                        {
                            await SetVoiceConsentAsync(true);
                            saved = HasVoiceConsent && voiceConsentPreferences.Load() == true
                                && Interlocked.Read(ref consentRevision) == review.ConsentRevision + 1;
                            if (!saved && Interlocked.Read(ref consentRevision) == review.ConsentRevision + 1)
                            {
                                HoldVoiceInput("Microphone closed · consent reconfirmation readback is unconfirmed");
                                await StopListeningAsync();
                            }
                        }
                        else
                        {
                            await StartListeningAsync(origin, CallPolicyRevision, explicitListeningRecovery: true);
                            saved = HasVoiceConsent && IsVoiceEnabled && !listeningStop.IsHeld;
                        }
                    }
                    catch
                    {
                        await CompleteAuditAsync(audit, SecurityAuditOutcome.Failed, "microphone-change-unconfirmed");
                        throw;
                    }
                    await CompleteAuditAsync(audit, saved ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Failed,
                        saved ? null : "microphone-change-unconfirmed");
                }
                if (!review.PresentationCurrent())
                { throw new InvalidOperationException("Microphone authority changed before result presentation; inspect saved state and audit."); }
                ShowInformation(saved ? "Microphone change confirmed." : "Microphone change unconfirmed.",
                    saved ? review.Readback : "Inspect saved state and audit. No automatic retry or rollback.");
                return;
            }
            var device = command.Action == MicrophoneVoiceCommand.Operation.Select
                ? Microphones.SingleOrDefault(item => string.Equals(item.Id, command.DeviceId, StringComparison.Ordinal))
                : SelectedMicrophone;
            if (device is null || !Microphones.Contains(device)
                || !device.IsSystemDefault && !privacyObservation.Current.CanCaptureFrom(device))
            { throw new InvalidOperationException("Select one exact currently listed available device ID; names and unavailable devices are refused."); }
            var topology = MicrophoneTopologyRevision;
            var consent = Interlocked.Read(ref consentRevision);
            var recovery = Interlocked.Read(ref voiceRecoveryRevision);
            var privacy = privacyObservation.Current.TopologyRevision;
            var call = CallPolicyRevision;
            var owner = settingsOwnershipRevision();
            var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
            var name = AssistantName;
            var selectedMicrophoneAtReview = SelectedMicrophone;
            var expires = TimeProvider.System.GetUtcNow().AddSeconds(60);
            bool PresentationCurrent() => !disposed && IsCallMutationHostEligible && HasVoiceConsent && !IsProtectedCall
                && !IsResponseInteractionPending && privacy == privacyObservation.Current.TopologyRevision
                && call == CallPolicyRevision && owner == settingsOwnershipRevision()
                && binding == Interlocked.Read(ref settingsOwnershipBindingRevision)
                && string.Equals(name, AssistantName, StringComparison.Ordinal);
            bool Current() => Admitted() && topology == MicrophoneTopologyRevision && consent == Interlocked.Read(ref consentRevision)
                && recovery == Interlocked.Read(ref voiceRecoveryRevision)
                && PresentationCurrent() && SelectedMicrophone == selectedMicrophoneAtReview
                && TimeProvider.System.GetUtcNow() < expires
                && Microphones.Any(item => ReferenceEquals(item, device));
            var text = $"Microphone: {device.Name}; exact device ID {device.Id}. Existing ongoing microphone consent: granted. "
                + $"Current selected microphone: {SelectedMicrophone!.Name}; ID {SelectedMicrophone.Id}. "
                + (command.Action switch
                {
                    MicrophoneVoiceCommand.Operation.Select => "Proposed: save only this exact microphone preference; capture remains held after a device change.",
                    MicrophoneVoiceCommand.Operation.ReconfirmConsent => "Proposed: re-confirm existing consent only. No new or wider consent is granted.",
                    MicrophoneVoiceCommand.Operation.RecoverListening => "Proposed: end the listening-stop hold and restore already-permitted listening readiness.",
                    _ => $"Listening readiness: {(IsVoiceEnabled ? "enabled" : "held")}. No change.",
                });
            microphoneCommandReview = null;
            if (origin == RequestOrigin.ActivatedVoice)
            { await SpeakExactQuestionAsync(text, Current, CancellationToken.None); }
            if (!Current())
            {
                refusal = "The microphone input or app access changed during the review. Review the current microphone and listening permission before making a new request.";
                throw new InvalidOperationException("Microphone admission changed during readback.");
            }
            if (command.Action != MicrophoneVoiceCommand.Operation.Status)
            { microphoneCommandReview = new(command.Action, device, topology, consent, recovery, origin, Current, PresentationCurrent, text); }
            ShowInformation("Microphone review.", text + (command.Action == MicrophoneVoiceCommand.Operation.Status ? string.Empty
                : " Nothing changed. Separately say confirm microphone change or cancel microphone review within 60 seconds."));
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException
            or ArgumentException or OperationCanceledException)
        {
            microphoneCommandReview = null;
            ApplicationLog.Error(logger, exception, "Controlling an exact consent-bound microphone review");
            if (!disposed && IsHostInputEligible)
            {
                ShowFailure("Microphone operation refused.", refusal
                    ?? "The microphone request could not be confirmed. Review the microphone, listening permission and audit result before making another change.",
                    [new(ResponseActionKind.OpenSettings, "Open microphone settings", "settings.speech-audio.input")]);
            }
        }
    }
}
