using Kora.Application.Interaction;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora;

internal sealed partial class NativeQuestionViewModel
{
    internal sealed record BackgroundQuestionContext(string Name, bool Foreground, int Order,
        Func<bool> IsCurrent, Func<DecisionAnswer, Func<bool>, IDisposable> Register);

    private Func<BackgroundQuestionContext?>? backgroundContext;
    private Func<HostQuestionRecord, Func<bool>, Task<HostInteractionDecision>>? reviewBackground;

    internal void BindBackgroundAnswers(Func<BackgroundQuestionContext?> capture,
        Func<HostQuestionRecord, Func<bool>, Task<HostInteractionDecision>> review)
    {
        backgroundContext = capture;
        reviewBackground = review;
    }

    internal MainViewModel.BackgroundDecisionTarget? CaptureBackgroundDecision(Func<bool> ownsTarget)
    {
        var context = backgroundContext?.Invoke();
        var expected = Question;
        var presentation = presentationRevision;
        var draft = draftRevision;
        bool Current() => context?.IsCurrent() == true && canInteract() && ownsTarget()
            && HasPresentation && !Completion.IsCompleted && !HasPendingOperation && !HasPolicyExplanation
            && ReferenceEquals(Question, expected) && presentation == presentationRevision && draft == draftRevision
            && expected.Status == QuestionStatus.Pending && expected.Spec.Kind != QuestionKind.Form
            && !explainClipboardRead && expected.Spec.SourceId is not "clipboard-read"
            && ClipboardAnswer?.IsActive != true
            && HostInteractionLifetime.Remaining(expected.ExpiresAt, time.GetUtcNow()) != TimeSpan.Zero;
        if (context is null || reviewBackground is null || !Current()
            || expected.Proposal is not null && (!HostAuthorizationService.SupportsSpokenReply(expected)
                || (spokenApprovalReadback is { } readback ? !readback.Matches(expected) : SpokenApprovalReadback.IsRequired(expected))))
        { return null; }
        Task<HostInteractionDecision> Review(Func<bool> admitted) => reviewBackground(expected, () => Current() && admitted());
        async Task<HostInteractionDecision> Commit(DecisionAnswer decision, SpokenApprovalReply? approval,
            QuestionAnswer? value, Func<bool> admitted)
        {
            if (!Current() || !admitted() || decision.DecisionId != expected.Key.QuestionId.Value
                || decision.SessionId != expected.Key.Request.SessionId || decision.DecisionRevision != expected.Key.Revision.Value)
            { return new(HostInteractionOutcome.Denied, "background-question-unavailable"); }
            using var activity = HostActivity.BeginRoot(expected.Key.Request, HostActivityLayer.Desktop,
                HostOperation.Presentation, decision.Causes);
            using var registration = context.Register(decision, () => Current() && admitted());
            try
            {
                var result = expected.Proposal is null
                    ? value is null
                        ? await questions.CancelAsync(expected, decision.AnswerChannel, () => Current() && admitted(), CancellationToken.None)
                        : await questions.SubmitReplyAsync(expected.Key, expected.SessionGeneration, value,
                            () => Current() && admitted(), CancellationToken.None)
                    : approval?.Decision == SpokenApprovalReply.Operation.Deny
                        ? await authorization.CancelReplyAsync(expected, decision.AnswerChannel,
                            () => Current() && admitted(), CancellationToken.None, decision)
                        : await authorization.ApproveAsync(expected, new([approval?.Decision switch
                        {
                            SpokenApprovalReply.Operation.Once => "once",
                            SpokenApprovalReply.Operation.Session => "session",
                            SpokenApprovalReply.Operation.Always => "perpetual",
                            _ => throw new InvalidOperationException("The exact background approval choice is unavailable."),
                        }]), decision.AnswerChannel, () => Current() && admitted(), CancellationToken.None, decision);
                var accepted = result.Outcome is HostInteractionOutcome.Approved or HostInteractionOutcome.Answered or HostInteractionOutcome.Cancelled;
                if (accepted)
                {
                    if (result.Question is not { } terminal || terminal.Key != expected.Key.Next()
                        || terminal.SessionGeneration != expected.SessionGeneration)
                    { throw new InvalidDataException("The background decision receipt changed the target."); }
                    lock (stateGate)
                    {
                        question = terminal;
                        closed = true;
                        ClearAnswer();
                        status = "Exact background decision committed.";
                        completion.TrySetResult(result);
                    }
                    Notify();
                }
                activity.Complete(accepted ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                return result;
            }
            catch
            {
                activity.Complete(HostOperationOutcome.Failed);
                throw;
            }
        }
        return new(context.Name, context.Foreground, expected, Current, (_, admitted) => Review(admitted),
            (decision, approval, admitted) => Commit(decision, approval, null, admitted),
            async admitted =>
            {
                if (voiceReplies is null || !Current() || !admitted()) { return false; }
                voiceTarget = expected.Key;
                await voiceReplies.OpenBackgroundAsync(expected, () => Current() && admitted(),
                    Review, (decision, value, eligible) => Commit(decision, null, value, eligible),
                    AcceptVoiceDecision, CancellationToken.None);
                return voiceReplies.IsActive;
            }, spokenApprovalReadback, context.Order);
    }
}
