using System.Diagnostics;

using Kora.Application.Catalogues;
using Kora.Application.Hosting;
using Kora.Core.Artifacts;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private static readonly string[] InterpretationReplies = ["confirm interpreted request", "cancel interpreted request"];
    private readonly NaturalLanguageActionMapper? naturalLanguageActions;
    private sealed record InterpretedRequest(NaturalLanguageActionMapper.Interpretation Interpretation,
        ForegroundConversationTarget Target, Func<bool> Current, long InputRevision);
    private InterpretedRequest? interpretedRequest;
    private long interpretationInputRevision;

    private async Task<bool> TryInterpretVoiceAsync(string text, SecurityAuditInitiator initiator,
        ManualCallInput? original, ForegroundConversationTarget? foreground)
    {
        if (naturalLanguageActions is not { } mapper || initiator != SecurityAuditInitiator.VoiceCommand
            || OriginalOrigin(initiator) != RequestOrigin.ActivatedVoice || foreground is not { IsCurrent: true }
            || original is null)
        { return false; }
        var host = CaptureConfigurationControlEligibility(RequestOrigin.ActivatedVoice);
        var owner = auditImpactOwnerRevision();
        var voiceOwner = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var name = assistantNameConfiguration.Get().Revision;
        var inputRevision = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var findRevision = Interlocked.Read(ref literalFindVoiceBinding);
        var findTargets = literalFindVoiceTargets.Values.Where(target => target.IsCurrent).ToArray();
        bool Current() => !disposed && host() && original.RoutingStableEligible() && !IsProtectedCall
            && CanRevealPrivatePresentation && IsHostInputEligible && voiceOwnershipEligible()
            && owner == auditImpactOwnerRevision() && voiceOwner == Interlocked.Read(ref voiceOwnershipBindingRevision)
            && name == assistantNameConfiguration.Get().Revision && foreground.IsCurrent
            && ReferenceEquals(foreground, Volatile.Read(ref foregroundConversationTarget));
        try
        {
            var interpretation = await mapper.MapAsync(text, foreground,
                () => Current() && original.Eligible()
                    && inputRevision == Interlocked.Read(ref workspaceSurfaceInputRevision), CancellationToken.None);
            if (!Current()) { throw new OperationCanceledException("Voice interpretation was retired."); }
            if (interpretation.Kind is NaturalLanguageActionMapper.Outcome.None or NaturalLanguageActionMapper.Outcome.Unavailable)
            { return false; }
            if (chatCommandCapture.Value is { } capture) { capture.Routed = true; }
            if (interpretation.Kind != NaturalLanguageActionMapper.Outcome.Clear
                || interpretation.Alias is not { } alias)
            {
                ShowInformation("Clarify the request.", "No action or chat message was sent. Use one exact command or restate the request.");
                return true;
            }
            bool TargetCurrent() => Current() && mapper.IsUnexpired(interpretation)
                && (!string.Equals(alias.ActionId, "presentation.find", StringComparison.Ordinal) || findTargets.Length == 1
                    && findTargets[0].IsCurrent && findRevision == Interlocked.Read(ref literalFindVoiceBinding));
            if (!TargetCurrent()) { throw new OperationCanceledException("The interpreted action target changed."); }
            var pending = new InterpretedRequest(interpretation, foreground, TargetCurrent, interpretationInputRevision);
            var readback = "Interpreted action: " + alias.Alias
                + ". Request text was not spoken. Say confirm interpreted request or cancel interpreted request. "
                + "The action's existing review and confirmation still apply.";
            var reply = await SpeakExactQuestionAsync(readback, TargetCurrent,
                new ConfirmationReplyWindow(InterpretationReplies[0], InterpretationReplies[1]), CancellationToken.None);
            if (!TargetCurrent()) { throw new OperationCanceledException("Interpretation readback was retired."); }
            if (reply is { } confirm)
            {
                if (confirm) { await ExecuteInterpretedRequestAsync(pending); }
                else { ShowInformation("Interpretation cancelled.", "No action or chat message was sent."); }
            }
            else
            {
                interpretedRequest = pending;
                ShowInformation("Confirm the interpreted request.", readback);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or TimeoutException or HttpRequestException)
        {
            interpretedRequest = null;
            if (chatCommandCapture.Value is { } capture) { capture.Routed = true; }
            // Provider and parser exceptions can contain the transcript or model output.
            ShowFailure("Interpretation stopped.", "The source, model or required readback is unavailable or changed. No interpreted action was run. Use an exact command or try again.");
        }
        return true;
    }

    private async Task<bool> TryHandleInterpretationReplyAsync(string text, SecurityAuditInitiator initiator)
    {
        Interlocked.Increment(ref interpretationInputRevision);
        var reply = ArtifactCommandRouter.RemoveActivationPrefix(text, AssistantName).Trim();
        var confirm = string.Equals(reply, InterpretationReplies[0], StringComparison.OrdinalIgnoreCase);
        var cancel = string.Equals(reply, InterpretationReplies[1], StringComparison.OrdinalIgnoreCase);
        var pending = interpretedRequest;
        interpretedRequest = null;
        if (!confirm && !cancel) { return false; }
        if (chatCommandCapture.Value is { } capture) { capture.Routed = true; }
        if (initiator != SecurityAuditInitiator.VoiceCommand || OriginalOrigin(initiator) != RequestOrigin.ActivatedVoice
            || !HasCurrentNameActivation(text) || pending is null
            || pending.InputRevision + 1 != Interlocked.Read(ref interpretationInputRevision))
        {
            ShowInformation("No current interpreted request.", "Nothing was confirmed. Make a fresh activated-voice request.");
            return true;
        }
        if (cancel)
        { ShowInformation("Interpretation cancelled.", "No action or chat message was sent."); return true; }
        try { await ExecuteInterpretedRequestAsync(pending); }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or TimeoutException or HttpRequestException)
        { ShowFailure("Interpretation stopped.", "The interpretation or its exact target is no longer current. Nothing was retried."); }
        return true;
    }

    private async Task ExecuteInterpretedRequestAsync(InterpretedRequest pending)
    {
        var interpretation = pending.Interpretation;
        var alias = interpretation.Alias!;
        if (!pending.Current() || !await interpretation.ModelCurrent(pending.Current, CancellationToken.None) || !pending.Current()
            || !VoiceActionCatalogue.MappingAliases.Contains(alias)
            || !VoiceActionCatalogue.IsMappingAlias(alias.ActionId, alias.Alias))
        { throw new OperationCanceledException("The exact interpreted action is no longer current."); }
        var source = HostActivity.RequireCurrent().Request;
        var request = new HostRequest(source.RequestId, pending.Target.Entry.Authority.SessionId, source.TaskId, source.Origin);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request,
            [new(interpretation.Cause)]);
        var audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation, "voice.interpretation.confirm",
            SecurityAuditInitiator.VoiceCommand, pending.Target.Entry.Authority.SessionId.Value.ToString("D"));
        var outcome = SecurityAuditOutcome.Denied;
        try
        {
            if (!pending.Current()) { throw new OperationCanceledException("The interpreted action changed during confirmation audit."); }
            await HandleTranscriptAsync(AssistantName + ", " + alias.Alias, 1, SecurityAuditInitiator.VoiceCommand,
                foregroundTarget: pending.Target);
            outcome = SecurityAuditOutcome.Succeeded;
        }
        finally { await CompleteAuditAsync(audit, outcome); }
        activity.Complete(HostOperationOutcome.Completed);
    }
}
