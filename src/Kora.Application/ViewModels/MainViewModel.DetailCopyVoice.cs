using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using static Kora.Application.Presentation.IDetailCopyVoiceTarget;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly Dictionary<object, IDetailCopyVoiceTarget> detailCopyVoiceTargets = [];
    private long detailCopyVoiceRevision;
    private bool detailCopyVoiceBusy;
    private DetailCopyVoiceReview? detailCopyVoiceReview;
    private Func<bool>? detailCopyVoiceReviewed;
    private TimeProvider detailCopyVoiceTime = TimeProvider.System;

    public void BindDetailCopyVoice(object owner, IDetailCopyVoiceTarget target, TimeProvider? time = null)
    {
        detailCopyVoiceTargets[owner] = target;
        if (time is not null) { detailCopyVoiceTime = time; }
        InvalidateDetailCopyVoice();
    }

    public void UnbindDetailCopyVoice(object owner)
    {
        detailCopyVoiceTargets.Remove(owner);
        InvalidateDetailCopyVoice();
    }

    public void InvalidateDetailCopyVoice()
    {
        Interlocked.Increment(ref detailCopyVoiceRevision);
        ClearDetailCopyVoiceReview();
    }

    private void ClearDetailCopyVoiceReview()
    {
        detailCopyVoiceReview = null;
        detailCopyVoiceReviewed = null;
    }

    private sealed record DetailCopyVoiceInput(Func<bool> IsCurrent);

    private DetailCopyVoiceInput CaptureDetailCopyVoiceInput(string input, SecurityAuditInitiator initiator)
    {
        var activated = initiator == SecurityAuditInitiator.VoiceCommand
            && OriginalOrigin(initiator) == RequestOrigin.ActivatedVoice
            && isAssistantNameAvailable && HasCurrentNameActivation(input);
        var revision = Interlocked.Read(ref detailCopyVoiceRevision);
        var privacy = privacyObservation.Current.TopologyRevision;
        var call = CallPolicyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        var voiceOwner = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var recovery = Volatile.Read(ref voiceRecoveryRevision);
        return new(() => activated && !disposed && CanRevealPrivatePresentation && IsHostInputEligible
            && !IsResponseInteractionPending && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && activeCustomizationVoice is null
            && HasVoiceConsent && IsVoiceEnabled && voiceOwnershipEligible()
            && IsSpeechResponseEnabled && IsSpeechOutputAvailable && EffectiveResponseMode != ResponseOutputMode.VisualOnly
            && !IsCallVisualOverrideActive && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls)
            && privacy == privacyObservation.Current.TopologyRevision && call == CallPolicyRevision
            && name == assistantNameConfiguration.Get().Revision && owner == auditImpactOwnerRevision()
            && voiceOwner == Interlocked.Read(ref voiceOwnershipBindingRevision)
            && recovery == Volatile.Read(ref voiceRecoveryRevision)
            && revision == Interlocked.Read(ref detailCopyVoiceRevision));
    }

    private const string DetailCopyVoiceRefused = "Details copy wasn't confirmed. Focus one current Details view, "
        + "select a nonempty range for selection copy, and request copy details all, source or selection when private speech is permitted. "
        + "Listen to the review, then separately say confirm details copy or cancel details copy. No successful clipboard write is claimed.";

    private async Task ExecuteDetailCopyVoiceAsync(DetailCopyVoiceCommand command, DetailCopyVoiceInput input)
    {
        Transcript = DetailCopyVoiceRefused;
        if (detailCopyVoiceBusy)
        { InvalidateDetailCopyVoice(); return; }
        if (command.Action is null || !input.IsCurrent())
        { ClearDetailCopyVoiceReview(); return; }
        detailCopyVoiceBusy = true;
        SecurityAuditEvent? audit = null;
        var outcome = SecurityAuditOutcome.Failed;
        var terminal = DetailCopyVoiceRefused;
        bool? reply = null;
        try
        {
            var previous = detailCopyVoiceReview;
            var reviewed = detailCopyVoiceReviewed;
            ClearDetailCopyVoiceReview();
            if (command.Action == DetailCopyVoiceCommand.Operation.Cancel)
            {
                terminal = "Details copy review cancelled. Nothing was copied by this review.";
                return;
            }
            if (command.Action == DetailCopyVoiceCommand.Operation.Confirm)
            {
                if (previous is null || reviewed is null)
                { terminal = "Details copy wasn't confirmed. No completed current review is available. Request a new Details copy review."; return; }
                if (!reviewed() || !previous.IsCurrent())
                { terminal = "Details copy wasn't confirmed. The review expired or its source, focus, selection or permission changed. Request a new review."; return; }
                bool Current() => input.IsCurrent() && reviewed() && previous.IsCurrent();
                audit = await StartAuditAsync(SecurityAuditCategory.ApplicationExecution, "details-copy",
                    SecurityAuditInitiator.VoiceCommand, previous.Operation.ToString().ToLowerInvariant());
                if (!Current()) { outcome = SecurityAuditOutcome.Denied; return; }
                var result = await previous.Copy(Current);
                outcome = result.Outcome switch
                {
                    DetailCopyOutcome.Copied => SecurityAuditOutcome.Succeeded,
                    DetailCopyOutcome.Refused => SecurityAuditOutcome.Denied,
                    _ => SecurityAuditOutcome.Failed,
                };
                terminal = result.Outcome == DetailCopyOutcome.Copied
                    ? $"Details copied outside {AssistantName}. Other applications can read the clipboard."
                    : DetailCopyVoiceRefused;
                return;
            }
            var targets = detailCopyVoiceTargets.Values.Where(target => target.IsCurrent).ToArray();
            if (targets.Length != 1) { return; }
            var exact = targets[0].Capture(command.Action.Value);
            if (exact is null) { return; }
            var opened = detailCopyVoiceTime.GetUtcNow();
            bool ReviewCurrent() => input.IsCurrent() && exact.IsCurrent()
                && detailCopyVoiceTime.GetUtcNow() >= opened && detailCopyVoiceTime.GetUtcNow() < opened.AddSeconds(60)
                && detailCopyVoiceTargets.Values.Count(target => target.IsCurrent) == 1;
            var what = exact.Operation switch
            {
                DetailCopyVoiceCommand.Operation.All => "the complete active Details view",
                DetailCopyVoiceCommand.Operation.Source => "the exact Details source",
                _ => "the current Details selection",
            };
            var readback = $"Copy {what}, {exact.Metadata.Characters.ToString(System.Globalization.CultureInfo.InvariantCulture)} characters. "
                + (exact.Metadata.IncludesSanitizedFormatting
                    ? "Sanitized formatting is included with Unicode plain text. " : "Unicode plain text only; no formatting is included. ")
                + "Other applications can read the clipboard, including clipboard history or sync. The copied content will not be spoken. "
                + "This review expires after 60 seconds. Say exactly confirm details copy or cancel details copy.";
            reply = await SpeakExactQuestionAsync(readback, ReviewCurrent,
                new("confirm details copy", "cancel details copy"), CancellationToken.None);
            if (!ReviewCurrent()) { return; }
            if (reply is null && AreConversationalRepliesEnabled) { return; }
            detailCopyVoiceReview = exact;
            detailCopyVoiceReviewed = ReviewCurrent;
            terminal = "Details copy readback completed. Separately say confirm details copy or cancel details copy.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ClearDetailCopyVoiceReview();
            ReportHostInteractionFailure(DetailCopyVoiceRefused);
        }
        finally
        {
            try
            {
                if (audit is not null) { await CompleteAuditAsync(audit, outcome); }
            }
            finally { detailCopyVoiceBusy = false; }
            Transcript = terminal;
        }
        if (reply is { } confirm)
        {
            await ExecuteDetailCopyVoiceAsync(new(confirm ? DetailCopyVoiceCommand.Operation.Confirm : DetailCopyVoiceCommand.Operation.Cancel),
                CaptureDetailCopyVoiceInput(AssistantName + ", confirm details copy", SecurityAuditInitiator.VoiceCommand));
        }
    }
}
