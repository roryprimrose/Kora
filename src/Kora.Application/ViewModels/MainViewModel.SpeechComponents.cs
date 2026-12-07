using Kora.Application.Dependencies;
using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly SpeechComponentSetupService? speechComponentSetup;
    private Func<bool> speechComponentNativeLifetime = static () => false;
    private bool speechComponentCommandActive;
    private CancellationTokenSource? speechComponentCommandCancellation;
    private RequestOrigin speechComponentCommandOrigin;
    private SecurityAuditInitiator speechComponentCommandInitiator;
    private PendingSpeechComponentCommand? pendingSpeechComponentCommand;
    private sealed record PendingSpeechComponentCommand(SpeechComponentSetupPlan Plan, RequestOrigin Origin,
        SecurityAuditInitiator Initiator, Func<bool> Eligible, Func<HostActivity> Continuation, string Readback);

    public static string SpeechComponentRemovalWarning =>
        "Removing the active recognizer means voice input will stop working after removal. "
        + "Reinstall remains available using the native controls in Settings > Speech & audio. "
        + "No microphone consent, saved choice or other profile is changed.";

    public IReadOnlyList<SpeechComponentDefinition> SpeechComponentOffers => speechComponentSetup?.Offers ?? [];
    public IReadOnlyList<SpeechComponentDefinition> SpeechComponentInspectionTargets => speechComponentSetup?.Components ?? [];
    public bool IsSpeechComponentSetupAvailable => speechComponentSetup is not null;

    public void BindSpeechComponentNativeLifetime(Func<bool> lifetime)
    {
        ArgumentNullException.ThrowIfNull(lifetime);
        speechComponentNativeLifetime = lifetime;
        NotifyWakeWord();
    }

    public Task<SpeechComponentReadiness> InspectSpeechComponentAsync(SpeechComponentIdentity identity,
        CancellationToken cancellationToken) => RequireSpeechComponentSetup().InspectAsync(identity, cancellationToken);

    public Task<SpeechComponentSetupPlan> ReviewSpeechComponentAsync(SpeechComponentIdentity identity,
        SpeechComponentOperation operation, CancellationToken cancellationToken)
    {
        var setup = RequireSpeechComponentSetup();
        var nativeLifetime = speechComponentNativeLifetime;
        var origin = OriginalOrigin();
        var hostEligible = CaptureConfigurationControlEligibility(origin);
        var savedInput = speechInputConfiguration?.Get();
        var selectedProfile = SelectedSpeechInputProfile;
        var resource = SelectedSpeechInputResource;
        var residency = SelectedSpeechInputResidency;
        var expectedVoiceConsent = HasVoiceConsent;
        bool Eligible() => hostEligible() && !IsResponseInteractionPending
            && HasVoiceConsent == expectedVoiceConsent
            && speechInputConfiguration?.Get() == savedInput && SelectedSpeechInputProfile == selectedProfile
            && SelectedSpeechInputResource == resource && SelectedSpeechInputResidency == residency
            && ReferenceEquals(nativeLifetime, speechComponentNativeLifetime) && nativeLifetime();
        return setup.ReviewAsync(identity, operation, Eligible, cancellationToken);
    }

    public Task<SpeechComponentReadiness> ApplySpeechComponentAsync(SpeechComponentSetupPlan plan, bool consent,
        IProgress<string> progress, CancellationToken cancellationToken) =>
        RequireSpeechComponentSetup().ApplyAsync(plan, consent, progress, cancellationToken);

    private async Task ExecuteSpeechComponentCommandAsync(SpeechInputCommand.ComponentAction command, SecurityAuditInitiator initiator)
    {
        var origin = OriginalOrigin(initiator);
        if (command.Decision == false)
        {
            var cancellationOrigin = speechComponentCommandActive ? speechComponentCommandOrigin : pendingSpeechComponentCommand?.Origin;
            var cancellationInitiator = speechComponentCommandActive ? speechComponentCommandInitiator : pendingSpeechComponentCommand?.Initiator;
            if (cancellationOrigin is { } originalOrigin
                && (origin != originalOrigin || initiator != cancellationInitiator))
            {
                Transcript = "The active speech component operation belongs to another original channel.";
                return;
            }
            pendingSpeechComponentCommand = null;
            speechComponentCommandCancellation?.Cancel();
            Transcript = "Speech component review cancelled; any active operation must finish cancellation. Inspect before a fresh retry.";
            return;
        }
        if (speechComponentCommandActive || speechInputActive)
        {
            Transcript = "A speech operation is active. Wait for its exact outcome before another component command.";
            return;
        }
        var hostEligible = CaptureAudioControlEligibility(origin);
        bool Admitted() => !disposed && hostEligible()
            && origin is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice
            && initiator is SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand
            && (initiator != SecurityAuditInitiator.VoiceCommand || origin == RequestOrigin.ActivatedVoice)
            && (origin != RequestOrigin.ActivatedVoice || !IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls);
        speechComponentCommandActive = true;
        speechComponentCommandOrigin = origin;
        speechComponentCommandInitiator = initiator;
        using var cancellation = new CancellationTokenSource();
        speechComponentCommandCancellation = cancellation;
        var token = cancellation.Token;
        PendingSpeechComponentCommand? applying = null;
        try
        {
            var setup = speechComponentSetup ?? throw new InvalidOperationException("Speech component setup is unavailable.");
            if (!Admitted()) { throw new InvalidOperationException("Speech component command admission is unavailable."); }
            if (command.Decision == true)
            {
                var pending = pendingSpeechComponentCommand
                    ?? throw new InvalidOperationException("Review one exact speech component before confirming.");
                if (origin != pending.Origin || initiator != pending.Initiator || !pending.Eligible())
                { throw new InvalidOperationException("The speech component review or original channel changed. Review again."); }
                pendingSpeechComponentCommand = null;
                if (origin == RequestOrigin.ActivatedVoice)
                { await SpeakExactQuestionAsync(pending.Readback, pending.Eligible, token); }
                applying = pending;
                await ApplySpeechComponentCommandAsync(pending, setup, token);
                return;
            }
            pendingSpeechComponentCommand = null;
            if (command.Operation is null)
            {
                ShowInformation("Speech component offers.", string.Join(Environment.NewLine,
                    setup.Offers.Select(component => component.Identity.ComponentId + ": " + component.Name))
                    + Environment.NewLine + SpeechInputCommand.ComponentSyntax);
                return;
            }
            if (command.Operation is not (SpeechComponentOperation.Prepare or SpeechComponentOperation.Remove))
            { throw new InvalidOperationException("Only exact component installation or removal can be reviewed by this command."); }
            var component = setup.Components.SingleOrDefault(item =>
                string.Equals(item.Identity.ComponentId, command.ComponentId, StringComparison.Ordinal))
                ?? throw new InvalidOperationException("Use one exact currently listed speech component ID.");
            var saved = speechInputConfiguration?.Get();
            var profile = SelectedSpeechInputProfile;
            var resource = SelectedSpeechInputResource;
            var residency = SelectedSpeechInputResidency;
            var name = AssistantName;
            var consent = HasVoiceConsent;
            var owner = settingsOwnershipRevision();
            var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
            var voiceBinding = Interlocked.Read(ref voiceOwnershipBindingRevision);
            var expires = TimeProvider.System.GetUtcNow().AddMinutes(5);
            bool Eligible() => !token.IsCancellationRequested && Admitted() && speechInputConfiguration?.Get() == saved
                && SelectedSpeechInputProfile == profile && SelectedSpeechInputResource == resource
                && SelectedSpeechInputResidency == residency && HasVoiceConsent == consent
                && settingsOwnershipRevision() == owner && Interlocked.Read(ref settingsOwnershipBindingRevision) == binding
                && Interlocked.Read(ref voiceOwnershipBindingRevision) == voiceBinding
                && string.Equals(AssistantName, name, StringComparison.Ordinal)
                && TimeProvider.System.GetUtcNow() < expires;
            var plan = await setup.ReviewAsync(component.Identity, command.Operation.Value, Eligible, token);
            var storage = plan.ExpectedStorage;
            if (storage.Ownership != SpeechComponentOwnership.Missing
                && (storage.ExactBytes is null || storage.Inventory is null
                    || storage.Ownership is not (SpeechComponentOwnership.Managed or SpeechComponentOwnership.RemovalPending)))
            { throw new InvalidOperationException("The complete current managed inventory and bytes must be known before command review."); }
            var readback = plan.Disclosure + Environment.NewLine
                + "Exact component: " + component.Identity.ComponentId + ", revision " + component.Identity.Revision + ". "
                + "Planned asset inventory: " + string.Join("; ", component.Assets.Select(asset =>
                    asset.Name + ", " + asset.SizeBytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes, SHA256 " + asset.Sha256))
                + Environment.NewLine + (storage.Ownership == SpeechComponentOwnership.Missing
                    ? "Current managed inventory: absent; 0 bytes."
                    : $"Current managed inventory: {storage.Inventory}. Exact total bytes: {storage.ExactBytes}.")
                + (plan.Operation == SpeechComponentOperation.Remove
                    ? Environment.NewLine + plan.RemovalDisclosure + Environment.NewLine + SpeechComponentRemovalWarning : string.Empty)
                + Environment.NewLine + "Separately confirm settings.speech-audio.input.components component or cancel settings.speech-audio.input.components component.";
            var pendingReview = new PendingSpeechComponentCommand(plan, origin, initiator, Eligible,
                HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Storage), readback);
            bool? reply = null;
            if (origin == RequestOrigin.ActivatedVoice)
            {
                reply = await SpeakExactQuestionAsync(readback, Eligible,
                    new("confirm settings.speech-audio.input.components component", "cancel settings.speech-audio.input.components component"), token);
            }
            if (!Eligible()) { throw new InvalidOperationException("Speech component admission changed during review readback."); }
            if (reply == true)
            {
                applying = pendingReview;
                await ApplySpeechComponentCommandAsync(pendingReview, setup, token);
                return;
            }
            if (reply == false)
            {
                ShowInformation("Speech component review cancelled.", "No component operation was confirmed.");
                return;
            }
            pendingSpeechComponentCommand = pendingReview;
            PresentResponse(AssistantState.Information, "Review speech component.", readback, refreshOutput: false);
        }
        catch (OperationCanceledException)
        {
            pendingSpeechComponentCommand = null;
            if (!disposed) { Transcript = "Speech component operation cancelled. Inspect before reviewing a fresh retry."; }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException or HttpRequestException or TimeoutException)
        {
            pendingSpeechComponentCommand = null;
            ApplicationLog.Error(logger, exception, "Reviewing or applying an exact speech component command");
            if (!disposed && IsHostInputEligible)
            {
                var recovery = applying is { } failed && failed.Eligible() && failed.Plan.RemovalRecovery is { } observed
                    ? Environment.NewLine + "Removal remains Unavailable. " + observed.Description
                        + "\nExact remaining inventory: " + (observed.Storage?.Inventory ?? "Unknown")
                        + "; bytes: " + (observed.Storage?.ExactBytes?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "Unknown") + "."
                    : string.Empty;
                ShowFailure("Speech component operation refused.", "The cause is unknown." + recovery
                    + " Inspect before a separate fresh review; no automatic retry.");
            }
        }
        finally
        {
            speechComponentCommandCancellation = null;
            speechComponentCommandActive = false;
        }
    }

    private async Task ApplySpeechComponentCommandAsync(PendingSpeechComponentCommand pending, SpeechComponentSetupService setup,
        CancellationToken token)
    {
        using var continuation = pending.Continuation();
        try
        {
            var result = await setup.ApplyAsync(pending.Plan, true, new Progress<string>(), token, pending.Initiator);
            continuation.Complete(HostOperationOutcome.Completed);
            if (pending.Eligible())
            { PresentResponse(AssistantState.Information, "Speech component operation completed.", result.Description, refreshOutput: false); }
        }
        catch (OperationCanceledException)
        {
            continuation.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch
        {
            continuation.Complete(HostOperationOutcome.Failed);
            throw;
        }
    }

    private SpeechComponentSetupService RequireSpeechComponentSetup()
    {
        if (speechComponentSetup is null || speechComponentCommandActive || speechInputActive
            || !IsCallMutationHostEligible || IsResponseInteractionPending
            || !speechComponentNativeLifetime() || HostActivityOriginIsNotLocal())
        {
            throw new InvalidOperationException("Optional speech setup requires the current unlocked owning Settings host with no pending review.");
        }
        return speechComponentSetup;
    }

    private static bool HostActivityOriginIsNotLocal() =>
        Kora.Core.Diagnostics.HostActivity.Current?.Request.Origin != RequestOrigin.LocalUi;
}