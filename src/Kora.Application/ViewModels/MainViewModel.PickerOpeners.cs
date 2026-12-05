using Kora.Application.Presentation;
using static Kora.Application.Presentation.IPickerOpenerTarget;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private IPickerOpenerTarget? pickerOpeners;
    private long pickerOpenerBinding;
    private bool pickerOpenerPending;
    public PickerOpenerOutcome PickerOpenerStatus { get; private set; } = PickerOpenerOutcome.Unavailable;

    public void BindPickerOpeners(IPickerOpenerTarget? target)
    {
        pickerOpeners = target;
        Interlocked.Increment(ref pickerOpenerBinding);
    }

    private async Task ExecutePickerOpenerAsync(PickerOpenerCommand command, SecurityAuditInitiator initiator,
        bool activationPrefixed)
    {
        const string refused = "Picker opener refused or unavailable. Select one current native target. No path, attachment, export or registration was admitted.";
        Transcript = refused;
        PickerOpenerStatus = PickerOpenerOutcome.Unavailable;
        var name = assistantNameConfiguration.Get().Revision;
        var call = CallPolicyRevision;
        var owner = auditImpactOwnerRevision();
        var voice = Volatile.Read(ref voiceRecoveryRevision);
        var binding = Interlocked.Read(ref pickerOpenerBinding);
        var port = pickerOpeners;
        var origin = OriginalOrigin(initiator);
        bool Admitted() => !disposed && IsHostInputEligible && CanRevealPrivatePresentation
            && !IsResponseInteractionPending && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && activeCustomizationVoice is null && !IsProtectedCall
            && call == CallPolicyRevision && owner == auditImpactOwnerRevision()
            && name == assistantNameConfiguration.Get().Revision && binding == Interlocked.Read(ref pickerOpenerBinding)
            && ReferenceEquals(port, pickerOpeners)
            && (origin != RequestOrigin.ActivatedVoice || HasVoiceConsent && IsVoiceEnabled && voiceOwnershipEligible()
                && voice == Volatile.Read(ref voiceRecoveryRevision));
        if (pickerOpenerPending || command.Action is not { } action || port is null || !isAssistantNameAvailable
            || initiator is not (SecurityAuditInitiator.VoiceCommand or SecurityAuditInitiator.TypedCommand)
            || origin is not (RequestOrigin.ActivatedVoice or RequestOrigin.LocalUi)
            || origin == RequestOrigin.ActivatedVoice && !activationPrefixed || !Admitted()) { return; }

        pickerOpenerPending = true;
        SecurityAuditEvent? audit = null;
        var outcome = SecurityAuditOutcome.Failed;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var target = await port.CaptureAsync(action);
            if (target is null || !target.IsCurrent()) { return; }
            bool Current() => Admitted() && target.IsCurrent();
            if (origin == RequestOrigin.ActivatedVoice)
            { await SpeakExactQuestionAsync(target.Readback, Current, CancellationToken.None); }
            if (!Current()) { PickerOpenerStatus = PickerOpenerOutcome.Stale; return; }
            audit = await StartAuditAsync(SecurityAuditCategory.ApplicationExecution, "picker.open",
                initiator, action.ToString().ToLowerInvariant());
            if (!Current()) { PickerOpenerStatus = PickerOpenerOutcome.Stale; outcome = SecurityAuditOutcome.Denied; return; }
            PickerOpenerStatus = await port.PresentAsync(target, Admitted, completion.Task);
            outcome = PickerOpenerStatus == PickerOpenerOutcome.Presented
                ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied;
            if (PickerOpenerStatus == PickerOpenerOutcome.Presented)
            { Transcript = "Native picker opened. Complete it using native controls; a selection starts a separate local-UI review. Nothing was attached, exported or registered by voice."; }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            PickerOpenerStatus = PickerOpenerOutcome.Failed;
            ReportHostInteractionFailure("Picker opener failed. Failure type: " + exception.GetType().Name);
            Transcript = refused;
        }
        finally
        {
            try
            {
                if (audit is not null) { await CompleteAuditAsync(audit, outcome); }
                completion.TrySetResult(audit is not null && outcome == SecurityAuditOutcome.Succeeded && Admitted());
            }
            finally
            {
                if (completion.TrySetResult(false)) { PickerOpenerStatus = PickerOpenerOutcome.Failed; Transcript = refused; }
                pickerOpenerPending = false;
            }
        }
    }
}
