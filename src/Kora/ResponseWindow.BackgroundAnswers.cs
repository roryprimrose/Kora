using System.Diagnostics;

using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora;

public sealed partial class ResponseWindow
{
    private readonly AsyncLocal<BackgroundQuestionAdmission?> backgroundAnswer = new();

    internal NativeQuestionViewModel.BackgroundQuestionContext? CaptureBackgroundQuestion(HostQuestionRecord expected)
    {
        var session = questionSessions?.CaptureBackgroundQuestionSession(expected.Key.Request, expected.SessionGeneration);
        var presentation = CaptureSessionWorkspacePresentation();
        bool Current() => !sessionWindowClosed && session is { } exact && exact.Current()
            && presentation() && viewModel.CanRevealPrivatePresentation;
        if (session is not { } target || !Current()) { return null; }
        return new(target.Name, target.Foreground, questionSessions!.BackgroundQuestionOrder(expected.Key.Request.SessionId),
            Current, (answer, admitted) =>
            {
                if (!Current() || !admitted() || backgroundAnswer.Value is not null)
                { throw new InvalidOperationException("The exact background answer registration is unavailable."); }
                var registration = new BackgroundQuestionAdmission(expected, answer,
                    () => Current() && admitted(), () => backgroundAnswer.Value = null);
                backgroundAnswer.Value = registration;
                return registration;
            });
    }

    internal BackgroundQuestionAdmission? CaptureBackgroundAnswer(HostRequest request) =>
        backgroundAnswer.Value is { } admission && admission.Owns(request) ? admission : null;
    internal sealed class BackgroundQuestionAdmission : IDisposable
    {
    private readonly HostQuestionRecord expected;
    private readonly DecisionAnswer answer;
    private readonly Func<bool> admitted;
    private readonly Action release;
    private readonly ActivityTraceId trace;
    private int claimed;
    private bool disposed;

    internal BackgroundQuestionAdmission(HostQuestionRecord expected, DecisionAnswer answer, Func<bool> admitted, Action release)
    {
        this.expected = expected;
        this.answer = answer;
        this.admitted = admitted;
        this.release = release;
        trace = HostActivityTrace();
        if (answer.DecisionId != expected.Key.QuestionId.Value || answer.SessionId != expected.Key.Request.SessionId
            || answer.DecisionRevision != expected.Key.Revision.Value)
        { throw new InvalidOperationException("The background answer does not match the exact decision."); }
    }

    private static ActivityTraceId HostActivityTrace() => Kora.Core.Diagnostics.HostActivity.RequireCurrent().Activity!.TraceId;
    internal bool Owns(HostRequest request) => request == expected.Key.Request && !disposed
        && Activity.Current?.TraceId == trace;
    internal bool Current() => !disposed && admitted();

    internal bool Claim(HostRequest request, HostInteractionSnapshot snapshot) =>
        Owns(request) && Current() && Interlocked.CompareExchange(ref claimed, 1, 0) == 0
        && snapshot.Session.IsActive && snapshot.Session.Generation == expected.SessionGeneration
        && snapshot.Questions.Any(question => Kora.Application.Interaction.HostAuthorizationService.MatchesReplyTarget(expected, question));

    internal bool Matches(HostInteractionCommit commit) => Current()
        && commit.Decision.Question is { } result && result.Key == expected.Key.Next()
        && result.SessionGeneration == expected.SessionGeneration && result.AnswerChannel == answer.AnswerChannel
        && result.Status is QuestionStatus.Answered or QuestionStatus.Cancelled
        && commit.Decision.Outcome is HostInteractionOutcome.Approved or HostInteractionOutcome.Answered or HostInteractionOutcome.Cancelled;

    public void Dispose()
    {
        disposed = true;
        release();
    }
    }
}
