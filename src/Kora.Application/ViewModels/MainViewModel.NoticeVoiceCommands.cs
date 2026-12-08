using Kora.Application.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record NoticeVoiceCommandTarget(
        string Readback,
        Func<bool> IsCurrent,
        Func<RequestOrigin, Func<bool>, Task<string>> ApplyAsync);

    private Func<NoticeVoiceCommand.Operation, NoticeVoiceCommandTarget?>? noticeVoiceCommands;
    private long noticeVoiceBinding;
    private TimeProvider noticeVoiceClock = TimeProvider.System;
    private bool noticeVoicePending;
    private NoticeChoice? noticeChoice;
    private sealed record NoticeChoice(NoticeVoiceCommandTarget Target, RequestOrigin Origin,
        Func<bool> Admission, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

    public void BindNoticeVoiceCommands(Func<NoticeVoiceCommand.Operation, NoticeVoiceCommandTarget?>? capture,
        TimeProvider time)
    {
        noticeVoiceCommands = capture;
        noticeVoiceClock = time;
        noticeChoice = null;
        Interlocked.Increment(ref noticeVoiceBinding);
    }

    private async Task ExecuteNoticeVoiceCommandAsync(NoticeVoiceCommand command, string input,
        SecurityAuditInitiator initiator)
    {
        const string refused = "Notice command refused or unconfirmed. Select one exact current target in the already-open Sessions window; no other operation or replay was requested.";
        var origin = OriginalOrigin(initiator);
        var name = assistantNameConfiguration.Get().Revision;
        var call = CallPolicyRevision;
        var owner = auditImpactOwnerRevision();
        var binding = Interlocked.Read(ref noticeVoiceBinding);
        bool Admitted() => !disposed && CanRevealPrivatePresentation && IsHostInputEligible
            && !IsResponseInteractionPending && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && activeCustomizationVoice is null
            && !IsProtectedCall && call == CallPolicyRevision && owner == auditImpactOwnerRevision()
            && name == assistantNameConfiguration.Get().Revision && binding == Interlocked.Read(ref noticeVoiceBinding)
            && (origin != RequestOrigin.ActivatedVoice || HasVoiceConsent && IsVoiceEnabled && voiceOwnershipEligible());
        if (noticeVoicePending) { Transcript = refused; return; }
        if (command.Action is null || !isAssistantNameAvailable
            || initiator is not (SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || (origin == RequestOrigin.ActivatedVoice) != (initiator == SecurityAuditInitiator.VoiceCommand)
            || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(input) || !Admitted())
        { noticeChoice = null; Transcript = refused; return; }

        noticeVoicePending = true;
        try
        {
            if (command.Action == NoticeVoiceCommand.Operation.Cancel)
            { noticeChoice = null; Transcript = "Notice choice cancelled. No notice setting changed."; return; }
            if (command.Action == NoticeVoiceCommand.Operation.Confirm)
            {
                var choice = noticeChoice;
                noticeChoice = null;
                if (choice is null || choice.Origin != origin || noticeVoiceClock.GetUtcNow() < choice.CreatedAt
                    || noticeVoiceClock.GetUtcNow() >= choice.ExpiresAt
                    || !choice.Admission() || !choice.Target.IsCurrent())
                { Transcript = refused; return; }
                Transcript = await choice.Target.ApplyAsync(origin,
                    () => Admitted() && choice.Admission()
                        && noticeVoiceClock.GetUtcNow() >= choice.CreatedAt
                        && noticeVoiceClock.GetUtcNow() < choice.ExpiresAt);
                return;
            }
            noticeChoice = null;
            var target = noticeVoiceCommands?.Invoke(command.Action.Value);
            if (target is null || !Admitted() || !target.IsCurrent()) { Transcript = refused; return; }
            var readOnly = command.Action is NoticeVoiceCommand.Operation.ReadExactResult
                or NoticeVoiceCommand.Operation.ReviewSelectedEvent;
            var text = target.Readback + (readOnly
                ? string.Empty : " Say confirm notice choice to apply, or cancel notice choice.");
            Transcript = text;
            if (origin == RequestOrigin.ActivatedVoice)
            { await SpeakExactQuestionAsync(text, () => Admitted() && target.IsCurrent(), CancellationToken.None); }
            if (!Admitted() || !target.IsCurrent()) { Transcript = refused; return; }
            if (readOnly)
            { Transcript = await target.ApplyAsync(origin, Admitted); }
            else
            {
                var now = noticeVoiceClock.GetUtcNow();
                noticeChoice = new(target, origin, Admitted, now, now.AddSeconds(60));
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            noticeChoice = null;
            ApplicationLog.Error(logger, exception, "Controlling the exact selected notice");
            Transcript = refused;
        }
        finally { noticeVoicePending = false; }
    }
}
