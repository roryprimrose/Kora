using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly Dictionary<object, ILiteralFindVoiceTarget> literalFindVoiceTargets = [];
    private long literalFindVoiceBinding;
    private bool literalFindVoicePending;

    public void BindLiteralFindVoice(object owner, ILiteralFindVoiceTarget target)
    {
        literalFindVoiceTargets[owner] = target;
        Interlocked.Increment(ref literalFindVoiceBinding);
    }

    public void UnbindLiteralFindVoice(object owner)
    {
        literalFindVoiceTargets.Remove(owner);
        Interlocked.Increment(ref literalFindVoiceBinding);
    }

    private async Task ExecuteLiteralFindVoiceAsync(
        LiteralFindVoiceCommand command, SecurityAuditInitiator initiator, bool activationPrefixed)
    {
        const string refused = "Literal Find refused or unavailable. Focus one visible current Find surface. No other request was dispatched.";
        Transcript = refused;
        var name = assistantNameConfiguration.Get().Revision;
        var call = CallPolicyRevision;
        var owner = auditImpactOwnerRevision();
        var binding = Interlocked.Read(ref literalFindVoiceBinding);
        bool Admitted() => !disposed && CanRevealPrivatePresentation && IsHostInputEligible
            && !IsResponseInteractionPending && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && !IsProtectedCall
            && call == CallPolicyRevision && owner == auditImpactOwnerRevision()
            && name == assistantNameConfiguration.Get().Revision && binding == Interlocked.Read(ref literalFindVoiceBinding)
            && HasVoiceConsent && IsVoiceEnabled && voiceOwnershipEligible();
        if (literalFindVoicePending || command.Action is null || !isAssistantNameAvailable
            || initiator != SecurityAuditInitiator.VoiceCommand || OriginalOrigin(initiator) != RequestOrigin.ActivatedVoice
            || !activationPrefixed || !Admitted()) { return; }

        literalFindVoicePending = true;
        try
        {
            var targets = literalFindVoiceTargets.Values.Where(target => target.IsCurrent).ToArray();
            if (targets.Length != 1) { return; }
            var target = targets[0];
            bool Current() => Admitted() && target.IsCurrent
                && literalFindVoiceTargets.Values.Count(candidate => candidate.IsCurrent) == 1;
            var readback = command.Action switch
            {
                LiteralFindVoiceCommand.Operation.First => "Find the spoken literal in the single focused surface only. Search text and matches will not be spoken.",
                LiteralFindVoiceCommand.Operation.Next => "Find the next match in the single focused surface only, without wrapping. Search text and matches will not be spoken.",
                LiteralFindVoiceCommand.Operation.Previous => "Find the previous match in the single focused surface only, without wrapping. Search text and matches will not be spoken.",
                _ => "Clear Find in the single focused surface only. Its source will not be edited.",
            };
            await SpeakExactQuestionAsync(readback, Current, CancellationToken.None);
            var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ApplicationExecution,
                "literal-find", SecurityAuditOutcome.Requested, SecurityAuditInitiator.VoiceCommand, "focused-surface");
            await WriteAuditAsync(audit);
            if (!Current())
            {
                await CompleteAuditAsync(audit, SecurityAuditOutcome.Denied, "source-retired");
                return;
            }
            bool applied;
            try { applied = await target.ApplyAsync(command, Current); }
            catch (Exception exception) when (exception is InvalidOperationException or IOException
                or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
            {
                // Native exceptions may contain the literal or source; only a fixed reason enters audit.
                await CompleteAuditAsync(audit, SecurityAuditOutcome.Failed, "native-find-failed");
                return;
            }
            await CompleteAuditAsync(audit,
                applied && Admitted() ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied);
            if (applied && Admitted()) { Transcript = "Literal Find completed on the focused surface only. Search text and matches remain local."; }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            // A native failure may contain source text; never forward its message or exception to a sink.
            Transcript = refused;
        }
        finally { literalFindVoicePending = false; }
    }
}
