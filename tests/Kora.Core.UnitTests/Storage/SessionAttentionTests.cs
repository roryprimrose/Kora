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
}
