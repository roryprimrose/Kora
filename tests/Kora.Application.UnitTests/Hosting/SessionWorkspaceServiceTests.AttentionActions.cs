using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class SessionWorkspaceServiceTests
{
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void NoticeSpeechAdmissionRequiresBothPrivateInspectionAndControl(bool inspect, bool control, bool admitted)
    {
        using var f = new Fixture { CanInspect = inspect, CanControl = control };
        f.Service.NoticeAdmission.Should().Be(admitted ? f.ControlRevision : null);
    }

    [Fact]
    public async Task StoresWithoutAttentionOrDisplayProgressReportThemUnavailable()
    {
        using var f = new Fixture();
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        f.Service.SupportsAttention.Should().BeFalse();
        f.Service.SupportsOutputVisibility.Should().BeFalse();
        await f.Service.Invoking(service => service.ReadUnseenOutputsAsync(f.Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*displayed output*");
        await f.Service.Invoking(service => service.ReadAttentionAsync(static () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*notifications aren't available*");
    }

    [Theory]
    [InlineData("current")]
    [InlineData("inspect")]
    [InlineData("control")]
    [InlineData("revision")]
    [InlineData("hidden")]
    public async Task DisplayedOutputAdvancesOnlyWhileTheSameAnswerStaysPrivatelyVisible(string change)
    {
        using var f = new ActionFixture();
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        f.Service.SupportsAttention.Should().BeTrue();
        f.Service.SupportsOutputVisibility.Should().BeTrue();
        (await f.Service.ReadUnseenOutputsAsync(f.Token)).Should().ContainKey(f.Request.SessionId);
        f.BeforeVisible = () =>
        {
            if (change is "inspect") { f.CanInspect = false; }
            if (change is "control") { f.CanControl = false; }
            if (change is "revision") { f.AdvanceRevision(); }
        };
        var mark = () => f.Service.MarkOutputVisibleAsync(new(f.Session, null), f.Answer,
            () => change is not "hidden", f.Token);
        if (change is "inspect" or "revision")
        {
            await mark.Should().ThrowAsync<InvalidOperationException>();
            return;
        }
        (await mark()).Should().Be(change is "current");
    }

    [Theory]
    [InlineData("confirmed")]
    [InlineData("hidden")]
    [InlineData("drift-before")]
    [InlineData("drift-after")]
    [InlineData("drift-hidden")]
    [InlineData("wrong-receipt")]
    [InlineData("privacy")]
    public async Task DisplayProgressAcceptsOnlyItsOwnAuditUnderBoundRetention(string scenario)
    {
        using var f = new ActionFixture { PassiveRevision = 12, WrongReceipt = scenario is "wrong-receipt" };
        await using var admission = CreateRetentionAdmission();
        await using var retention = BindRetention(f, admission, new RetentionStore());
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Desktop, HostOperation.Presentation);
        f.BeforeVisible = () =>
        {
            if (scenario is "drift-before" or "drift-hidden") { f.PassiveRevision++; }
        };
        f.AfterVisible = () =>
        {
            if (scenario is "drift-after") { f.PassiveRevision++; }
            if (scenario is "privacy") { f.CanControl = false; }
        };
        var mark = () => f.Service.MarkOutputVisibleAsync(new(f.Session, null), f.Answer,
            () => scenario is not ("hidden" or "drift-hidden"), f.Token);
        if (scenario is "confirmed" or "hidden") { (await mark()).Should().Be(scenario is "confirmed"); }
        else { await mark.Should().ThrowAsync<InvalidOperationException>(); }
        f.PassiveInspectionCalls.Should().Be(scenario is "privacy" ? 1 : 2);
        f.TaskWrites.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AttentionReadRechecksAdmissionBeforeAndAfterTheStoreRead(bool before)
    {
        using var f = new ActionFixture();
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        var admitted = !before;
        f.AfterAttentionRead = () => admitted = false;
        await f.Service.Invoking(service => service.ReadAttentionAsync(() => admitted, f.Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("Session access changed*");
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("blocked")]
    [InlineData("succeeded-block")]
    [InlineData("other-item")]
    [InlineData("revoked")]
    public async Task AttentionContentDescribesBlockedRunsAndRejectsAnyOtherSource(string shape)
    {
        using var f = new ActionFixture();
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        var admitted = true;
        var scheduled = HostRequest.Create(RequestOrigin.Scheduled);
        var blocked = new ConversationMessage(scheduled, new(1), 1, 1, DateTimeOffset.UtcNow, "Run",
            ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderBusy);
        f.Content = shape switch
        {
            "blocked" => new(f.Request, "Raw blocked text", blocked),
            "succeeded-block" => new(f.Request, "Raw text", blocked with { Request = f.Request }),
            "other-item" => new(new(new(Guid.NewGuid()), f.Request.SessionId, f.Request.TaskId, RequestOrigin.LocalUi), "Other"),
            _ => new(f.Request, "Private reminder"),
        };
        if (shape is "revoked") { f.AfterContentRead = () => admitted = false; }
        var read = () => f.Service.ReadAttentionContentAsync(f.Item, () => admitted, f.Token);
        if (shape is "other-item" or "revoked")
        {
            await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("*changed*");
            return;
        }
        var expected = shape switch
        {
            "blocked" => AutomationDispatcher.DescribeIssue(blocked),
            "succeeded-block" => f.Item.Summary,
            _ => "Private reminder",
        };
        (await read()).Text.Should().Be(expected);
    }

    [Theory]
    [InlineData("system")]
    [InlineData("invocation")]
    [InlineData("revoked")]
    [InlineData("unsupported")]
    public async Task AttentionActionsRefuseNonOriginalInputBeforeReadingContent(string failure)
    {
        using var f = new ActionFixture();
        var request = failure switch
        {
            "system" => new HostRequest(f.Request.RequestId, f.Request.SessionId, f.Request.TaskId, RequestOrigin.HostSystem),
            "invocation" => new HostRequest(f.Request.RequestId, f.Request.SessionId, f.Request.TaskId, RequestOrigin.LocalUi, new(Guid.NewGuid())),
            _ => f.Request,
        };
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var action = failure is "unsupported" ? SessionAttentionAction.Review : SessionAttentionAction.Dismiss;
        await f.Service.Invoking(service => service.ActOnAttentionAsync(f.Item, action, request.Origin,
                () => failure is not "revoked", f.Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("Choose a current notification*");
        f.ContentReads.Should().Be(0);
        f.TaskWrites.Should().BeEmpty();
    }

    [Fact]
    public async Task ListenWithoutBoundPlaybackPointsBackToSessions()
    {
        using var f = new ActionFixture();
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        await f.Service.Invoking(service => service.ActOnAttentionAsync(f.Item, SessionAttentionAction.Listen,
                RequestOrigin.LocalUi, static () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("Playback isn't available*");
        f.TaskWrites.Should().BeEmpty();
    }

    [Fact]
    public async Task CancelledPlaybackStaysCancelledWithoutAnyWrite()
    {
        using var f = new ActionFixture();
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        f.Service.BindAttentionPlayback((_, _, _, _, token) => throw new OperationCanceledException(token));
        await f.Service.Invoking(service => service.ActOnAttentionAsync(f.Item, SessionAttentionAction.Listen,
                RequestOrigin.LocalUi, static () => true, f.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        f.TaskWrites.Should().BeEmpty();
    }

    [Theory]
    [InlineData(SessionAttentionAction.Dismiss, true, "Notification dismissed.")]
    [InlineData(SessionAttentionAction.Snooze, true, "Snoozed for 15 minutes.")]
    [InlineData(SessionAttentionAction.Dismiss, false, null)]
    public async Task DismissAndSnoozeChangeOnlyTheExactNoticeUnderANewControlRequest(
        SessionAttentionAction action, bool confirmed, string? expected)
    {
        using var f = new ActionFixture { Confirmed = confirmed };
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        var change = () => f.Service.ActOnAttentionAsync(f.Item, action, RequestOrigin.LocalUi, static () => true, f.Token);
        if (expected is null)
        {
            await change.Should().ThrowAsync<InvalidOperationException>().WithMessage("*couldn't be confirmed*");
        }
        else
        {
            (await change()).Should().Be(expected);
        }
        f.Changes.Should().ContainSingle().Which.Should().Be((f.Item, action));
        f.TaskWrites.Should().NotBeEmpty().And.OnlyContain(task => task.Request.RequestId != f.Request.RequestId
            && task.Request.SessionId == f.Request.SessionId && task.Request.Origin == RequestOrigin.LocalUi);
    }

    [Theory]
    [InlineData("second-page")]
    [InlineData("changed")]
    [InlineData("revoked")]
    public async Task ReviewMarksOnlyTheExactAnswerRevisionAcrossPages(string shape)
    {
        using var f = new ActionFixture();
        f.Item = f.Item with { Kind = SessionAttentionKind.ScheduledResult, ReviewRevision = 4 };
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        var target = f.Item.Target;
        var exact = new ConversationAnswerReviewRow(f.Request.RequestId, Guid.NewGuid(), 1, f.Item.Revision,
            DateTimeOffset.UtcNow, 4, false);
        var other = exact with { RequestId = new(Guid.NewGuid()) };
        var cursor = new ConversationAnswerReviewCursor(target, ConversationAnswerReviewFilter.NotMarkedReviewed, 3, 0, 1);
        f.Pages.Enqueue(new(target, ConversationAnswerReviewFilter.NotMarkedReviewed, 3, 0, 2, 2, [other], cursor));
        f.Pages.Enqueue(new(target, ConversationAnswerReviewFilter.NotMarkedReviewed, 3, 0, 2, 2,
            [shape is "changed" ? exact with { MessageRevision = 9 } : exact], null));
        var admitted = true;
        if (shape is "revoked") { f.AfterReviewPage = () => admitted = false; }
        var review = () => f.Service.ActOnAttentionAsync(f.Item, SessionAttentionAction.Review, RequestOrigin.LocalUi,
            () => admitted, f.Token);
        if (shape is "second-page")
        {
            (await review()).Should().Be("Answer marked reviewed.");
            f.Reviewed.Should().ContainSingle().Which.Should().Be(exact);
            return;
        }
        await review.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(shape is "changed" ? "The answer changed*" : "Private session access changed*");
        f.Reviewed.Should().BeEmpty();
        f.TaskWrites.Should().BeEmpty();
    }

    private sealed class ActionFixture : Fixture, ISessionAttentionStore, ISessionAnswerReviewStore, ISessionOutputVisibilityStore
    {
        internal ActionFixture()
        {
            Item = new(new(Session, null), Request.RequestId.Value, 2, SessionAttentionKind.Notice, 1);
            Content = new(Request, "Private reminder");
            Answer = new(Request, new(1), 1, 3, DateTimeOffset.UtcNow, "original",
                ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome);
        }

        internal SessionAttentionItem Item { get; set; }
        internal SessionAttentionContent Content { get; set; }
        internal ConversationMessage Answer { get; }
        internal bool Confirmed { get; init; } = true;
        internal int ContentReads { get; private set; }
        internal Action? AfterAttentionRead { get; set; }
        internal Action? AfterContentRead { get; set; }
        internal Action? AfterReviewPage { get; set; }
        internal Action? BeforeVisible { get; set; }
        internal Action? AfterVisible { get; set; }
        internal bool WrongReceipt { get; init; }
        internal Queue<ConversationAnswerReviewPage> Pages { get; } = [];
        internal List<(SessionAttentionItem, SessionAttentionAction)> Changes { get; } = [];
        internal List<ConversationAnswerReviewRow> Reviewed { get; } = [];

        public ValueTask<IReadOnlyList<SessionAttentionItem>> ReadAttentionAsync(CancellationToken token)
        {
            AfterAttentionRead?.Invoke();
            return ValueTask.FromResult<IReadOnlyList<SessionAttentionItem>>([Item]);
        }

        public ValueTask<SessionAttentionContent> ReadAttentionContentAsync(SessionAttentionItem item, CancellationToken token)
        {
            ContentReads++;
            AfterContentRead?.Invoke();
            return ValueTask.FromResult(Content);
        }

        public ValueTask<bool> RecordNoticeAsync(ModelTurnProvenance execution, HostRevision generation,
            string message, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask RecordDeliveryAsync(ConversationMessage message, ReplyDelivery delivery, CancellationToken token) =>
            throw new NotSupportedException();

        public async ValueTask<bool> ChangeAttentionAsync(HostRequest control, SessionAttentionItem item,
            SessionAttentionAction action, Func<bool> admitted, CancellationToken token)
        {
            admitted().Should().BeTrue();
            Changes.Add((item, action));
            await CommitAsync(new(control, new(2), HostTaskState.Succeeded), 1, token);
            return Confirmed;
        }

        public ValueTask<ConversationAnswerReviewPage> ReadAnswerReviewsAsync(SessionWorkspaceEntry target,
            ConversationAnswerReviewFilter filter, ConversationAnswerReviewCursor? cursor, int limit, CancellationToken token)
        {
            AfterReviewPage?.Invoke();
            return ValueTask.FromResult(Pages.Dequeue());
        }

        public ValueTask<ConversationMessage> ReadAnswerReviewMessageAsync(ConversationAnswerReviewPage page,
            ConversationAnswerReviewRow row, CancellationToken token) => ValueTask.FromResult(Answer);

        public async ValueTask<ConversationAnswerReviewRow> SetAnswerReviewedAsync(HostRequest control,
            ConversationAnswerReviewPage page, ConversationAnswerReviewRow row, bool reviewed, Func<bool> admitted,
            CancellationToken token)
        {
            admitted().Should().BeTrue();
            Reviewed.Add(row);
            await CommitAsync(new(control, new(2), HostTaskState.Succeeded), 1, token);
            return row with { MarkedReviewed = reviewed };
        }

        public ValueTask<IReadOnlyDictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>> ReadUnseenOutputsAsync(
            CancellationToken token) =>
            ValueTask.FromResult<IReadOnlyDictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>>(
                new Dictionary<HostId<SessionIdentity>, HostId<RequestIdentity>> { [Request.SessionId] = Request.RequestId });

        public ValueTask<long?> MarkOutputVisibleAsync(SessionWorkspaceEntry target, ConversationMessage answer,
            Func<bool> visible, CancellationToken token)
        {
            BeforeVisible?.Invoke();
            if (!visible()) { return ValueTask.FromResult<long?>(null); }
            var audit = ++PassiveRevision;
            AfterVisible?.Invoke();
            return ValueTask.FromResult<long?>(WrongReceipt ? audit - 1 : audit);
        }
    }
}
