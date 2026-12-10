using System.Diagnostics;

using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Application.UnitTests.Interaction;

public sealed partial class HostQuestionVoiceReplyServiceTests
{
    [Theory]
    [InlineData("accepted")]
    [InlineData("voice-open")]
    [InlineData("retired")]
    [InlineData("commit-refused")]
    public async Task BackgroundReplyDelegatesOnlyTheExactDeferredUserAnswerAtCommitTime(string boundary)
    {
        await using var f = new QuestionReplyFixture();
        var question = await f.Host.QuestionAsync();
        var commits = f.Host.Store.Commits.Count;
        var registered = false;
        var submitted = false;
        var reviewOrigin = boundary is "voice-open" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
        using var command = HostActivity.BeginRoot(HostRequest.Create(reviewOrigin),
            HostActivityLayer.Application, HostOperation.Request);
        await f.Replies.OpenBackgroundAsync(question, () => f.Visible,
            admitted =>
            {
                registered.Should().BeFalse();
                return Task.FromResult(new HostInteractionDecision(admitted() ? HostInteractionOutcome.Presented
                    : HostInteractionOutcome.Denied, "exact-passive-review", question));
            }, async (decision, answer, admitted) =>
            {
                decision.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
                decision.ReviewOrigin.Should().Be(reviewOrigin);
                decision.DecisionId.Should().Be(question.Key.QuestionId.Value);
                HostActivity.RequireCurrent().Request.InvocationId.Should().BeNull();
                HostActivity.RequireCurrent().Activity!.ParentId.Should().BeNull();
                HostActivity.RequireCurrent().Activity!.Links.Should().NotBeEmpty();
                submitted = true;
                registered = true;
                try
                {
                    if (boundary is "commit-refused") { f.Visible = false; }
                    return await f.Host.RunAsync(() => f.Host.Questions.SubmitReplyAsync(question.Key,
                        question.SessionGeneration, answer, admitted, CancellationToken.None));
                }
                finally { registered = false; }
            }, _ => { }, TestContext.Current.CancellationToken);
        f.Host.Store.Commits.Count.Should().Be(commits, "opening is passive and cannot answer");
        registered.Should().BeFalse();
        if (boundary is "retired") { f.Visible = false; f.Replies.Revalidate(); }
        f.Capture.Transcript("First");
        await f.Replies.Quiescence;
        submitted.Should().Be(boundary is not "retired");
        registered.Should().BeFalse();
        f.Host.Store.Snapshot.Questions.Single().Status.Should().Be(boundary is "accepted" or "voice-open"
            ? QuestionStatus.Answered : QuestionStatus.Pending);
        if (boundary is "accepted" or "voice-open")
        { f.Host.Store.Commits[^1].Audit.Initiator.Should().Be(SecurityAuditInitiator.VoiceCommand); }
    }

    [Theory]
    [InlineData("system")]
    [InlineData("invocation")]
    [InlineData("approval")]
    [InlineData("form")]
    public async Task BackgroundOpeningNeverManufacturesUserAuthorityOrAcceptsOtherDecisionKinds(string boundary)
    {
        await using var f = new QuestionReplyFixture();
        var question = boundary is "approval"
            ? (await f.Host.RunAsync(() => f.Host.Authorization.PresentAsync(f.Host.Request, CancellationToken.None))).Question!
            : await f.Host.QuestionAsync(boundary is "form"
                ? new("Form", QuestionKind.Form, [], fields: [new("f", "F", QuestionKind.Text, [], 10, 20)]) : null);
        var request = HostRequest.Create(boundary is "system" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi);
        if (boundary is "invocation")
        { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
        using var command = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var open = () => f.Replies.OpenBackgroundAsync(question, static () => true,
            _ => throw new InvalidOperationException("No review allowed."),
            (_, _, _) => throw new InvalidOperationException("No commit allowed."), _ => { }, CancellationToken.None);
        await open.Should().ThrowAsync<InvalidOperationException>();
        f.Capture.Opens.Should().Be(0);
    }
}
