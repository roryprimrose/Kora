using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Conversation;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Fact]
    public async Task AnActuallyDispatchedProtectedToolCannotProduceANoConsequentialDispatchSettlement()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.ProviderSettings), Token)).Turn!;
        (await f.Host.ReserveConversationResourcesAsync(turn, static () => true, Token)).Should().Be(ModelTurnReason.None);
        f.Task = f.Task! with { Task = f.Task.Task.Next(HostTaskState.DispatchRecorded) };
        turn.TaskRevision = f.Task.Task.Revision;
        var invoked = false;
        f.Adapter.OnTool = async callback =>
        {
            await callback(Kora.Core.Tools.ProviderSettingsTools.Propose, "{}", Token);
            invoked = true;
        };
        await ((IModelTurnExecution)f.Host).RunAsync(turn, static () => true, Token);
        await using var resources = new ConversationAttemptResources(f.Host, turn);
        await resources.JoinAsync();
        var proof = resources.Proof();
        proof.Require(turn.Provenance, turn.SessionGeneration, turn.TaskRevision);
        proof.Effects.Should().Be(ConversationAttemptEffects.ConsequentialDispatchObserved);
        invoked.Should().BeTrue();
        f.ProfilePreferences.Writes.Should().Be(0);
        f.Adapter.Calls.Should().Be(1);
    }

    [Fact]
    public async Task CallerRetirementClosesToolIngressButNeverIssuesSettlementForTheHostsUnjoinedProvider()
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var cancellation = new CancellationTokenSource();
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        f.Adapter.OnRun = () => entered.TrySetResult();
        var admission = await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(), Token);
        var turn = admission.Turn!;
        (await f.Host.ReserveConversationResourcesAsync(turn, static () => true, Token)).Should().Be(ModelTurnReason.None);
        f.Task = f.Task! with { Task = f.Task.Task.Next(HostTaskState.DispatchRecorded) };
        turn.TaskRevision = f.Task.Task.Revision;
        var running = ((IModelTurnExecution)f.Host).RunAsync(turn, static () => true, cancellation.Token);
        await entered.Task.WaitAsync(Token);
        try
        {
            await cancellation.CancelAsync();
            (await running).Outcome.Should().Be(ModelTurnOutcome.Cancelled);
            var resources = new ConversationAttemptResources(f.Host, turn);
            resources.RetireWithoutSettlement();
            await resources.DisposeAsync();
            await resources.DisposeAsync();
            turn.EnterToolIo().Should().BeNull();
            f.Host.IsQuiescent.Should().BeFalse();
            resources.Invoking(value => value.Proof()).Should().Throw<InvalidOperationException>();
            provider.TrySetResult(new(ModelTurnOutcome.Succeeded, turn.Provenance.Selection, new("forbidden late response", null)));
            await f.Host.DisposeAsync();
            resources.Invoking(value => value.Proof()).Should().Throw<InvalidOperationException>();
            resources.Invoking(value => value.RetireWithoutSettlement()).Should().Throw<InvalidOperationException>();
        }
        finally
        {
            provider.TrySetResult(new(ModelTurnOutcome.Unknown, turn.Provenance.Selection));
            await running;
            await f.Host.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public async Task FailedOuterJoinDisposesEveryValidationLeaseWithoutIssuingSettlementProof(
        bool secondJoinFails, bool disposalFails, bool reserve)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var admission = await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(), Token);
        var turn = admission.Turn!;
        if (reserve) { (await f.Host.ReserveConversationResourcesAsync(turn, static () => true, Token)).Should().Be(ModelTurnReason.None); }
        var failed = new FailedAttemptBinding(failJoin: true, failDispose: disposalFails);
        var other = new FailedAttemptBinding(failJoin: secondJoinFails);
        var resources = new ConversationAttemptResources(f.Host, turn);
        resources.OwnBinding(failed);
        resources.OwnBinding(other);
        if (secondJoinFails || disposalFails)
        { await resources.Invoking(value => value.DisposeAsync().AsTask()).Should().ThrowAsync<AggregateException>(); }
        else { await resources.Invoking(value => value.DisposeAsync().AsTask()).Should().ThrowAsync<IOException>(); }
        failed.Disposed.Should().BeTrue();
        other.Disposed.Should().BeTrue();
        resources.Invoking(value => value.Proof()).Should().Throw<InvalidOperationException>();
        turn.EnterToolIo().Should().BeNull();
        f.Adapter.Calls.Should().Be(0);
        await f.DisposeQuarantinedHostAsync();
    }

    [Fact]
    public async Task AThrowingCancellationCallbackStillDrainsAcceptedWorkAndDisposesEveryOuterLeaseWithoutProof()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(), Token)).Turn!;
        var callback = turn.EnterToolIo()!;
        using var registration = turn.ToolIoToken.Register(static () => throw new IOException("Synthetic callback cancellation failure"));
        var binding = new FailedAttemptBinding(failJoin: false);
        var resources = new ConversationAttemptResources(f.Host, turn);
        resources.OwnBinding(binding);
        var closing = resources.DisposeAsync().AsTask();
        closing.IsCompleted.Should().BeFalse();
        callback.Dispose();
        callback.Dispose();
        var complete = () => closing;
        await complete.Should().ThrowAsync<AggregateException>();
        binding.Disposed.Should().BeTrue();
        turn.EnterToolIo().Should().BeNull();
        resources.Invoking(value => value.Proof()).Should().Throw<InvalidOperationException>();
        f.Adapter.Calls.Should().Be(0);
        await f.DisposeQuarantinedHostAsync();
    }

    [Fact]
    public async Task ForeignHostCannotQuarantineAnotherOwnersTurnOrItsValidationBindings()
    {
        using var f = new Fixture();
        using var root = f.Root();
        await using var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(), Token)).Turn!;
        await using var resources = new ConversationAttemptResources(f.Host, turn);
        f.PolicyHost.Invoking(host => host.QuarantineConversationBindings(turn, resources, new IOException("Synthetic foreign closure")))
            .Should().Throw<InvalidOperationException>();
        f.PolicyHost.IsQuiescent.Should().BeTrue();
        f.Host.IsQuiescent.Should().BeTrue();
        f.PolicyHost.HasJoinedConversationLease(turn).Should().BeFalse();
    }

    [Fact]
    public async Task AClosedCallbackBarrierWithoutAnIssuedResourceLeaseCannotSupplyPhysicalSettlementProof()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(), Token)).Turn!;
        await using var resources = new ConversationAttemptResources(f.Host, turn);
        await resources.JoinAsync();
        var proof = resources.Proof();
        proof.Invoking(value => value.Require(turn.Provenance, turn.SessionGeneration, turn.TaskRevision))
            .Should().Throw<InvalidOperationException>();
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task AllocatorJoinedEvidenceRejectsUnissuedAndLookalikeLeasesAndRequiresTheActualJoin()
    {
        using var f = new Fixture();
        using var root = f.Root();
        await using var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(), Token)).Turn!;
        var allocator = new RuntimeResourceAllocator(turn.Owner, f.Time, f, null);
        var lookalike = new RuntimeResourceAllocator.Lease
        {
            Turn = turn, Evidence = null,
            Budget = new(Kora.Core.Configuration.ConversationExecutionLimit.Default, 0, false),
        };
        allocator.HasJoined(lookalike).Should().BeFalse();
        var actual = (await allocator.AcquireAsync(turn, static () => true, Token))!;
        allocator.HasJoined(lookalike).Should().BeFalse();
        allocator.HasJoined(actual).Should().BeFalse();
        allocator.Join(actual, dispatched: false);
        allocator.HasJoined(actual).Should().BeTrue();
        await allocator.WaitForQuiescenceAsync(Token);
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task RetrySettlementWaitsForActualProviderAcceptedToolCallbackAndOuterBindingJoin()
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var cancellation = new CancellationTokenSource();
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var validationStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var validationRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var providerStarted = false;
        f.Adapter.Pending = provider.Task;
        f.Adapter.OnRun = () => providerStarted = true;
        var admitted = await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(toolMode: ModelToolMode.ReadOnly), Token);
        var turn = admitted.Turn!;
        (await f.Host.ReserveConversationResourcesAsync(turn, static () => true, Token)).Should().Be(ModelTurnReason.None);
        f.Task = f.Task! with { Task = f.Task.Task.Next(HostTaskState.DispatchRecorded) };
        turn.TaskRevision = f.Task.Task.Revision;
        IModelTurnExecution execution = f.Host;
        var running = execution.RunAsync(turn, static () => true, cancellation.Token, async _ =>
        {
            if (!providerStarted) { return; }
            validationStarted.TrySetResult();
            await validationRelease.Task;
        });
        var tool = f.Host.InvokeToolAsync(turn, ModelToolProtocol.GetTools(ModelToolMode.ReadOnly)[0].Id, "{}",
            CancellationToken.None, Token).AsTask();
        var binding = new JoinedRetryBinding();
        await using var resources = new ConversationAttemptResources(f.Host, turn);
        resources.OwnBinding(binding);
        try
        {
            await validationStarted.Task.WaitAsync(Token);
            await cancellation.CancelAsync();
            (await running).Outcome.Should().Be(ModelTurnOutcome.Cancelled);
            var join = resources.JoinAsync();
            join.IsCompleted.Should().BeFalse();
            resources.Invoking(owner => owner.Proof()).Should().Throw<InvalidOperationException>();
            provider.TrySetResult(new(ModelTurnOutcome.Succeeded, turn.Provenance.Selection, new("forbidden late response", null)));
            validationRelease.TrySetResult();
            try { await tool; }
            catch (OperationCanceledException) { }
            await binding.Started.Task.WaitAsync(Token);
            join.IsCompleted.Should().BeFalse("outer native/tool binding release is separate from the provider and callback");
            resources.Invoking(owner => owner.Proof()).Should().Throw<InvalidOperationException>();
            binding.Release.TrySetResult();
            await join;
            resources.Proof().Require(turn.Provenance, turn.SessionGeneration, turn.TaskRevision);
            f.Adapter.Calls.Should().Be(1);
        }
        finally
        {
            provider.TrySetResult(new(ModelTurnOutcome.Unknown, turn.Provenance.Selection));
            validationRelease.TrySetResult();
            binding.Release.TrySetResult();
            await running;
            try { await tool; }
            catch (OperationCanceledException) { }
        }
    }

    private sealed class JoinedRetryBinding : IConversationAttemptBinding
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async ValueTask JoinAsync()
        {
            Started.TrySetResult();
            await Release.Task;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FailedAttemptBinding(bool failJoin, bool failDispose = false) : IConversationAttemptBinding
    {
        internal bool Disposed { get; private set; }
        public ValueTask JoinAsync() => failJoin
            ? ValueTask.FromException(new IOException("The outer I/O join is unconfirmed."))
            : ValueTask.CompletedTask;
        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return failDispose ? ValueTask.FromException(new IOException("The validation lease disposal failed.")) : ValueTask.CompletedTask;
        }
    }
}
