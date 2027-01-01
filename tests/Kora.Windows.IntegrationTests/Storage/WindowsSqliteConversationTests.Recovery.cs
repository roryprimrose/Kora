using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteConversationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConsequenceFenceOutlivesAnInterruptedOrUnsettledExecutionWithoutGrantingRetry(bool interrupted)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        var session = f.Request.SessionId;
        var target = await f.Store.ReadMetadataAsync(session, f.Token);
        var request = Fresh(session);
        var execution = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.CopilotCandidate);
        using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainConversationMessageAsync(request, new(1), 1, "original", static () => true, f.Token);
            await f.Store.Invoking(store => store.DisqualifyRecoveryAsync(execution, new(1),
                static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
            await f.Store.BeginConversationExecutionAsync(request, execution, 1, static () => true, f.Token);
            await f.Store.Invoking(store => store.DisqualifyRecoveryAsync(execution with { Turn = new(Guid.NewGuid()) },
                new(1), static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
            await f.Store.Invoking(store => store.DisqualifyRecoveryAsync(execution, new(2),
                static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
            await f.Store.DisqualifyRecoveryAsync(execution, new(1), static () => true, f.Token);
            if (!interrupted)
            {
                await f.Store.CompleteConversationExecutionAsync(request,
                    new(ModelTurnOutcome.TimedOut, ModelTurnReason.DeadlineExceeded, execution), static () => true, f.Token);
            }
        }
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        if (interrupted)
        { (await new HostTaskCoordinator(f.Tasks).RecoverAsync(100, f.Token)).Single().State.Should().Be(HostTaskState.Unknown); }
        var source = await f.Store.ReadConversationMessageAsync(session, request.RequestId, f.Token);
        source.Outcome.Should().Be(interrupted ? ModelTurnOutcome.Unknown : ModelTurnOutcome.TimedOut);
        (await f.Store.HasExplicitLifecycleHoldAsync(target, f.Token)).Should().BeTrue();
        (await f.Store.InspectContinuationAsync(new(target, Guid.NewGuid(), 0, 0), f.Token)).Should().BeNull();
        (await f.Store.ReadAttemptSettlementAsync(session, request.RequestId, f.Token)).Should().BeNull();
        var retry = Fresh(session);
        var path = await f.Store.ReadConversationPathAsync(session, f.Token);
        using var owner = HostActivity.BeginRoot(retry, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.Invoking(store => store.RetainConversationRetryAsync(retry, target, path.Head,
            ConversationMessageReference.From(source), static () => true, f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        (await f.Tasks.ReadTaskAsync(retry.TaskId, f.Token)).Should().BeNull();
        f.Count("conversation_messages").Should().Be(1);
    }

    [Theory]
    [InlineData("audit")]
    [InlineData("cancel")]
    [InlineData("lost-admission")]
    [InlineData("missing-binding")]
    public async Task ConsequenceFenceRequiresTheExactLiveBindingAndAtomicAuditAtCommit(string failure)
    {
        using var f = new InteractionStorageFixture();
        var checkpoint = new InteractionTransactionCheckpoint();
        f.Reopen(checkpoint);
        await f.InitializeAsync();
        await FinishInitial(f);
        var request = Fresh(f.Request.SessionId);
        var execution = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.CopilotCandidate);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RetainConversationMessageAsync(request, new(1), 1, "fresh", static () => true, f.Token);
        var dispatched = await f.Store.BeginConversationExecutionAsync(request, execution, 1, static () => true, f.Token);
        var before = AuditText(f);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(f.Token);
        var admitted = true;
        checkpoint.Audit = (_, _) =>
        {
            if (failure is "audit") { throw new IOException("Synthetic evidence failure"); }
        };
        checkpoint.Commit = (connection, transaction) =>
        {
            if (failure is "cancel") { cancellation.Cancel(); }
            if (failure is "lost-admission") { admitted = false; }
            if (failure is "missing-binding")
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = "DELETE FROM conversation_recovery_state;";
                command.ExecuteNonQuery().Should().Be(1);
            }
        };
        var mark = () => f.Store.DisqualifyRecoveryAsync(execution, new(1), () => admitted, cancellation.Token).AsTask();
        if (failure is "cancel") { await mark.Should().ThrowAsync<OperationCanceledException>(); }
        else if (failure is "audit") { await mark.Should().ThrowAsync<IOException>(); }
        else { await mark.Should().ThrowAsync<InvalidOperationException>(); }
        AuditText(f).Should().Be(before);
        f.Count("conversation_recovery_state").Should().Be(1);
        (await f.Tasks.ReadTaskAsync(request.TaskId, f.Token)).Should().Be(dispatched.Task);
        f.Count("conversation_attempt_settlements").Should().Be(0);
    }

    [Theory]
    [InlineData(28)]
    [InlineData(29)]
    public async Task RecoveryMigrationPreservesTheProfileAndNeverInventsContinuationOrSettlement(int version)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        var session = f.Request.SessionId;
        var profile = await f.Store.ReadProviderProfile(session, f.Token);
        var pick = Fresh(session);
        using (HostActivity.BeginRoot(pick, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RecordControlIntentAsync(pick, f.Token);
            profile = await f.Store.CommitProviderProfile(pick, profile, new(ProviderService.Copilot), static () => true, f.Token);
        }
        var prompt = Fresh(session);
        var execution = new ModelTurnProvenance(new(Guid.NewGuid()), prompt, ModelProviderSelection.CopilotCandidate);
        using (HostActivity.BeginRoot(prompt, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainConversationMessageAsync(prompt, new(1), 1, "legacy unknown", static () => true, f.Token);
            await f.Store.BeginConversationExecutionAsync(prompt, execution, 1, static () => true, f.Token);
            await f.Store.CompleteConversationExecutionAsync(prompt,
                new(ModelTurnOutcome.Unknown, ModelTurnReason.ProviderOutcome, execution), static () => true, f.Token);
        }
        if (version == 28) { f.RestoreVersion28Schema(); }
        else { f.RestoreVersion29Schema(); }
        var audit = AuditText(f);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var target = await f.Store.ReadMetadataAsync(session, f.Token);
        var current = await f.Store.ReadProviderProfile(session, f.Token);
        current.Should().BeEquivalentTo(profile);
        (await f.Store.InspectContinuationAsync(new(target, Guid.NewGuid(), 0, 0), f.Token)).Should().BeNull();
        (await f.Store.HasExplicitLifecycleHoldAsync(target, f.Token)).Should().BeTrue();
        (await f.Store.ReadAttemptSettlementAsync(session, prompt.RequestId, f.Token)).Should().BeNull();
        (await f.Store.ReadConversationMessageAsync(session, prompt.RequestId, f.Token)).Outcome.Should().Be(ModelTurnOutcome.Unknown);
        f.Count("conversation_recovery_state").Should().Be(0);
        AuditText(f).Should().Be(audit);
    }

    [Fact]
    public async Task DistinctContinuationBindsItsExactRecoveredPeerAndDoesNotReleaseAnotherPendingRequest()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        var session = f.Request.SessionId;
        var target = await f.Store.ReadMetadataAsync(session, f.Token);
        var first = Fresh(session);
        var lost = new ModelTurnProvenance(new(Guid.NewGuid()), first, ModelProviderSelection.CopilotCandidate);
        using (HostActivity.BeginRoot(first, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainConversationMessageAsync(first, new(1), 1, "unconfirmed", static () => true, f.Token);
            await f.Store.BeginConversationExecutionAsync(first, lost, 1, static () => true, f.Token);
        }
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var recovered = (await new HostTaskCoordinator(f.Tasks).RecoverAsync(100, f.Token)).Single();
        var control = new ConversationDispatchControl(target, Guid.NewGuid(), 0, 0);
        var observed = await f.Store.InspectContinuationAsync(control, f.Token);
        observed.Should().NotBeNull();
        var next = Fresh(session);
        var execution = new ModelTurnProvenance(new(Guid.NewGuid()), next, ModelProviderSelection.CopilotCandidate);
        using (HostActivity.BeginRoot(next, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainIndependentMessageAsync(next, observed!, "different", true, static () => true, f.Token);
            var firstObservation = await f.Store.ReadTaskAsync(session, next.TaskId, f.Token);
            firstObservation!.CurrentSource.Should().BeTrue();
            await f.Store.BeginConversationExecutionAsync(next, execution, 1, static () => true, f.Token);
            (await f.Store.ReadTaskAsync(session, next.TaskId, f.Token))!.CurrentSource.Should().BeTrue();
            await f.Store.Invoking(store => store.RetainIndependentMessageAsync(next, observed!, "different", true,
                static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
        }
        (await f.Tasks.ReadTaskAsync(first.TaskId, f.Token)).Should().Be(recovered);
        (await f.Store.ReadAttemptSettlementAsync(session, first.RequestId, f.Token)).Should().BeNull();
        f.Count("conversation_retry_links").Should().Be(0);
        f.Mutate("DELETE FROM conversation_recovery_state WHERE json_array_length(payload,'$.Peers')>0;");
        f.Reopen();
        await f.Store.Invoking(store => store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();
    }

    [Theory]
    [InlineData(ModelTurnOutcome.Unknown)]
    [InlineData(ModelTurnOutcome.TimedOut)]
    public async Task UnsettledTurnCannotDispatchOrRetireTheExistingTail(ModelTurnOutcome outcome)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        var session = f.Request.SessionId;
        var target = await f.Store.ReadMetadataAsync(session, f.Token);
        var first = Fresh(session);
        var next = Fresh(session);
        var execution = new ModelTurnProvenance(new(Guid.NewGuid()), first, ModelProviderSelection.CopilotCandidate);
        using (HostActivity.BeginRoot(first, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainConversationMessageAsync(first, new(1), 1, "first", static () => true, f.Token);
            await f.Store.BeginConversationExecutionAsync(first, execution, 1, static () => true, f.Token);
        }
        ConversationSubmissionReceipt waiting;
        using (HostActivity.BeginRoot(next, HostActivityLayer.Application, HostOperation.Request))
        {
            waiting = await f.Store.RetainPendingConversationMessageAsync(next, new(1), 1, "queued",
                [first], static () => true, f.Token);
        }
        ConversationSubmissionReceipt closed;
        using (HostActivity.BeginRoot(first, HostActivityLayer.Application, HostOperation.Request))
        {
            closed = await f.Store.CompleteConversationExecutionAsync(first,
                new(outcome, outcome == ModelTurnOutcome.Unknown ? ModelTurnReason.ProviderOutcome : ModelTurnReason.DeadlineExceeded,
                    execution), static () => true, f.Token);
        }
        closed.Message.Outcome.Should().Be(outcome);
        closed.Task.State.Should().Be(HostTaskState.Unknown);
        (await f.Store.InspectContinuationAsync(new(target, Guid.NewGuid(), 0, 0), f.Token)).Should().BeNull();
        using (HostActivity.BeginRoot(next, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.Invoking(store => store.BeginConversationExecutionAsync(next,
                new(new(Guid.NewGuid()), next, ModelProviderSelection.CopilotCandidate), 1, static () => true, f.Token).AsTask())
                .Should().ThrowAsync<InvalidOperationException>();
        }
        var retry = Fresh(session);
        var path = await f.Store.ReadConversationPathAsync(session, f.Token);
        using (HostActivity.BeginRoot(retry, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.Invoking(store => store.RetainQueuedTimeoutRetryAsync(retry, target, path.Head,
                ConversationMessageReference.From(closed.Message), [ConversationMessageReference.From(waiting.Message)],
                static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
            await f.Store.Invoking(store => store.RetainConversationRetryAsync(retry, target, path.Head,
                ConversationMessageReference.From(closed.Message), static () => true, f.Token).AsTask())
                .Should().ThrowAsync<InvalidOperationException>();
        }
        (await f.Tasks.ReadTaskAsync(retry.TaskId, f.Token)).Should().BeNull();
        (await f.Tasks.ReadTaskAsync(next.TaskId, f.Token)).Should().Be(waiting.Task);
        (await f.Store.ReadConversationMessageAsync(session, next.RequestId, f.Token)).Should().Be(waiting.Message);
        f.Count("conversation_retry_links").Should().Be(0);
        f.Count("conversation_attempt_settlements").Should().Be(0);
    }
}
