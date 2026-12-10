using Kora.Application.Diagnostics;
using Kora.Application.Interaction;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record SpokenToolApprovalTarget(
        HostQuestionRecord Question,
        Func<bool> IsCurrent,
        Func<RequestOrigin, Func<bool>, Task<HostInteractionDecision>> ReviewAsync,
        Func<SpokenApprovalReply, RequestOrigin, Func<bool>, Task<HostInteractionDecision>> AnswerAsync,
        SpokenApprovalReadback? Readback = null,
        Func<RequestOrigin, Func<bool>, Task<HostInteractionDecision>>? ExplainAsync = null,
        Func<RequestOrigin, Func<bool>, Task<HostInteractionDecision>>? ReturnAsync = null,
        PendingOperationExplanation? PolicyExplanation = null);

    private Func<IReadOnlyList<SpokenToolApprovalTarget>>? spokenToolApprovals;
    private long spokenToolApprovalBinding;
    private bool spokenToolApprovalPending;

    public void BindSpokenToolApprovals(Func<IReadOnlyList<SpokenToolApprovalTarget>> capture)
    {
        spokenToolApprovals = capture;
        Interlocked.Increment(ref spokenToolApprovalBinding);
    }

    private async Task ExecuteSpokenToolApprovalAsync(SpokenApprovalReply reply, string input,
        SecurityAuditInitiator initiator)
    {
        const string unavailable = "Tool approval reply refused. Use one exact current eligible card; nothing was approved, denied or sent to a model.";
        var origin = OriginalOrigin(initiator);
        var nameRevision = assistantNameConfiguration.Get().Revision;
        var callRevision = CallPolicyRevision;
        var binding = Interlocked.Read(ref spokenToolApprovalBinding);
        var ownerRevision = auditImpactOwnerRevision();
        var capture = spokenToolApprovals;
        var explaining = reply.Decision is SpokenApprovalReply.Operation.Explain or SpokenApprovalReply.Operation.Return;
        bool Admitted() => !disposed && CanRevealPrivatePresentation && IsHostInputEligible
            && !IsResponseInteractionPending && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && activeCustomizationVoice is null
            && nameRevision == assistantNameConfiguration.Get().Revision && callRevision == CallPolicyRevision
            && ownerRevision == auditImpactOwnerRevision()
            && binding == Interlocked.Read(ref spokenToolApprovalBinding) && ReferenceEquals(capture, spokenToolApprovals)
            && (origin != RequestOrigin.ActivatedVoice || IsVoiceEnabled && voiceOwnershipEligible()
                && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls
                    && (reply.Decision != SpokenApprovalReply.Operation.Always
                        || CallObservation.Settings.AllowSpokenAlwaysApprovalsDuringCalls)));
        if (reply.Decision is null || spokenToolApprovalPending || !isAssistantNameAvailable
            || initiator is not (SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(input)
            || explaining && !HasCurrentNameActivation(input)
            || !Admitted())
        { Transcript = unavailable; return; }

        spokenToolApprovalPending = true;
        try
        {
            var targets = capture?.Invoke()
                .Where(target => target.IsCurrent() && HostAuthorizationService.SupportsSpokenReply(target.Question))
                .ToArray() ?? [];
            if (targets.Length == 0 && !explaining && backgroundDecisions is not null)
            { await ExecuteBackgroundDecisionAsync(reply, null, null, input, initiator); return; }
            if (targets.Length != 1) { Transcript = unavailable; return; }
            var target = targets[0];
            if (explaining)
            {
                var observe = reply.Decision == SpokenApprovalReply.Operation.Return ? target.ReturnAsync : target.ExplainAsync;
                if (observe is null) { Transcript = unavailable; return; }
                var observation = await observe(origin, Admitted);
                var current = capture!.Invoke().Where(candidate => candidate.IsCurrent()).ToArray();
                if (!Admitted() || observation.Outcome != HostInteractionOutcome.Presented
                    || observation.Explanation is not { } explanation || current.Length != 1
                    || !ReferenceEquals(current[0].Question, target.Question)
                    || (reply.Decision == SpokenApprovalReply.Operation.Explain
                        ? current[0].PolicyExplanation != explanation : current[0].PolicyExplanation is not null))
                { Transcript = unavailable; return; }
                target = current[0];
                var text = reply.Decision == SpokenApprovalReply.Operation.Explain
                    ? SpokenApprovalReadback.ForPolicyExplanation(target.Question, explanation).Text
                    : "Returned to the same approval. Ask for the approval readback again before approving.";
                Transcript = text;
                if (origin == RequestOrigin.ActivatedVoice)
                { await SpeakExactQuestionAsync(text, () => Admitted() && target.IsCurrent(), CancellationToken.None); }
                if (!Admitted() || !target.IsCurrent()) { Transcript = unavailable; }
                return;
            }
            if (target.PolicyExplanation is not null) { Transcript = unavailable; return; }
            var choice = reply.Decision switch
            {
                SpokenApprovalReply.Operation.Once => "once",
                SpokenApprovalReply.Operation.Session => "session",
                SpokenApprovalReply.Operation.Always => "perpetual",
                _ => null,
            };
            if (choice is not null && !target.Question.Spec.Options.Any(option => string.Equals(option.Id, choice, StringComparison.Ordinal)))
            { Transcript = unavailable; return; }
            if (target.Readback is { } exactReadback ? !exactReadback.Matches(target.Question)
                : SpokenApprovalReadback.IsRequired(target.Question))
            { Transcript = unavailable; return; }
            var review = await target.ReviewAsync(origin, Admitted);
            if (!Admitted() || !target.IsCurrent()
                || review.Outcome != HostInteractionOutcome.Presented
                || !HostAuthorizationService.MatchesReplyTarget(target.Question, review.Question))
            { Transcript = unavailable; return; }
            var decisionText = reply.Decision switch
            {
                SpokenApprovalReply.Operation.Once => "Approve this operation once.",
                SpokenApprovalReply.Operation.Session => "Approve this exact operation for this session.",
                SpokenApprovalReply.Operation.Always => "Always approve this exact operation.",
                _ => "Deny this operation.",
            };
            var readback = (target.Readback?.Text ?? target.Question.Spec.Text + " Operation: "
                + target.Question.Proposal!.Binding.ActionId + ".") + " " + decisionText;
            Transcript = readback;
            if (origin == RequestOrigin.ActivatedVoice)
            {
                await SpeakExactQuestionAsync(readback, () => Admitted() && target.IsCurrent(), CancellationToken.None);
            }
            if (!Admitted() || !target.IsCurrent()) { Transcript = unavailable; return; }
            var result = await target.AnswerAsync(reply, origin, Admitted);
            Transcript = result.Outcome switch
            {
                HostInteractionOutcome.Approved => "Exact tool approval committed. No other card was answered.",
                HostInteractionOutcome.Cancelled => "Exact tool approval denied. No grant was created.",
                _ => unavailable,
            };
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Answering the exact tool approval");
            Transcript = unavailable;
        }
        finally { spokenToolApprovalPending = false; }
    }
}
