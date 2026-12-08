using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record AttachmentRemovalVoiceReview(SessionFileAttachmentService.SessionAttachmentRemovalReview Exact, Func<bool> IsCurrent,
        Func<Func<bool>, CancellationToken, Task> Confirm);

    private Func<HostId<SessionIdentity>, Func<bool>, CancellationToken, Task<AttachmentRemovalVoiceReview>>? attachmentRemovalVoiceTarget;
    private Action? attachmentRemovalVoiceCancel;
    private long attachmentRemovalVoiceBinding;
    private AttachmentRemovalVoiceReview? attachmentRemovalVoiceReview;
    private Func<bool>? attachmentRemovalVoiceEligible;
    private bool attachmentRemovalVoicePending;

    public void BindAttachmentRemovalVoiceTarget(
        Func<HostId<SessionIdentity>, Func<bool>, CancellationToken, Task<AttachmentRemovalVoiceReview>>? capture,
        Action? cancel = null)
    {
        ClearAttachmentRemovalVoiceReview();
        attachmentRemovalVoiceTarget = capture;
        attachmentRemovalVoiceCancel = cancel;
        Interlocked.Increment(ref attachmentRemovalVoiceBinding);
    }

    private void ClearAttachmentRemovalVoiceReview()
    {
        attachmentRemovalVoiceReview = null;
        attachmentRemovalVoiceEligible = null;
    }

    private async Task ExecuteAttachmentRemovalVoiceAsync(AttachmentRemovalVoiceCommand command, string input,
        SecurityAuditInitiator initiator)
    {
        const string refused = "Attachment removal refused. Review one exact session attachment when private speech is permitted, then separately confirm that session.";
        var controlEligible = CaptureExactVoiceControlEligibility(input, initiator);
        bool Eligible() => controlEligible() && IsSpeechOutputAvailable
            && EffectiveResponseMode != Kora.Core.Voice.ResponseOutputMode.VisualOnly && !IsCallVisualOverrideActive;
        var binding = Interlocked.Read(ref attachmentRemovalVoiceBinding);
        if (attachmentRemovalVoicePending || command.Action is null || !Eligible())
        { ClearAttachmentRemovalVoiceReview(); Transcript = refused; return; }
        attachmentRemovalVoicePending = true;
        bool? reply = null;
        try
        {
            if (command.Action is AttachmentRemovalVoiceCommand.Operation.Confirm or AttachmentRemovalVoiceCommand.Operation.Cancel)
            {
                var review = attachmentRemovalVoiceReview;
                var reviewed = attachmentRemovalVoiceEligible;
                ClearAttachmentRemovalVoiceReview();
                if (review is null || reviewed is null || review.Exact.Removal.Session.Value != command.SessionId
                    || !reviewed() || !review.IsCurrent())
                { Transcript = refused; return; }
                if (command.Action == AttachmentRemovalVoiceCommand.Operation.Cancel)
                {
                    attachmentRemovalVoiceCancel?.Invoke();
                    Transcript = "Attachment removal review cancelled. No attachment removed.";
                    return;
                }
                await review.Confirm(() => Eligible() && reviewed() && review.IsCurrent(), CancellationToken.None);
                Transcript = "Exact attachment revoked and Kora-owned database copies removed. Original file unchanged. No undo.";
                return;
            }
            ClearAttachmentRemovalVoiceReview();
            var capture = attachmentRemovalVoiceTarget;
            if (capture is null) { Transcript = refused; return; }
            SessionSelectedTarget? selection = null;
            bool Admitted() => Eligible() && binding == Interlocked.Read(ref attachmentRemovalVoiceBinding)
                && (selection is null || selection.IsCurrent());
            if (command.UseSelectedTarget)
            {
                selection = CaptureSessionSelectedTarget(Eligible);
                command = command with { SessionId = selection.Target.Authority.SessionId.Value, UseSelectedTarget = false };
                await SpeakExactQuestionAsync(selection.Readback, Admitted, CancellationToken.None);
                if (!Admitted()) { Transcript = refused; return; }
            }
            var exact = await capture(new(command.SessionId), Admitted, CancellationToken.None);
            bool Current() => Admitted() && exact.Exact.Removal.Session.Value == command.SessionId && exact.IsCurrent()
                && (selection is null || exact.Exact.Target == selection.Target);
            var metadata = exact.Exact;
            var name = metadata.Target.Metadata?.Name.Value ?? SessionName.Default;
            var retentionState = metadata.Removal.ReplacementCopyVerificationPending || metadata.Removal.ReplacementSwapUnconfirmed
                ? "The attachment copies are held." : metadata.Removal.BodyRetained
                    ? "The attachment body is retained." : "The attachment body is no longer retained.";
            var readback = $"Remove the attachment from conversation {name}. Media type {metadata.Summary.MediaType}, "
                + $"{metadata.Summary.StoredBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)} stored bytes. {retentionState} "
                + "Kora will revoke this attachment and delete its owned database copies. The original file on disk is unchanged. No undo.";
            var suffix = command.SessionId.ToString("D");
            reply = await SpeakExactQuestionAsync(readback, Current,
                new("attachment removal confirm " + suffix, "attachment removal cancel " + suffix), CancellationToken.None);
            if (!Current()) { Transcript = refused; return; }
            attachmentRemovalVoiceReview = exact;
            attachmentRemovalVoiceEligible = Current;
            Transcript = "Attachment removal readback completed. Separately say attachment removal confirm or cancel followed by the same session ID.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ClearAttachmentRemovalVoiceReview();
            ApplicationLog.Error(logger, exception, "Reviewing or removing one exact attachment by voice");
            Transcript = "Attachment removal unconfirmed. Inspect the exact attachment and durable copy status; no success, rollback or automatic retry is claimed.";
        }
        finally { attachmentRemovalVoicePending = false; }
        if (reply is { } confirm)
        {
            var operation = confirm ? AttachmentRemovalVoiceCommand.Operation.Confirm : AttachmentRemovalVoiceCommand.Operation.Cancel;
            await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, () => ExecuteAttachmentRemovalVoiceAsync(
                new(operation, command.SessionId), AssistantName + ", attachment removal "
                    + (confirm ? "confirm " : "cancel ") + command.SessionId.ToString("D"), SecurityAuditInitiator.VoiceCommand));
        }
    }
}
