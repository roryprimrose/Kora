using AwesomeAssertions;
using Kora.Application.Interaction;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Commands;
using Kora.Core.Interaction;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Interaction;

public sealed partial class HostQuestionVoiceReplyServiceTests
{
    private static Kora.Application.ViewModels.MainViewModel.SpokenToolApprovalTarget ApprovalWindowTarget(
        QuestionReplyFixture f, HostQuestionRecord question, Func<bool>? current = null) =>
        new(question, current ?? (static () => true),
            (channel, admitted) => f.Host.RunAsync(() =>
                f.Host.Authorization.ReviewReplyAsync(question, channel, admitted, CancellationToken.None)),
            (reply, channel, admitted) => f.Host.RunAsync(() => reply.Decision == SpokenApprovalReply.Operation.Deny
                ? f.Host.Authorization.CancelReplyAsync(question, channel, admitted, CancellationToken.None)
                : f.Host.Authorization.ApproveAsync(question, new([reply.Decision switch
                {
                    SpokenApprovalReply.Operation.Once => "once",
                    SpokenApprovalReply.Operation.Session => "session",
                    _ => "perpetual",
                }]), channel, admitted, CancellationToken.None)));

    [Theory]
    [InlineData("approve once", "once")]
    [InlineData("approve for session", "session")]
    [InlineData("Kora, approve always", "perpetual")]
    [InlineData("deny", null)]
    public async Task AutomaticApprovalReadsCompleteCardThenAnswersOnceThroughTheVoiceChannel(string transcript, string? choice)
    {
        await using var f = new QuestionReplyFixture { Preference = new(true, 1), Playback = new() };
        var question = (await f.Host.RunAsync(() => f.Host.Authorization.PresentAsync(f.Host.Request, CancellationToken.None))).Question!;
        var target = ApprovalWindowTarget(f, question);
        var opening = f.Replies.OpenApprovalAsync(target, () => f.Visible, TestContext.Current.CancellationToken);
        f.Capture.Opens.Should().Be(0);
        f.Spoken.Should().Contain(question.Spec.Text).And.Contain(question.Proposal!.Binding.ActionId)
            .And.Contain("approve once").And.Contain("approve for session").And.Contain("approve always").And.Contain("deny");
        f.Playback.SetResult();
        await opening;
        f.Capture.Opens.Should().Be(1);
        f.Capture.Speech();
        f.Capture.Transcript(transcript);
        f.Capture.Transcript("deny");
        await f.Replies.Quiescence;
        var answer = f.Host.Store.Snapshot.Questions.Single();
        answer.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
        answer.Status.Should().Be(choice is null ? QuestionStatus.Cancelled : QuestionStatus.Answered);
        f.Host.Store.Snapshot.Grants.Select(grant => grant.CreatorChannel).Should().OnlyContain(channel => channel == RequestOrigin.ActivatedVoice);
        f.Host.Store.Snapshot.Admissions.Should().BeEmpty();
        f.Capture.IsListening.Should().BeFalse();
        f.SpeechCalls.Should().Be(1);
    }

