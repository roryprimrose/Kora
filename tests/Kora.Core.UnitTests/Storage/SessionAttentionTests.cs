using AwesomeAssertions;

using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Core.UnitTests.Storage;

public sealed class SessionAttentionTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static SessionWorkspaceEntry Target() => new(new(new(Guid.NewGuid()), new(1), true), null);

    [Theory]
    [InlineData(ReplyDelivery.NotRequested, false)]
    [InlineData(ReplyDelivery.Played, false)]
    [InlineData(ReplyDelivery.Suppressed, true)]
    [InlineData(ReplyDelivery.Interrupted, true)]
    [InlineData(ReplyDelivery.Uncertain, true)]
    public void OnlyMissingPlaybackOrScheduledOutputNeedsExplicitAnswerReview(ReplyDelivery delivery, bool missed)
    {
        var target = Target();
        var state = new ConversationPresentation(new(Guid.NewGuid()), target.Authority.SessionId, 1, Delivery: delivery);
        state.Validate();
        var ordinary = state.Project(target, 3, false, true, true, false, 0, Now).ToArray();
        ordinary.Length.Should().Be(missed ? 1 : 0);
        if (missed)
        {
            ordinary.Single().Kind.Should().Be(SessionAttentionKind.MissedReply);
            ordinary.Single().Supports(SessionAttentionAction.Review).Should().BeTrue();
            ordinary.Single().Supports(SessionAttentionAction.Dismiss).Should().BeFalse();
        }
        state.Project(target, 3, false, true, true, true, 1, Now).Should().BeEmpty();
        state.Project(target, 3, true, true, true, false, 0, Now).Single().Kind.Should().Be(SessionAttentionKind.ScheduledResult);
        state.Project(target, 3, true, true, true, true, 1, Now).Should().BeEmpty();
        state.Project(target, 2, true, false, false, false, 0, Now).Should().BeEmpty();
        FluentActions.Invoking(() => state.Project(Target(), 3, true, true, true, false, 0, Now).ToArray())
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void NoticeAndBlockedRunCanBeHandledIndependentlyWithoutChangingTheTask()
    {
        var target = Target();
        var state = new ConversationPresentation(new(Guid.NewGuid()), target.Authority.SessionId, 1, "Check reports.");
        SessionAttentionItem[] At(DateTimeOffset now) => [.. state.Project(target, 2, true, true, false, false, 0, now)];
        var notice = At(Now).Single(item => item.Kind == SessionAttentionKind.Notice);
        notice.Supports(SessionAttentionAction.Listen).Should().BeTrue();
        notice.Supports(SessionAttentionAction.Review).Should().BeFalse();
        state = state.Change(notice, SessionAttentionAction.Snooze, Now);
        state.Validate();
        At(Now.AddMinutes(15).AddTicks(-1)).Single().Kind.Should().Be(SessionAttentionKind.BlockedRun);
        FluentActions.Invoking(() => state.Change(notice, SessionAttentionAction.Dismiss, Now))
            .Should().Throw<InvalidOperationException>();
        var due = Now.AddMinutes(15);
        At(due).Should().HaveCount(2);
        state = state.Change(At(due).Single(item => item.Kind == SessionAttentionKind.BlockedRun),
            SessionAttentionAction.Dismiss, due);
        At(due).Single().Kind.Should().Be(SessionAttentionKind.Notice);
        state = state.Change(At(due).Single(), SessionAttentionAction.Dismiss, due);
        state.Validate();
        At(due.AddDays(2)).Should().BeEmpty();
        state.Notice.Should().Be("Check reports.");
    }

    [Fact]
    public void DigestCountsDistinctConversationsAndNeverReadsATitleOrExceedsTheCap()
    {
        var items = Enumerable.Range(1, 12).Select(_ => new SessionAttentionItem(Target(), Guid.NewGuid(), 1,
            SessionAttentionKind.Notice)).ToArray();
        SessionAttentionDigest.Create([]).Should().BeNull();
        SessionAttentionDigest.Create([items[0]])!.Text.Should().Be("You have a reminder.");
        var questions = items.Take(2).Select(item => item with { Kind = SessionAttentionKind.Question }).ToArray();
        questions[0].Supports(SessionAttentionAction.Listen).Should().BeFalse();
        questions[0].Supports(SessionAttentionAction.Review).Should().BeFalse();
        SessionAttentionDigest.Create([items[0], questions[0]])!.Text.Should().Be("One conversation needs an answer.");
        var digest = SessionAttentionDigest.Create([.. items, .. questions, .. questions])!;
        digest.Speech(new(2, 12)).Should().Be("You have twelve notifications. Two need an answer.");
        digest.Speech(new(1, 2)).Should().Be("Twelve notifications.");
        digest.Speech(new(1, 1)).Should().BeNull();
    }

    [Theory]
    [InlineData(SessionAttentionKind.Notice, "You have a reminder.", "Notification")]
    [InlineData(SessionAttentionKind.BlockedRun, "One scheduled task didn't finish.", "Scheduled work didn't finish")]
    [InlineData(SessionAttentionKind.ScheduledResult, "You have a scheduled result.", "Scheduled result ready")]
    [InlineData(SessionAttentionKind.MissedReply, "You may have missed a reply.", "Reply may not have played")]
    public void SingleConversationDigestNamesItsReasonWithoutContent(SessionAttentionKind kind, string text, string summary)
    {
        var item = new SessionAttentionItem(Target(), Guid.NewGuid(), 1, kind);
        var digest = SessionAttentionDigest.Create([item])!;
        digest.Text.Should().Be(text);
        digest.Speech(new(1, 2)).Should().Be("One notification.");
        item.Summary.Should().Be(summary);
        item.Supports(SessionAttentionAction.Listen).Should().BeTrue();
        item.Supports(SessionAttentionAction.Review).Should().Be(kind is SessionAttentionKind.MissedReply or SessionAttentionKind.ScheduledResult);
        item.Supports(SessionAttentionAction.Dismiss).Should().Be(kind is SessionAttentionKind.Notice or SessionAttentionKind.BlockedRun);
        item.Supports((SessionAttentionAction)99).Should().BeFalse();
    }

    [Fact]
    public void QuestionSummaryDistinguishesPermissionAndUnknownKindsFailClosed()
    {
        var question = new SessionAttentionItem(Target(), Guid.NewGuid(), 1, SessionAttentionKind.Question);
        question.Summary.Should().Be("Needs an answer");
        (question with { RequiresPermission = true }).Summary.Should().Be("Needs permission");
        SessionAttentionDigest.Create([question])!.Speech(new(1, 2)).Should().Be("One question.");
        FluentActions.Invoking(() => (question with { Kind = (SessionAttentionKind)99 }).Summary)
            .Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(0, "You have three notifications.")]
    [InlineData(1, "You have three notifications. One needs an answer.")]
    public void MultipleConversationDigestCountsDecisions(int decisions, string text)
    {
        var items = Enumerable.Range(0, 3).Select(index => new SessionAttentionItem(Target(), Guid.NewGuid(), 1,
            index < decisions ? SessionAttentionKind.Question : SessionAttentionKind.Notice)).ToArray();
        SessionAttentionDigest.Create(items)!.Text.Should().Be(text);
    }

    [Fact]
    public void LargeDigestCountsUseDigits()
    {
        var items = Enumerable.Range(0, 13).Select(_ => new SessionAttentionItem(Target(), Guid.NewGuid(), 1,
            SessionAttentionKind.Notice)).ToArray();
        var digest = SessionAttentionDigest.Create(items)!;
        digest.Text.Should().Be("You have 13 notifications.");
        digest.Speech(new(1, 2)).Should().Be("13 notifications.");
    }

    public static TheoryData<string> InvalidPresentations => ["revision", "delivery", "notice-dismissed", "notice-until",
        "notice-invalid", "notice-both", "failure-both", "notice-offset", "failure-offset"];

    [Theory]
    [MemberData(nameof(InvalidPresentations))]
    public void InvalidPresentationStateIsRejected(string fault)
    {
        var valid = new ConversationPresentation(new(Guid.NewGuid()), new(Guid.NewGuid()), 1, "Check reports.");
        valid.Validate();
        var state = fault switch
        {
            "revision" => valid with { Revision = 0 },
            "delivery" => valid with { Delivery = (ReplyDelivery)99 },
            "notice-dismissed" => valid with { Notice = null, NoticeDismissed = true },
            "notice-until" => valid with { Notice = null, NoticeUntil = Now },
            "notice-invalid" => valid with { Notice = "" },
            "notice-both" => valid with { NoticeDismissed = true, NoticeUntil = Now },
            "failure-both" => valid with { FailureDismissed = true, FailureUntil = Now },
            "notice-offset" => valid with { NoticeUntil = Now.ToOffset(TimeSpan.FromHours(1)) },
            _ => valid with { FailureUntil = Now.ToOffset(TimeSpan.FromHours(1)) },
        };
        FluentActions.Invoking(state.Validate).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("item")]
    [InlineData("session")]
    [InlineData("revision")]
    [InlineData("unsupported")]
    [InlineData("listen")]
    public void StalePresentationChangeIsRejected(string fault)
    {
        var target = Target();
        var state = new ConversationPresentation(new(Guid.NewGuid()), target.Authority.SessionId, 1, "Check reports.");
        var notice = state.Project(target, 2, false, true, false, false, 0, Now).Single();
        var (item, action) = fault switch
        {
            "item" => (notice with { ItemId = Guid.NewGuid() }, SessionAttentionAction.Dismiss),
            "session" => (notice with { Target = Target() }, SessionAttentionAction.Dismiss),
            "revision" => (notice with { PresentationRevision = 2 }, SessionAttentionAction.Dismiss),
            "unsupported" => (notice, SessionAttentionAction.Review),
            _ => (notice with { Kind = SessionAttentionKind.MissedReply }, SessionAttentionAction.Listen),
        };
        FluentActions.Invoking(() => state.Change(item, action, Now)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ScheduledFailureWithoutAnswerStaysUntilSnoozeExpiresAndAnsweredRunIsNotBlocked()
    {
        var target = Target();
        var state = new ConversationPresentation(new(Guid.NewGuid()), target.Authority.SessionId, 1);
        var blocked = state.Project(target, 2, true, true, false, false, 0, Now).Single();
        blocked.Kind.Should().Be(SessionAttentionKind.BlockedRun);
        state.Project(target, 2, true, false, false, false, 0, Now).Should().BeEmpty();
        state = state.Change(blocked, SessionAttentionAction.Snooze, Now);
        state.Validate();
        state.Project(target, 2, true, true, false, false, 0, Now).Should().BeEmpty();
        state.Project(target, 2, true, true, false, false, 0, Now.AddMinutes(15)).Single().Kind.Should().Be(SessionAttentionKind.BlockedRun);
    }
}
