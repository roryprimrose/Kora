using System.Globalization;

using Kora.Application.Diagnostics;
using Kora.Application.Interaction;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record BackgroundDecisionTarget(
        string SessionName,
        bool IsForeground,
        HostQuestionRecord Question,
        Func<bool> IsCurrent,
        Func<RequestOrigin, Func<bool>, Task<HostInteractionDecision>> ReviewAsync,
        Func<DecisionAnswer, SpokenApprovalReply?, Func<bool>, Task<HostInteractionDecision>> CommitAsync,
        Func<Func<bool>, Task<bool>> OpenReplyAsync,
        SpokenApprovalReadback? Readback = null,
        int AttentionOrder = 0);

    private Func<IReadOnlyList<BackgroundDecisionTarget>>? backgroundDecisions;
    private TimeProvider backgroundDecisionTime = TimeProvider.System;
    private long backgroundDecisionBinding;
    private BackgroundDecisionTarget[]? waitingDecisionSnapshot;
    private DateTimeOffset waitingDecisionExpiry;
    private BackgroundDecisionTarget? chosenWaitingDecision;
    private bool backgroundDecisionPending;
    private const string BackgroundDecisionRefusal =
        "Background decision refused; nothing was answered. Say 'waiting decisions' to hear the current list.";

    public void BindBackgroundDecisions(Func<IReadOnlyList<BackgroundDecisionTarget>> capture, TimeProvider time)
    {
        backgroundDecisions = capture;
        backgroundDecisionTime = time;
        waitingDecisionSnapshot = null;
        chosenWaitingDecision = null;
        Interlocked.Increment(ref backgroundDecisionBinding);
    }

    private async Task ExecuteWaitingDecisionAsync(WaitingDecisionVoiceCommand command, string input,
        SecurityAuditInitiator initiator) =>
        await ExecuteBackgroundDecisionAsync(null, null, command, input, initiator);

    private async Task ExecuteBackgroundDecisionAsync(SpokenApprovalReply? approval, QuestionVoiceCommand? question,
        WaitingDecisionVoiceCommand? selection, string input, SecurityAuditInitiator initiator)
    {
        var origin = OriginalOrigin(initiator);
        var name = assistantNameConfiguration.Get().Revision;
        var call = CallPolicyRevision;
        var owner = auditImpactOwnerRevision();
        var binding = Interlocked.Read(ref backgroundDecisionBinding);
        var capture = backgroundDecisions;
        bool Admitted() => !disposed && CanRevealPrivatePresentation && IsHostInputEligible
            && !IsResponseInteractionPending && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && activeCustomizationVoice is null
            && name == assistantNameConfiguration.Get().Revision && call == CallPolicyRevision
            && owner == auditImpactOwnerRevision() && binding == Interlocked.Read(ref backgroundDecisionBinding)
            && ReferenceEquals(capture, backgroundDecisions)
            && (origin != RequestOrigin.ActivatedVoice || IsVoiceEnabled && voiceOwnershipEligible()
                && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls
                    && (approval?.Decision != SpokenApprovalReply.Operation.Always
                        || CallObservation.Settings.AllowSpokenAlwaysApprovalsDuringCalls)));
        var host = HostActivity.Current;
        if (backgroundDecisionPending || !isAssistantNameAvailable || !HasCurrentNameActivation(input)
            || initiator is not (SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || host is null || host.Request.InvocationId is not null
            || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || !Admitted() || selection is { IsValid: false })
        { Transcript = BackgroundDecisionRefusal; return; }
        backgroundDecisionPending = true;
        try
        {
            var targets = capture?.Invoke().Where(IsEligibleBackgroundDecision).ToArray() ?? [];
            BackgroundDecisionTarget? target;
            if (selection is { Number: null })
            {
                await ListWaitingDecisionsAsync(targets, Admitted);
                return;
            }
            if (selection?.Number is { } number)
            {
                if (waitingDecisionSnapshot is not { } snapshot || backgroundDecisionTime.GetUtcNow() >= waitingDecisionExpiry
                    || number > snapshot.Length || !snapshot[number - 1].IsCurrent())
                { chosenWaitingDecision = null; Transcript = BackgroundDecisionRefusal; return; }
                target = snapshot[number - 1];
                var exact = target;
                chosenWaitingDecision = target with { IsCurrent = () => exact.IsCurrent() && Admitted() };
            }
            else if (chosenWaitingDecision is { } chosen)
            {
                if (backgroundDecisionTime.GetUtcNow() >= waitingDecisionExpiry || !chosen.IsCurrent())
                { chosenWaitingDecision = null; Transcript = BackgroundDecisionRefusal; return; }
                target = chosen;
            }
            else
            {
                var matching = targets.Where(candidate => !candidate.IsForeground
                    && (candidate.Question.Proposal is not null) == (approval is not null)).ToArray();
                if (matching.Length != 1)
                {
                    if (matching.Length > 1) { await ListWaitingDecisionsAsync(targets, Admitted); }
                    else { Transcript = BackgroundDecisionRefusal; }
                    return;
                }
                target = matching[0];
            }
            if (selection is null && (target.Question.Proposal is not null) != (approval is not null))
            { Transcript = BackgroundDecisionRefusal; return; }
            var option = approval?.Decision switch
            {
                SpokenApprovalReply.Operation.Once => "once",
                SpokenApprovalReply.Operation.Session => "session",
                SpokenApprovalReply.Operation.Always => "perpetual",
                _ => null,
            };
            if (option is not null && !target.Question.Spec.Options.Any(item => string.Equals(item.Id, option, StringComparison.Ordinal)))
            { Transcript = BackgroundDecisionRefusal; return; }
            bool Current() => Admitted() && target.IsCurrent();
            var review = await target.ReviewAsync(origin, Current);
            if (!Current() || review.Outcome != HostInteractionOutcome.Presented
                || !HostAuthorizationService.MatchesReplyTarget(target.Question, review.Question))
            { Transcript = BackgroundDecisionRefusal; return; }
            var kind = target.Question.Proposal is null ? "question" : "tool approval";
            var prefix = "In " + target.SessionName + ", a " + kind + " is waiting. ";
            var readback = target.Question.Proposal is not null
                ? target.Readback?.Text ?? target.Question.Spec.Text + " Operation: " + target.Question.Proposal.Binding.ActionId + "."
                : target.Question.Spec.Text + " " + string.Join(" ", target.Question.Spec.Options.Select((item, index) =>
                    $"Option {index + 1}: {item.Label}."));
            var decisionText = selection is not null
                ? target.Question.Proposal is not null
                    ? " Say " + string.Join(", ", target.Question.Spec.Options.Select(item => item.Id switch
                    { "once" => "approve once", "session" => "approve for session", "perpetual" => "approve always", _ => "deny" }).Append("deny"))
                        + " for " + target.SessionName + "."
                    : " Say 'answer question' or 'cancel question' for " + target.SessionName + "."
                : approval?.Decision switch
                {
                    SpokenApprovalReply.Operation.Once => " Approve this operation once.",
                    SpokenApprovalReply.Operation.Session => " Approve this exact operation for this session.",
                    SpokenApprovalReply.Operation.Always => " Always approve this exact operation.",
                    SpokenApprovalReply.Operation.Deny => " Deny this operation.",
                    _ => question!.Action == QuestionVoiceCommand.Operation.Cancel
                        ? " Cancel this question." : " Answer this question by voice.",
                };
            await SpeakExactQuestionAsync(prefix + readback + decisionText, Current, CancellationToken.None);
            if (!Current()) { Transcript = BackgroundDecisionRefusal; return; }
            if (selection is not null)
            { Transcript = "Waiting decision chosen in " + target.SessionName + ". Nothing was answered."; return; }
            chosenWaitingDecision = null;
            if (question?.Action is QuestionVoiceCommand.Operation.Answer or QuestionVoiceCommand.Operation.HearThenAnswer)
            {
                var opened = await target.OpenReplyAsync(() => !disposed && name == assistantNameConfiguration.Get().Revision
                    && call == CallPolicyRevision && owner == auditImpactOwnerRevision()
                    && binding == Interlocked.Read(ref backgroundDecisionBinding));
                Transcript = opened ? "Exact question voice reply opened in " + target.SessionName + ". No answer has been submitted."
                    : BackgroundDecisionRefusal;
                return;
            }
            var answer = DecisionAnswer.Capture(target.Question.Key.QuestionId.Value, target.Question.Key.Request.SessionId,
                target.Question.Key.Revision.Value, origin, approval?.Decision != SpokenApprovalReply.Operation.Deny);
            using var commit = HostActivity.BeginRoot(
                new(new(Guid.NewGuid()), answer.SessionId, new(Guid.NewGuid()), answer.AnswerChannel),
                HostActivityLayer.Application, HostOperation.Request, answer.Causes);
            var result = await target.CommitAsync(answer, approval, Current);
            var accepted = result.Outcome is HostInteractionOutcome.Approved or HostInteractionOutcome.Cancelled;
            commit.Complete(accepted ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            Transcript = accepted ? "Exact decision committed in " + target.SessionName + ". No other card was answered."
                : BackgroundDecisionRefusal;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Answering an exact background decision");
            Transcript = BackgroundDecisionRefusal;
        }
        finally { backgroundDecisionPending = false; }
    }

    private static bool IsEligibleBackgroundDecision(BackgroundDecisionTarget target) =>
        target.IsCurrent() && target.Question.Spec.Kind != QuestionKind.Form
        && target.Question.Spec.SourceId is not "clipboard-read"
        && (target.Question.Proposal is null || HostAuthorizationService.SupportsSpokenReply(target.Question)
            && (target.Readback is { } readback ? readback.Matches(target.Question) : !SpokenApprovalReadback.IsRequired(target.Question)));

    private async Task ListWaitingDecisionsAsync(BackgroundDecisionTarget[] targets, Func<bool> admitted)
    {
        chosenWaitingDecision = null;
        waitingDecisionSnapshot = targets;
        waitingDecisionExpiry = backgroundDecisionTime.GetUtcNow().AddMinutes(2);
        var text = targets.Length.ToString(CultureInfo.InvariantCulture) + " decisions are waiting. "
            + string.Join(" ", targets.Select((target, index) => (index + 1).ToString(CultureInfo.InvariantCulture)
                + ": " + (target.IsForeground ? "this conversation" : target.SessionName) + ", "
                + (target.Question.Proposal is null ? "question." : "tool approval.")))
            + " Say 'choose waiting decision' and a number.";
        Transcript = text;
        await SpeakExactQuestionAsync(text, admitted, CancellationToken.None);
        if (!admitted()) { waitingDecisionSnapshot = null; Transcript = BackgroundDecisionRefusal; }
    }
}
