using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteConversationTests
{
    [Fact]
    public async Task VisibleOutputTracksOnlyTheLatestAnswerAcrossRestartWithoutReviewOrActivityRenewal()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        var session = f.Request.SessionId;
        var target = await f.Store.ReadMetadataAsync(session, f.Token);
        await Submit(f, session, "No answer yet");
        (await f.Store.ReadUnseenOutputsAsync(f.Token)).Should().BeEmpty();
        var first = await WindowsSqliteAnswerReviewTests.Answer(f, session, "first");
        var newest = await WindowsSqliteAnswerReviewTests.Answer(f, session, "latest");
        using (HostActivity.BeginRoot(first.Request, HostActivityLayer.Desktop, HostOperation.Presentation))
        {
            (await f.Store.MarkOutputVisibleAsync(target, first, static () => true, f.Token)).Should().BeNull();
        }
        using (HostActivity.BeginRoot(newest.Request, HostActivityLayer.Desktop, HostOperation.Presentation))
        {
            await f.Store.RecordDeliveryAsync(newest, ReplyDelivery.Played, f.Token);
            (await f.Store.MarkOutputVisibleAsync(target, newest, static () => false, f.Token)).Should().BeNull();
        }
        var page = await f.Store.ReadAnswerReviewsAsync(target, ConversationAnswerReviewFilter.All, null, 25, f.Token);
        await WindowsSqliteAnswerReviewTests.Mark(f, page, page.Rows.Single(row => row.RequestId == newest.Request.RequestId), true);
        (await f.Store.ReadUnseenOutputsAsync(f.Token))[session].Should().Be(newest.Request.RequestId);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var retention = await f.Store.ReadRetentionAsync(session, f.Token);
        var tasks = f.Count("host_tasks");
        f.Time.Now = f.Time.Now.AddHours(1);
        using (HostActivity.BeginRoot(newest.Request, HostActivityLayer.Desktop, HostOperation.Presentation))
        {
            var before = await f.Store.ValidatePassiveInspectionAsync(f.Token);
            var audit = await f.Store.MarkOutputVisibleAsync(target, newest, static () => true, f.Token);
            audit.Should().Be(before + 1);
            (await f.Store.MarkOutputVisibleAsync(target, newest, static () => true, f.Token)).Should().BeNull();
            audit.Should().Be(await f.Store.ValidatePassiveInspectionAsync(f.Token));
        }
        f.Count("conversation_answer_reviews").Should().Be(1);
        f.Count("host_tasks").Should().Be(tasks);
        (await f.Store.ReadRetentionAsync(session, f.Token)).DeleteDue.Should().Be(retention.DeleteDue);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadUnseenOutputsAsync(f.Token)).Should().BeEmpty();
        await Submit(f, session, "No second answer");
        (await f.Store.ReadUnseenOutputsAsync(f.Token)).Should().BeEmpty();
        var later = await WindowsSqliteAnswerReviewTests.Answer(f, session, "later");
        (await f.Store.ReadUnseenOutputsAsync(f.Token))[session].Should().Be(later.Request.RequestId);
        AuditText(f).Should().NotContain("private answer body");
    }

    [Fact]
    public async Task LosingThePrivateViewportAtCommitCannotClearUnseenOutput()
    {
        using var f = new InteractionStorageFixture();
        var checkpoint = new InteractionTransactionCheckpoint();
        f.Reopen(checkpoint);
        await f.InitializeAsync();
        await FinishInitial(f);
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var answer = await WindowsSqliteAnswerReviewTests.Answer(f, f.Request.SessionId, "lost owner");
        var visible = true;
        checkpoint.Commit = (_, _) => visible = false;
        using var root = HostActivity.BeginRoot(answer.Request, HostActivityLayer.Desktop, HostOperation.Presentation);
        await f.Store.Invoking(store => store.MarkOutputVisibleAsync(target, answer, () => visible, f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        (await f.Store.ReadUnseenOutputsAsync(f.Token))[f.Request.SessionId].Should().Be(answer.Request.RequestId);
        f.Count("session_visible_output").Should().Be(0);
        f.Count("conversation_answer_reviews").Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NotificationIsRecordedBeforeCompletionAndSurvivesOnlyWithItsMessage(bool retentionDue)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        var session = f.Request.SessionId;
        var request = Fresh(session);
        var source = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        SessionAttentionItem original;
        var fresh = new List<FreshSessionNotice>();
        f.Store.NoticeRecorded += fresh.Add;
        using (var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainConversationMessageAsync(request, new(1), 1, "original", static () => true, f.Token);
            await f.Store.BeginConversationExecutionAsync(request, source, 1, static () => true, f.Token);
            (await f.Store.RecordNoticeAsync(source, new(1), "private notice", static () => true, f.Token)).Should().BeTrue();
            (await f.Store.RecordNoticeAsync(source, new(1), "private notice", static () => true, f.Token)).Should().BeTrue();
            (await f.Store.RecordNoticeAsync(source, new(1), "different", static () => true, f.Token)).Should().BeFalse();
            var notice = fresh.Should().ContainSingle().Which;
            var starts = 0;
            await f.Store.StartNoticeSpeechAsync(notice, static () => true, () => starts++, f.Token);
            await f.Store.Invoking(store => store.StartNoticeSpeechAsync(notice with { Text = "other" },
                static () => true, () => starts++, f.Token)).Should().ThrowAsync<OperationCanceledException>();
            starts.Should().Be(1);
            original = (await f.Store.ReadAttentionAsync(f.Token)).Single();
            original.Kind.Should().Be(SessionAttentionKind.Notice);
            (await f.Store.ReadAttentionContentAsync(original, f.Token)).Text.Should().Be("private notice");
            (await f.Tasks.ReadTaskAsync(request.TaskId, f.Token))!.State.Should().Be(HostTaskState.DispatchRecorded);
            f.Count("host_questions").Should().Be(0);
            var completed = await f.Store.CompleteConversationExecutionAsync(request,
                new(ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome, source, new("private answer", null)),
                static () => true, f.Token);
            await f.Store.RecordDeliveryAsync(completed.Message, ReplyDelivery.Interrupted, f.Token);
        }
        AuditText(f).Should().NotContain("private notice").And.NotContain("private answer");
        f.Reopen();
        f.Store.NoticeRecorded += fresh.Add;
        await f.Store.InitializeAsync(f.Token);
        fresh.Should().ContainSingle("reopening never publishes an earlier notification for playback");
        await f.Store.Invoking(store => store.StartNoticeSpeechAsync(fresh.Single(), static () => true,
            () => throw new InvalidOperationException("Restart replay"), f.Token)).Should().ThrowAsync<OperationCanceledException>();
        await f.Store.Invoking(store => store.ReadAttentionContentAsync(original, f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        var items = await f.Store.ReadAttentionAsync(f.Token);
        var missed = items.Single(item => item.Kind == SessionAttentionKind.MissedReply);
        using (HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Presentation))
        {
            var answer = await f.Store.ReadConversationMessageAsync(session, request.RequestId, f.Token);
            (await f.Store.MarkOutputVisibleAsync(missed.Target, answer, static () => true, f.Token)).Should().NotBeNull();
        }
        (await f.Store.ReadUnseenOutputsAsync(f.Token)).Should().BeEmpty();
        (await f.Store.ReadAttentionAsync(f.Token)).Should().Equal(items);
        var retention = await f.Store.ReadRetentionAsync(session, f.Token);
        (await f.Store.ReadAttentionContentAsync(missed, f.Token)).Text.Should().Be("private answer");
        f.Time.Now = f.Time.Now.AddMinutes(1);
        var control = Fresh(session);
        using (var root = HostActivity.BeginRoot(control, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RecordControlIntentAsync(control, f.Token);
            await f.Store.ChangeAttentionAsync(control, items.Single(item => item.Kind == SessionAttentionKind.Notice),
                SessionAttentionAction.Snooze, static () => true, f.Token);
        }
        (await f.Store.ReadAttentionAsync(f.Token)).Single().Kind.Should().Be(SessionAttentionKind.MissedReply);
        f.Time.Now = f.Time.Now.AddMinutes(15);
        (await f.Store.ReadAttentionAsync(f.Token)).Should().HaveCount(2);
        f.Count("conversation_answer_reviews").Should().Be(0);
        (await f.Store.ReadRetentionAsync(session, f.Token)).DeleteDue.Should().Be(retention.DeleteDue);
        if (retentionDue)
        {
            f.Time.Now = retention.DeleteDue;
            using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
                HostActivityLayer.Application, HostOperation.Retention);
            (await f.Store.ApplyRetentionAsync(static () => true, static (_, _) => ValueTask.CompletedTask, f.Token))
                .Deleted.Should().Be(1);
        }
        else
        {
            var preview = await f.Store.PreviewDispositionAsync(session, new(1), 1, f.Token);
            var delete = Fresh(session);
            using var root = HostActivity.BeginRoot(delete, HostActivityLayer.Application, HostOperation.Request);
            await f.Store.RecordControlIntentAsync(delete, f.Token);
            await f.Store.DisposeSessionAsync(delete, preview, static () => true, f.Token);
        }
        f.Count("conversation_presentation").Should().Be(0);
        f.Count("session_visible_output").Should().Be(0);
        (await f.Store.ReadAttentionAsync(f.Token)).Should().BeEmpty();
        await f.Store.Invoking(store => store.ReadAttentionContentAsync(missed, f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task MigrationPreservesEarlierAnswersWithoutInferringMissedSpeech()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        var request = Fresh(f.Request.SessionId);
        var source = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        using (var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainConversationMessageAsync(request, new(1), 1, "original", static () => true, f.Token);
            await f.Store.BeginConversationExecutionAsync(request, source, 1, static () => true, f.Token);
            await f.Store.CompleteConversationExecutionAsync(request,
                new(ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome, source, new("retained answer", null)),
                static () => true, f.Token);
        }
        f.RestoreVersion27Schema();
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadAttentionAsync(f.Token)).Should().BeEmpty();
        (await f.Store.ReadUnseenOutputsAsync(f.Token)).Should().BeEmpty();
        f.Count("conversation_answer_reviews").Should().Be(0);
        var fresh = await WindowsSqliteAnswerReviewTests.Answer(f, request.SessionId, "after migration");
        (await f.Store.ReadUnseenOutputsAsync(f.Token))[request.SessionId].Should().Be(fresh.Request.RequestId);
        (await f.Store.ReadConversationMessageAsync(request.SessionId, request.RequestId, f.Token))
            .AssistantResponse!.Body.Should().Be("retained answer");
    }
}
