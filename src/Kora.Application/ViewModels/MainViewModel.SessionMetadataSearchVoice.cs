using System.Globalization;

using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly Dictionary<object, ISessionMetadataSearchVoiceTarget> sessionMetadataSearchVoiceTargets = [];
    private long sessionMetadataSearchVoiceBinding;
    private object? sessionMetadataSearchReadback;

    public void BindSessionMetadataSearchVoice(object owner, ISessionMetadataSearchVoiceTarget target)
    {
        sessionMetadataSearchVoiceTargets[owner] = target;
        Interlocked.Increment(ref sessionMetadataSearchVoiceBinding);
    }

    public void UnbindSessionMetadataSearchVoice(object owner)
    {
        sessionMetadataSearchVoiceTargets.Remove(owner);
        Interlocked.Increment(ref sessionMetadataSearchVoiceBinding);
    }

    private async Task ExecuteSessionMetadataSearchVoiceAsync(
        SessionMetadataSearchVoiceCommand command, SecurityAuditInitiator initiator, bool activationPrefixed)
    {
        var allWork = command.Target == SessionMetadataSearchVoiceCommand.Surface.AllWork;
        var refused = allWork
            ? $"{AssistantName} couldn't run that All work metadata command. The separate work overview was removed. Search retained conversation content in expanded Sessions instead. No other request was dispatched."
            : $"{AssistantName} couldn't run that session list command. In Sessions, choose Search sessions and type words from the title or conversation. No other request was dispatched.";
        var displayName = allWork ? "All work" : "session list";
        Transcript = refused;
        var name = assistantNameConfiguration.Get().Revision;
        var call = CallPolicyRevision;
        var owner = auditImpactOwnerRevision();
        var generation = voiceRecognition.Generation;
        var privacy = privacyObservation.Current.TopologyRevision;
        var binding = Interlocked.Read(ref sessionMetadataSearchVoiceBinding);
        bool Admitted() => !disposed && CanRevealPrivatePresentation && IsHostInputEligible
            && !IsResponseInteractionPending && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && !IsProtectedCall
            && call == CallPolicyRevision && owner == auditImpactOwnerRevision()
            && name == assistantNameConfiguration.Get().Revision && binding == Interlocked.Read(ref sessionMetadataSearchVoiceBinding)
            && generation == voiceRecognition.Generation && privacy == privacyObservation.Current.TopologyRevision
            && HasVoiceConsent && IsVoiceEnabled && voiceOwnershipEligible();
        if (sessionMetadataSearchReadback is not null || command.Action is not { } action || !isAssistantNameAvailable
            || initiator != SecurityAuditInitiator.VoiceCommand || OriginalOrigin(initiator) != RequestOrigin.ActivatedVoice
            || !activationPrefixed || !Admitted()) { return; }

        var pending = new object();
        sessionMetadataSearchReadback = pending;
        var completed = false;
        var auditConfirmed = false;
        try
        {
            var targets = sessionMetadataSearchVoiceTargets.Values.Where(target => target.IsCurrent).ToArray();
            if (targets.Length != 1) { return; }
            var target = targets[0];
            if (target.Surface != command.Target) { return; }
            displayName = target.DisplayName;
            if (target.UnavailableReason(action) is { } reason)
            { Transcript = $"{AssistantName} couldn't run that session list command. " + reason; return; }
            var source = target.CaptureAdmission();
            bool Focused() => Admitted() && target.IsCurrent
                && sessionMetadataSearchVoiceTargets.Values.Count(candidate => candidate.IsCurrent) == 1;
            bool Current() => Focused() && source();
            var readback = target.Readback(action);
            await SpeakExactQuestionAsync(readback + " Query text, names and result content will not be spoken.", Current, CancellationToken.None);
            var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ApplicationExecution,
                "session.metadata.search", SecurityAuditOutcome.Requested, SecurityAuditInitiator.VoiceCommand, target.TargetId);
            await WriteAuditAsync(audit);
            if (!Current())
            {
                await CompleteAuditAsync(audit, SecurityAuditOutcome.Denied, "source-retired");
                return;
            }
            sessionMetadataSearchReadback = null;
            SessionMetadataSearchVoiceTarget.Outcome? result;
            try { result = await target.ApplyAsync(action, RequestOrigin.ActivatedVoice, Focused); }
            catch (Exception exception) when (exception is InvalidOperationException or IOException
                or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
            {
                await CompleteAuditAsync(audit, SecurityAuditOutcome.Failed, "native-search-failed");
                return;
            }
            completed = result is not null;
            var resultSource = completed ? target.CaptureAdmission() : null;
            await CompleteAuditAsync(audit, completed ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied);
            auditConfirmed = true;
            if (result is null) { return; }
            Transcript = $"The {displayName} command ran, but its source changed. Check {displayName} for the current state.";
            // List Cancel/Clear can reload their own page; their count-free completion carries no page content.
            var listReset = !allWork && result.Count is null
                && action is SessionMetadataSearchVoiceCommand.Operation.Cancel or SessionMetadataSearchVoiceCommand.Operation.Clear;
            if (!Focused() || !listReset && !resultSource!()) { return; }
            var summary = (allWork ? "All work metadata command completed." : $"{displayName} command completed.")
                + (result.Count is { } count ? (allWork ? " This page: " : " Sessions on this page: ")
                    + count.ToString(CultureInfo.InvariantCulture) + (allWork ? " groups." : ".") : string.Empty)
                + " Query text, names and result content remain on screen.";
            if (result.Count is not null)
            { await SpeakExactQuestionAsync(summary, () => Focused() && resultSource!(), CancellationToken.None); }
            Transcript = summary;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            // Native failures may contain private query or result text.
            Transcript = completed
                ? auditConfirmed
                    ? $"{AssistantName} ran the {displayName} command, but couldn't finish its spoken readback. Check {displayName} before trying again."
                    : $"{AssistantName} ran the {displayName} command, but couldn't confirm its audit outcome. Check {displayName} before trying again."
                : refused;
        }
        finally
        {
            if (ReferenceEquals(sessionMetadataSearchReadback, pending)) { sessionMetadataSearchReadback = null; }
        }
    }
}
