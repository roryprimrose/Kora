using AwesomeAssertions;
using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData("notice")]
    [InlineData("explicit")]
    [InlineData("read-only")]
    public async Task QueuedStorageRejectsAContradictoryCleanSettlementButAllowsAReadOnlyDispatch(string operation)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var session = f.Request.SessionId;
        var target = await f.Store.ReadMetadataAsync(session, f.Token);
        var adapter = new NativeRetryAdapter { HoldFirst = true };
        await using var composed = new Composition(f, adapter: adapter);
        var pending = composed.Conversation.SubmitAsync(target, "synthetic test", static () => true, f.Token);
        var execution = await adapter.Started.Task.WaitAsync(f.Token);
        var request = execution.Request;
        try
        {
            // Deliberately leave the in-memory effect flag clean to exercise the independent store check.
            if (operation is "read-only" or "explicit")
            {
                f.Request = new(request.RequestId, session, request.TaskId, request.Origin, new(Guid.NewGuid()));
                f.Proposal = new(f.Request, new(Guid.NewGuid()), new(1), InteractionStorageFixture.Binding(),
                    HostOperationEffect.BoundedRead, f.Time.Now.AddMinutes(1));
                f.ObservationRevision = 0;
                await f.PublishAsync();
                var grant = await f.GrantAsync("once");
                var use = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, f.Token));
                var dispatch = await f.RunAsync(() => f.Authorization.DispatchAsync(f.Request, use.Admission!, f.Token));
                dispatch.Outcome.Should().Be(HostInteractionOutcome.Consumed);
            }
            if (operation is not "read-only")
            {
                // The explicit mark must promote an already Blocked child, not just a clean root.
                using var owner = HostActivity.BeginRoot(operation is "explicit" ? f.Request : request,
                    HostActivityLayer.Application, HostOperation.Request);
                if (operation is "notice")
                { (await f.Store.RecordNoticeAsync(execution, new(1), "synthetic notice", static () => true, f.Token)).Should().BeTrue(); }
                else { await f.Store.DisqualifyRecoveryAsync(execution, new(1), static () => true, f.Token); }
            }
        }
        finally { adapter.Release.TrySetResult(new(ModelTurnOutcome.Unavailable, execution.Selection)); }
        if (operation is "read-only")
        {
            (await pending).Message.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
            (await f.Store.ReadAttemptSettlementAsync(session, request.RequestId, f.Token))!
                .Effects.Should().Be(ConversationAttemptEffects.NoConsequentialDispatch);
        }
        else
        {
            var failed = await FluentActions.Awaiting(() => pending).Should().ThrowAsync<ConversationSubmissionUnconfirmedException>();
            failed.Which.InnerException.Should().BeOfType<InvalidOperationException>();
            (await f.Store.ReadAttemptSettlementAsync(session, request.RequestId, f.Token)).Should().BeNull();
            (await f.Store.ReadConversationMessageAsync(session, request.RequestId, f.Token)).RetryModel.Should().BeNull();
            (await f.Tasks.ReadTaskAsync(request.TaskId, f.Token))!.State.Should().Be(HostTaskState.DispatchRecorded);
        }
        adapter.Calls.Should().Be(1);
        composed.Model.Close();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task QueuedStorageSupersedesOnlyTheJoinedTimeoutAndPreservesOrderedTailAcrossRestart(bool expireBeforeReview, bool allExpired)
    {
        using var f = new InteractionStorageFixture();
        var checkpoint = new InteractionTransactionCheckpoint();
        f.Reopen(checkpoint);
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var session = f.Request.SessionId;
        var target = await f.Store.ReadMetadataAsync(session, f.Token);
        var adapter = new NativeRetryAdapter { HoldFirst = true };
        await using var composed = new Composition(f, adapter: adapter);
        var request = composed.Conversation.SubmitAsync(target, "timeout", static () => true, f.Token);
        var execution = await adapter.Started.Task.WaitAsync(f.Token);
        var next = WindowsSqliteConversationTests.Fresh(session);
        var last = WindowsSqliteConversationTests.Fresh(session);
        try
        {
            using (HostActivity.BeginRoot(next, HostActivityLayer.Application, HostOperation.Request))
            {
                await f.Store.RetainPendingConversationMessageAsync(next, new(1), 1, "waiting",
                    [execution.Request], static () => true, f.Token);
            }
            using (HostActivity.BeginRoot(last, HostActivityLayer.Application, HostOperation.Request))
            {
                await f.Store.RetainPendingConversationMessageAsync(last, new(1), 1, "expiring",
                    [execution.Request, next], static () => true, f.Token);
            }
        }
        finally
        {
            adapter.Release.TrySetResult(new(ModelTurnOutcome.TimedOut, execution.Selection, Reason: ModelTurnReason.DeadlineExceeded));
        }
        var timedOut = await request;
        timedOut.Message.Outcome.Should().Be(ModelTurnOutcome.TimedOut);
        timedOut.Message.RetryModel.Should().BeNull("a timeout uses the reviewed current-model route");
        (await f.Store.ReadAttemptSettlementAsync(session, execution.Request.RequestId, f.Token))!
            .Effects.Should().Be(ConversationAttemptEffects.NoConsequentialDispatch);
        async Task Expire(HostRequest pending)
        {
            using var owner = HostActivity.BeginRoot(pending, HostActivityLayer.Application, HostOperation.Request);
            await f.Store.CompleteConversationSubmissionAsync(pending, ModelTurnOutcome.Denied,
                ModelTurnReason.ContextExpired, static () => true, f.Token);
        }
        var retry = WindowsSqliteConversationTests.Fresh(session);
        if (expireBeforeReview)
        {
            var stale = await f.Store.ReadConversationPathAsync(session, f.Token);
            await Expire(last);
            if (allExpired) { await Expire(next); }
            using var owner = HostActivity.BeginRoot(retry, HostActivityLayer.Application, HostOperation.Request);
            await f.Store.Invoking(store => store.RetainQueuedTimeoutRetryAsync(retry, target, stale.Head,
                stale.Active[0], stale.Active.RemoveAt(0), static () => true, f.Token).AsTask())
                .Should().ThrowAsync<InvalidOperationException>();
            f.Count("conversation_retry_links").Should().Be(0);
        }
        var path = await f.Store.ReadConversationPathAsync(session, f.Token);
        var source = path.Active[0];
        var tail = path.Active.RemoveAt(0);
        using (HostActivity.BeginRoot(retry, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.Invoking(store => store.RetainQueuedTimeoutRetryAsync(retry, target, path.Head, source,
                [.. tail.Reverse()], static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
            await f.Store.Invoking(store => store.RetainQueuedTimeoutRetryAsync(retry, target, path.Head, source,
                [tail[0]], static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
            await f.Store.Invoking(store => store.RetainConversationRetryAsync(retry, target, path.Head, source,
                static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
            var before = f.Count("security_audit_events");
            checkpoint.Commit = (connection, transaction) =>
            {
                checkpoint.Commit = null;
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = "DELETE FROM conversation_attempt_settlements WHERE request_id=$source;";
                command.Parameters.AddWithValue("$source", source.Request.RequestId.Value.ToString("D"));
                command.ExecuteNonQuery().Should().Be(1);
            };
            await f.Store.Invoking(store => store.RetainQueuedTimeoutRetryAsync(retry, target, path.Head, source,
                tail, static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
            var unrelated = WindowsSqliteConversationTests.Fresh(session);
            checkpoint.Commit = (connection, transaction) =>
            {
                checkpoint.Commit = null;
                Kora.Windows.Storage.WindowsSqliteHostTaskStore.WriteTask(connection, transaction,
                    new(unrelated, new(1), HostTaskState.IntentRecorded));
            };
            await f.Store.Invoking(store => store.RetainQueuedTimeoutRetryAsync(retry, target, path.Head, source,
                tail, static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
            (await f.Tasks.ReadTaskAsync(unrelated.TaskId, f.Token)).Should().BeNull();
            f.Count("security_audit_events").Should().Be(before);
            f.Count("conversation_retry_links").Should().Be(0);
            (await f.Tasks.ReadTaskAsync(retry.TaskId, f.Token)).Should().BeNull();
            var accepted = await f.Store.RetainQueuedTimeoutRetryAsync(retry, target, path.Head, source, tail,
                static () => true, f.Token);
            accepted.NewlyCommitted.Should().BeTrue();
            accepted.Receipt.Message.Body.Should().Be(timedOut.Message.Body);
            var duplicate = await f.Store.RetainQueuedTimeoutRetryAsync(retry, target, path.Head, source, tail,
                static () => true, f.Token);
            duplicate.NewlyCommitted.Should().BeFalse();
            duplicate.Receipt.Should().Be(accepted.Receipt);
        }
        using (HostActivity.BeginRoot(next, HostActivityLayer.Application, HostOperation.Request))
        {
            var dispatch = () => f.Store.BeginConversationExecutionAsync(next,
                new(new(Guid.NewGuid()), next, execution.Selection), 1, static () => true, f.Token).AsTask();
            if (allExpired) { await dispatch.Should().ThrowAsync<InvalidDataException>(); }
            else { await dispatch.Should().ThrowAsync<InvalidOperationException>(); }
        }
        if (!expireBeforeReview) { await Expire(last); }
        ConversationSubmissionReceipt completed;
        using (HostActivity.BeginRoot(retry, HostActivityLayer.Application, HostOperation.Request))
        {
            var turn = new ModelTurnProvenance(new(Guid.NewGuid()), retry, execution.Selection);
            await f.Store.BeginConversationExecutionAsync(retry, turn, 1, static () => true, f.Token);
            completed = await f.Store.CompleteConversationExecutionAsync(retry, expireBeforeReview
                ? new(ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome, turn, new("retry answer", null))
                : new(ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderOutcome, turn), static () => true, f.Token);
        }
        (await f.Tasks.ReadTaskAsync(next.TaskId, f.Token))!.State.Should()
            .Be(allExpired ? HostTaskState.Denied : HostTaskState.IntentRecorded);
        (await f.Store.ReadConversationMessageAsync(session, last.RequestId, f.Token)).Reason.Should().Be(ModelTurnReason.ContextExpired);
        (await f.Store.ReadConversationMessageAsync(session, execution.Request.RequestId, f.Token)).Should().Be(timedOut.Message);
        composed.Model.Close();
        ConversationMessage? resumed = null;
        if (expireBeforeReview && !allExpired)
        {
            (await f.Store.ReadUnseenOutputsAsync(f.Token))[session].Should().Be(retry.RequestId);
            using (HostActivity.BeginRoot(retry, HostActivityLayer.Desktop, HostOperation.Presentation))
            {
                (await f.Store.MarkOutputVisibleAsync(target, completed.Message, static () => true, f.Token)).Should().NotBeNull();
            }
            (await f.Store.ReadUnseenOutputsAsync(f.Token)).Should().BeEmpty();
            // Simulate the lane's later explicit Resume, not a release by retry completion.
            using (HostActivity.BeginRoot(next, HostActivityLayer.Application, HostOperation.Request))
            {
                var turn = new ModelTurnProvenance(new(Guid.NewGuid()), next, execution.Selection);
                await f.Store.BeginConversationExecutionAsync(next, turn, 1, static () => true, f.Token);
                resumed = (await f.Store.CompleteConversationExecutionAsync(next,
                    new(ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome, turn, new("resumed answer", null)),
                    static () => true, f.Token)).Message;
            }
            resumed.Sequence.Should().BeLessThan(completed.Message.Sequence);
            (await f.Store.ReadUnseenOutputsAsync(f.Token))[session].Should().Be(next.RequestId);
            using (HostActivity.BeginRoot(retry, HostActivityLayer.Desktop, HostOperation.Presentation))
            {
                (await f.Store.MarkOutputVisibleAsync(target, completed.Message, static () => true, f.Token)).Should().BeNull();
            }
        }
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var reopened = await f.Store.ReadConversationPathAsync(session, f.Token);
        reopened.Active.Select(row => row.Request).Should().Equal(next, last, retry);
        reopened.Retired(execution.Request).Should().BeTrue();
        reopened.Links.Should().ContainSingle().Which.PreservesTail.Should().BeTrue();
        var recovery = await new Kora.Application.Hosting.HostTaskCoordinator(f.Tasks).RecoverAsync(100, f.Token);
        if (allExpired)
        {
            recovery.Should().BeEmpty();
            (await f.Store.ReadConversationMessageAsync(session, next.RequestId, f.Token)).Reason.Should().Be(ModelTurnReason.ContextExpired);
        }
        else if (resumed is null) { recovery.Should().ContainSingle().Which.State.Should().Be(HostTaskState.Interrupted); }
        else
        {
            recovery.Should().BeEmpty();
            (await f.Store.ReadUnseenOutputsAsync(f.Token))[session].Should().Be(next.RequestId);
            using (HostActivity.BeginRoot(next, HostActivityLayer.Desktop, HostOperation.Presentation))
            {
                (await f.Store.MarkOutputVisibleAsync(target, resumed, static () => true, f.Token)).Should().NotBeNull();
            }
            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            (await f.Store.ReadUnseenOutputsAsync(f.Token)).Should().BeEmpty();
        }
        (await f.Store.ReadConversationPathAsync(session, f.Token)).Active.Select(row => row.Request)
            .Should().Equal(next, last, retry);
        adapter.Calls.Should().Be(1);
    }
}
