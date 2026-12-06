using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<ExactGrantsViewModel?>? grantVoiceTarget;
    private long grantVoiceBinding;
    private ExactGrantInspection? grantVoicePreview;
    private ExactGrantsViewModel? grantVoiceOwner;
    private Func<bool>? grantVoiceEligible;
    private bool grantVoicePending;

    public void BindGrantVoiceTarget(Func<ExactGrantsViewModel?>? capture)
    {
        grantVoiceTarget = capture;
        Interlocked.Increment(ref grantVoiceBinding);
        ClearGrantVoiceReview();
    }

    private Func<bool> CaptureExactVoiceControlEligibility(string input, SecurityAuditInitiator initiator)
    {
        var privacy = privacyObservation.Current.TopologyRevision;
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var call = CallPolicyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        var surface = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var activated = initiator == SecurityAuditInitiator.VoiceCommand
            && OriginalOrigin(initiator) == RequestOrigin.ActivatedVoice
            && isAssistantNameAvailable && HasCurrentNameActivation(input);
        return () => activated && !disposed && IsHostInputEligible && CanRevealPrivatePresentation
            && IsVoiceEnabled && HasVoiceConsent && voiceOwnershipEligible()
            && !IsResponseInteractionPending && composerDictation?.IsActive != true
            && promptInputVoice?.IsActive != true && questionVoiceReplies?.IsActive != true
            && activeCustomizationVoice is null && privacyObservation.Current.TopologyRevision == privacy
            && Interlocked.Read(ref voiceRecoveryRevision) == recovery && CallPolicyRevision == call
            && assistantNameConfiguration.Get().Revision == name && auditImpactOwnerRevision() == owner
            && Interlocked.Read(ref workspaceSurfaceInputRevision) == surface
            && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls);
    }

    private async Task ExecuteGrantVoiceCommandAsync(GrantVoiceCommand command, string input, SecurityAuditInitiator initiator)
    {
        const string refused = "Grant revocation refused. Inspect exactly one active grant in the open private permission view, review, then separately confirm. Batch revocation stays native.";
        const string historyRefused = "Grant history could not be read by voice. Open Permission grants and inspect one exact grant, then say grant history read when speech is permitted.";
        var history = command.Action is GrantVoiceCommand.Operation.HistoryRead or GrantVoiceCommand.Operation.HistoryNext;
        var eligible = CaptureExactVoiceControlEligibility(input, initiator);
        var binding = Interlocked.Read(ref grantVoiceBinding);
        if (grantVoicePending || command.Action is null || !eligible())
        { ClearGrantVoiceReview(); Transcript = history ? historyRefused : refused; return; }
        grantVoicePending = true;
        bool? reply = null;
        try
        {
            if (history)
            {
                ClearGrantVoiceReview();
                var captureHistory = grantVoiceTarget;
                var targetHistory = captureHistory?.Invoke();
                var exactHistory = targetHistory?.CaptureVoiceHistoryTarget();
                if (targetHistory is null || exactHistory is null) { Transcript = historyRefused; return; }
                bool CurrentHistory() => eligible() && binding == Interlocked.Read(ref grantVoiceBinding)
                    && ReferenceEquals(captureHistory!(), targetHistory) && targetHistory.IsVoiceHistoryTargetCurrent(exactHistory);
                await SpeakExactQuestionAsync("Reading history for the inspected permission grant. No permissions will change.",
                    CurrentHistory, CancellationToken.None);
                await targetHistory.ReadHistoryVoiceAsync(command.Action == GrantVoiceCommand.Operation.HistoryNext,
                    CurrentHistory, SpeakExactQuestionAsync, CancellationToken.None);
                Transcript = targetHistory.Message;
                return;
            }
            if (command.Action == GrantVoiceCommand.Operation.Cancel)
            { ClearGrantVoiceReview(); Transcript = "Spoken grant revocation review cancelled. No authority changed."; return; }
            if (command.Action == GrantVoiceCommand.Operation.Confirm)
            {
                var exact = grantVoicePreview;
                var target = grantVoiceOwner;
                var reviewed = grantVoiceEligible;
                ClearGrantVoiceReview();
                if (exact is null || target is null || reviewed is null || !reviewed() || !target.IsVoicePreviewCurrent(exact))
                { Transcript = refused; return; }
                await target.RevokeVoiceAsync(exact, () => eligible() && reviewed(), CancellationToken.None);
                Transcript = target.Message;
                return;
            }
            ClearGrantVoiceReview();
            var capture = grantVoiceTarget;
            var current = capture?.Invoke();
            var preview = current?.CaptureVoicePreview();
            if (current is null || preview is null) { Transcript = refused; return; }
            bool Current() => eligible() && binding == Interlocked.Read(ref grantVoiceBinding)
                && ReferenceEquals(capture!(), current) && current.IsVoicePreviewCurrent(preview);
            var readback = current.VoiceReadback(preview);
            reply = await SpeakExactQuestionAsync(readback, Current,
                new("grant revocation confirm", "grant revocation cancel"), CancellationToken.None);
            if (!Current()) { Transcript = refused; return; }
            grantVoicePreview = preview;
            grantVoiceOwner = current;
            grantVoiceEligible = Current;
            Transcript = "Exact grant readback completed. Separately say grant revocation confirm or grant revocation cancel.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ClearGrantVoiceReview();
            ApplicationLog.Error(logger, exception, "Reviewing or revoking one exact grant by voice");
            Transcript = history ? historyRefused
                : "Grant revocation unconfirmed. Inspect current authority; no success, rollback or automatic retry is claimed.";
        }
        finally { grantVoicePending = false; }
        if (reply is { } confirm)
        {
            await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, () => ExecuteGrantVoiceCommandAsync(
                new(confirm ? GrantVoiceCommand.Operation.Confirm : GrantVoiceCommand.Operation.Cancel),
                AssistantName + ", grant revocation " + (confirm ? "confirm" : "cancel"), SecurityAuditInitiator.VoiceCommand));
        }
    }

    private void ClearGrantVoiceReview()
    {
        grantVoicePreview = null;
        grantVoiceOwner = null;
        grantVoiceEligible = null;
    }
}