    [Theory]
    [InlineData("off")]
    [InlineData("unknown")]
    [InlineData("no-admission")]
    [InlineData("call")]
    [InlineData("playback")]
    [InlineData("preference")]
    [InlineData("target")]
    [InlineData("presenter")]
    [InlineData("forged")]
    [InlineData("required-readback")]
    public async Task AutomaticApprovalRefusesWithoutOpeningCaptureOrGrantingAuthority(string boundary)
    {
        await using var f = new QuestionReplyFixture { Preference = new(true, 1), Playback = new() };
        var question = boundary is "required-readback"
            ? await SpokenApprovalReadbackTests.PresentBundled(f.Host)
            : (await f.Host.RunAsync(() => f.Host.Authorization.PresentAsync(f.Host.Request, CancellationToken.None))).Question!;
        if (boundary is "off") { f.Preference = new(false, 1); }
        if (boundary is "unknown") { f.Preference = null; }
        if (boundary is "no-admission") { f.Admission = null; }
        if (boundary is "call") { f.Host.Store.Change(snapshot => snapshot with { Policy = new(true, true, true, true) }); }
        if (boundary is "playback") { f.ThrowPlayback = true; }
        var current = true;
        var target = ApprovalWindowTarget(f, question, () => current);
        if (boundary is "forged")
        { target = target with { Question = question with { ExpiresAt = question.ExpiresAt.AddSeconds(1) } }; }
        var opening = f.Replies.OpenApprovalAsync(target, () => f.Visible, TestContext.Current.CancellationToken);
        if (boundary is "preference") { f.Preference = new(false, 2); }
        if (boundary is "target") { current = false; }
        if (boundary is "presenter") { f.Visible = false; }
        f.Playback.TrySetResult();
        await opening;
        await f.Replies.Quiescence;
        f.Capture.Opens.Should().Be(0);
        f.Host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.Host.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("other")]
    [InlineData("invalid")]
    [InlineData("not-offered")]
    [InlineData("timeout")]
    [InlineData("silence")]
    [InlineData("target")]
    [InlineData("preference")]
    [InlineData("stale-before-commit")]
    [InlineData("denied")]
    public async Task AutomaticApprovalClosureNeverAnswersOrRoutesAnotherUtterance(string ending)
    {
        await using var f = new QuestionReplyFixture { Preference = new(true, 1) };
        var question = (await f.Host.RunAsync(() => f.Host.Authorization.RequestGrantAsync(f.Host.Request,
            new("Exact operation", QuestionKind.SingleChoice, [new("once", "Once")],
                purpose: "authorization", sourceId: "host-operation"), CancellationToken.None))).Question!;
        var current = true;
        var target = ApprovalWindowTarget(f, question, () => current);
        if (ending is "denied")
        { target = target with { AnswerAsync = (_, _, _) => Task.FromResult(new HostInteractionDecision(HostInteractionOutcome.Denied, "denied")) }; }
        await f.Replies.OpenApprovalAsync(target, () => f.Visible, TestContext.Current.CancellationToken);
        f.Capture.Opens.Should().Be(1);
        switch (ending)
        {
            case "timeout": f.Time.Advance(TimeSpan.FromSeconds(15)); break;
            case "silence": f.Capture.Complete(); break;
            case "target": current = false; f.Replies.Revalidate(); break;
            case "preference": f.Preference = new(false, 2); f.Replies.Revalidate(); break;
            case "stale-before-commit": f.Capture.BeforeStop = () => current = false; f.Capture.Transcript("approve once"); break;
            default: f.Capture.Transcript(ending is "other" ? "Kora, disable listening"
                : ending is "invalid" ? "approve everything" : ending is "not-offered" ? "approve always" : "approve once"); break;
        }
        await f.Replies.Quiescence;
        f.Capture.IsListening.Should().BeFalse();
        f.Host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.Host.Store.Snapshot.Grants.Should().BeEmpty();
        f.Host.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Default_off_or_unknown_preference_never_speaks_or_captures_and_manual_answer_is_unchanged(bool known)
    {
        await using var f = new QuestionReplyFixture { Preference = known ? new(false, 1) : null };
        var question = await f.Host.QuestionAsync();
        await f.OpenConversationalAsync(question);
        f.SpeechCalls.Should().Be(0);
        f.Capture.Opens.Should().Be(0);
        await f.OpenAsync(question);
        f.Capture.Transcript("First");
        await f.Replies.Quiescence;
        f.Accepted!.Outcome.Should().Be(HostInteractionOutcome.Answered);
    }

    [Fact]
    public async Task Missing_preference_binding_does_not_enable_automatic_replies()
    {
        await using var f = new QuestionReplyFixture();
        await using var replies = new HostQuestionVoiceReplyService(f.Host.Questions, f.Capture, f.Time, f.Dispatcher,
            () => f.Admission, (_, _, _) => throw new InvalidOperationException("No speech"),
            NullLogger<HostQuestionVoiceReplyService>.Instance);
        await replies.OpenConversationalAsync(await f.Host.QuestionAsync(), static () => true, _ => { },
            TestContext.Current.CancellationToken);
        var approval = (await f.Host.RunAsync(() => f.Host.Authorization.PresentAsync(f.Host.Request, CancellationToken.None))).Question!;
        await replies.OpenApprovalAsync(ApprovalWindowTarget(f, approval), static () => true,
            TestContext.Current.CancellationToken);
        replies.IsActive.Should().BeFalse();
        f.Capture.Opens.Should().Be(0);
        f.Host.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("host", "clarification")]
    [InlineData("host", "local-version")]
    [InlineData(LocalModelQuestionPolicy.SourceId, LocalModelQuestionPolicy.Purpose)]
    public async Task Exact_successful_playback_opens_one_prefix_free_schema_answer_only(string source, string purpose)
    {
        await using var f = new QuestionReplyFixture { Preference = new(true, 1), Playback = new() };
        var question = await f.Host.QuestionAsync(new("Exact question", QuestionKind.SingleChoice,
            [new("a", "First"), new("b", "Second")], purpose: purpose, sourceId: source));
        var opening = f.OpenConversationalAsync(question);
        f.Speaking.Should().BeTrue();
        f.Capture.Opens.Should().Be(0);
        f.Capture.Transcript("First");
        f.Playback.SetResult();
        await opening;
        f.Capture.Opens.Should().Be(1);
        var generation = f.Capture.Generation;
        f.Capture.Transcript("First", generation - 1);
        f.Accepted.Should().BeNull();
        f.Capture.Transcript("First");
        f.Capture.Transcript("Second");
        await f.Replies.Quiescence;
        f.Accepted!.Question!.Draft!.Choices.Should().Equal("a");
        f.Host.Store.Snapshot.Questions.Single().AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
        f.Time.Advance(TimeSpan.FromMinutes(2));
        f.Capture.Opens.Should().Be(1);
        f.SpeechCalls.Should().Be(1);
        f.Capture.IsListening.Should().BeFalse();
    }

    [Theory]
    [InlineData("approval")]
    [InlineData("egress")]
    [InlineData("foreign-source")]
    [InlineData("foreign-purpose")]
    [InlineData("model-egress")]
    public async Task Approval_consent_or_unadmitted_source_cannot_open_automatic_capture(string kind)
    {
        await using var f = new QuestionReplyFixture { Preference = new(true, 1) };
        var question = kind is "approval"
            ? (await f.Host.RunAsync(() => f.Host.Authorization.PresentAsync(f.Host.Request, CancellationToken.None))).Question!
            : await f.Host.QuestionAsync(new("Native only", QuestionKind.Text, [], maximumTextLength: 10,
                sourceId: kind is "foreign-source" ? "provider" : kind is "model-egress" ? LocalModelQuestionPolicy.SourceId : "host",
                purpose: kind is "foreign-source" ? "clarification" : "egress-consent"));
        await f.OpenConversationalAsync(question);
        f.SpeechCalls.Should().Be(0);
        f.Capture.Opens.Should().Be(0);
    }

    [Theory]
    [InlineData("preference")]
    [InlineData("disable")]
    [InlineData("unknown")]
    [InlineData("target")]
    [InlineData("call")]
    [InlineData("privacy")]
    [InlineData("ownership")]
    [InlineData("microphone")]
    [InlineData("device")]
    [InlineData("question")]
    [InlineData("source")]
    [InlineData("cancel")]
    [InlineData("expiry")]
    [InlineData("failure")]
    public async Task Automatic_playback_admission_replacement_never_opens_capture(string boundary)
    {
        await using var f = new QuestionReplyFixture { Preference = new(true, 1), Playback = new() };
        var question = await f.Host.QuestionAsync();
        if (boundary is "failure") { f.ThrowPlayback = true; }
        var opening = f.OpenConversationalAsync(question);
        switch (boundary)
        {
            case "preference": f.Preference = new(true, 2); break;
            case "disable": f.Preference = new(false, 2); break;
            case "unknown": f.Preference = null; break;
            case "target": f.Visible = false; break;
            case "call": f.Admission = f.Admission! with { CallRevision = 2 }; break;
            case "privacy": case "ownership": case "microphone": f.Admission = null; break;
            case "device": f.Admission = f.Admission! with { TopologyRevision = 2 }; break;
            case "question":
                await f.Host.RunAsync(() => f.Host.Questions.ReviseAsync(question.Key, question.Spec, question.ExpiresAt, CancellationToken.None)); break;
            case "source": await f.Host.QuestionAsync(); break;
            case "cancel": f.Replies.Retire("Cancel"); break;
            case "expiry": f.Time.Advance(question.ExpiresAt - f.Time.Now); break;
        }
        f.Replies.Revalidate();
        f.Playback.TrySetResult();
        await opening;
        await f.Replies.Quiescence;
        f.Capture.Opens.Should().Be(0);
        f.Accepted.Should().BeNull();
    }

    [Fact]
    public async Task Canonical_source_is_checked_again_after_host_review_not_trusted_from_the_caller()
    {
        await using var f = new QuestionReplyFixture { Preference = new(true, 1) };
        var canonical = await f.Host.QuestionAsync(new("Consent", QuestionKind.Text, [], maximumTextLength: 10, purpose: "egress-consent"));
        await f.OpenConversationalAsync(canonical with { Spec = new("Forged", QuestionKind.Text, [], maximumTextLength: 10) });
        await f.Replies.Quiescence;
        f.Capture.Opens.Should().Be(0);
        f.SpeechCalls.Should().Be(0);
    }

    [Fact]
    public async Task Preference_replacement_retires_capture_and_actual_shutdown_joins_the_native_release()
    {
        var f = new QuestionReplyFixture { Preference = new(true, 1) };
        var question = await f.Host.QuestionAsync();
        await f.OpenConversationalAsync(question);
        var generation = f.Capture.Generation;
        f.Capture.Closing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Preference = new(true, 2);
        f.Replies.Revalidate();
        f.Capture.IsListening.Should().BeFalse();
        var closing = f.DisposeAsync().AsTask();
        closing.IsCompleted.Should().BeFalse();
        f.Capture.Transcript("First", generation);
        f.Capture.Speech(generation);
        f.Accepted.Should().BeNull();
        f.Capture.Closing.SetResult();
        await closing;
        f.Capture.Opens.Should().Be(1);
    }
}
