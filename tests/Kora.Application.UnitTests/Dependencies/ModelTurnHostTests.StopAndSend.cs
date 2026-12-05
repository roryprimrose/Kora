using System.Text.Json;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task StopAndSendCancelsOnlyTheRunningTurnThenRunsAheadOfEarlierQueuedWorkWithoutHolding(RequestOrigin origin)
    {
        using var f = new Fixture(origin) { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var running = await service.SubmitQueuedAsync(target, "running", () => true, Token, origin: origin);
        var earlier = await service.SubmitQueuedAsync(target, "queued earlier", () => true, Token, origin: origin);
        var replacement = await service.SubmitQueuedAsync(target, "replacement", () => true, Token, origin: origin,
            mode: PromptSubmissionMode.StopAndSend);
        earlier.Stop.Should().Be(ConversationStopOutcome.NotRequested);
        replacement.Stop.Should().Be(ConversationStopOutcome.Stopped);
        replacement.Position.Should().Be(1);
        var waiting = (await service.ReadPendingConversationAsync(target, () => true, Token)).Turns
            .Where(item => item.Phase == ConversationPendingPhase.Pending).ToArray();
        waiting.Select(item => item.Submission).Should().Equal(replacement.Receipt, earlier.Receipt);
        waiting.Select(item => item.Position).Should().Equal(1, 2);
        f.Adapter.RunToken.IsCancellationRequested.Should().BeTrue();
        f.CancelAudit.Events.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("conversation.cancel-request", SecurityAuditOutcome.Requested), ("conversation.cancel-request", SecurityAuditOutcome.Succeeded));
        f.CancelAudit.Events.Should().OnlyContain(item => item.Initiator == (origin == RequestOrigin.ActivatedVoice
            ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser));
        var wires = new List<string>();
        f.Adapter.OnRun = () => wires.Add(JsonSerializer.Deserialize<JsonElement>(f.Adapter.Wire!).GetProperty("UserRequest").GetString()!);
        f.Adapter.Pending = null;
        provider.SetResult(LateAnswer());
        (await running.Completion).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
        (await replacement.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
        (await earlier.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
        wires.Should().Equal("replacement", "queued earlier");
        (await service.ReadPendingConversationAsync(target, () => true, Token)).Paused.Should().BeFalse();
    }

    [Fact]
    public async Task StopAndSendWithNothingRunningSendsImmediatelyWithoutCancellation()
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var submitted = await service.SubmitQueuedAsync(new(f.Session, null), "only", () => true, Token,
            mode: PromptSubmissionMode.StopAndSend);
        submitted.Stop.Should().Be(ConversationStopOutcome.NothingRunning);
        submitted.Position.Should().Be(0);
        (await submitted.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
        f.CancelAudit.Events.Should().BeEmpty();
        await service.Invoking(value => value.SubmitQueuedAsync(new(f.Session, null), "invalid", () => true, Token,
            mode: (PromptSubmissionMode)9)).Should().ThrowAsync<ArgumentOutOfRangeException>();
        await service.Invoking(value => value.SubmitAsync(new(f.Session, null), "question", () => true, Token,
            questionPresenter: (_, _, _, _, _, _) => throw new InvalidOperationException("never presented"),
            mode: PromptSubmissionMode.StopAndSend)).Should().ThrowAsync<InvalidOperationException>();
        f.Adapter.Calls.Should().Be(1);
    }

    [Fact]
    public async Task StopAndSendWaitsForTheDispatchedTurnToRegisterBeforeCancellingIt()
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var validation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var validating = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationAccepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resourcesReserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.RunningConversationChanged += status =>
        {
            if (status.Phase == ConversationExecutionPhase.Cancelling) { cancellationAccepted.TrySetResult(); }
        };
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var dispatched = false;
        var validations = 0;
        ConversationQueuedSubmission running;
        ConversationQueuedSubmission stopped;
        try
        {
            running = await service.SubmitQueuedAsync(target, "running", () => true, Token, validateSource: async token =>
            {
                if (!Volatile.Read(ref dispatched)) { return; }
                validating.TrySetResult();
                await validation.Task.WaitAsync(token);
                if (Interlocked.Increment(ref validations) == 2)
                {
                    resourcesReserved.TrySetResult();
                    await cancellationAccepted.Task.WaitAsync(token);
                }
            }, accepted: () => Volatile.Write(ref dispatched, true));
            await validating.Task.WaitAsync(Token);
            f.BeforeTaskRead = async () =>
            {
                if (HostActivity.Current?.Request is { } control
                    && control.TaskId == running.Receipt.Task.Request.TaskId
                    && control.RequestId != running.Receipt.Task.Request.RequestId)
                { await resourcesReserved.Task.WaitAsync(Token); }
            };
            var replacement = service.SubmitQueuedAsync(target, "replacement", () => true, Token, mode: PromptSubmissionMode.StopAndSend);
            await f.WaitForPendingAsync(target, service, 1);
            replacement.IsCompleted.Should().BeFalse("the dispatched turn has not registered a cancellable lease yet");
            f.CancelAudit.Events.Should().BeEmpty();
            validation.SetResult();
            stopped = await replacement;
            stopped.Stop.Should().Be(ConversationStopOutcome.Stopped);
        }
        finally
        {
            validation.TrySetResult();
            cancellationAccepted.TrySetResult();
            resourcesReserved.TrySetResult();
            f.Adapter.Pending = null;
            provider.TrySetResult(LateAnswer());
        }
        var cancelled = (await running.Completion).RequireReceipt();
        cancelled.Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
        cancelled.Task.State.Should().Be(HostTaskState.Cancelled);
        cancelled.Message.Execution.Should().BeNull();
        cancelled.Message.AssistantResponse.Should().BeNull();
        (await stopped.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
        f.ExecutionStarts.Should().Be(1, "only the replacement may dispatch after the registered intent was cancelled");
        f.Adapter.Calls.Should().Be(1);
        f.CancelAudit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
    }

    [Fact]
    public async Task StopAndSendUsesTheCommittedDispatchRevisionWhenItOverlapsExecutionCommit()
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var validation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var validating = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var dispatched = false;
        var replacementStarted = new TaskCompletionSource<Task<ConversationQueuedSubmission>>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.AfterExecutionStart = () =>
        {
            f.AfterExecutionStart = null;
            replacementStarted.SetResult(service.SubmitQueuedAsync(target, "replacement", () => true, Token, mode: PromptSubmissionMode.StopAndSend));
        };
        ConversationQueuedSubmission running;
        ConversationQueuedSubmission stopped;
        try
        {
            running = await service.SubmitQueuedAsync(target, "running", () => true, Token, validateSource: async token =>
            {
                if (!Volatile.Read(ref dispatched)) { return; }
                validating.TrySetResult();
                await validation.Task.WaitAsync(token);
            }, accepted: () => Volatile.Write(ref dispatched, true));
            await validating.Task.WaitAsync(Token);
            validation.SetResult();
            var replacement = await replacementStarted.Task.WaitAsync(Token);
            stopped = await replacement.WaitAsync(Token);
            stopped.Stop.Should().Be(ConversationStopOutcome.Stopped);
        }
        finally
        {
            validation.TrySetResult();
            f.Adapter.Pending = null;
            provider.TrySetResult(LateAnswer());
        }
        var cancelled = (await running.Completion).RequireReceipt();
        cancelled.Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
        cancelled.Task.State.Should().Be(HostTaskState.Unknown);
        cancelled.Message.AssistantResponse.Should().BeNull();
        (await stopped.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
        f.CancelAudit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitCancellationFollowsOnlyTheAdmittedLeaseAcrossDispatchCommit(bool revokeWhileWaiting)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var validation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var validating = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationStarted = new TaskCompletionSource<Task<ConversationExecutionStatus>>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        ConversationCancellationTarget? observedTarget = null;
        var cancellationAdmitted = true;
        var dispatched = false;
        async Task<ConversationExecutionStatus> CancelObservedAsync()
        {
            var observed = (await service.ReadRunningConversationAsync(target, () => true, Token))!;
            observed.Phase.Should().Be(ConversationExecutionPhase.Waiting);
            observedTarget = observed.Target;
            return await service.CancelRunningConversationAsync(observed.Target, () => cancellationAdmitted, Token);
        }
        f.AfterExecutionStart = () =>
        {
            cancellationStarted.SetResult(CancelObservedAsync());
            if (revokeWhileWaiting) { cancellationAdmitted = false; }
        };
        ConversationQueuedSubmission running;
        try
        {
            running = await service.SubmitQueuedAsync(target, "running", () => true, Token, validateSource: async token =>
            {
                if (!Volatile.Read(ref dispatched)) { return; }
                validating.TrySetResult();
                await validation.Task.WaitAsync(token);
            }, accepted: () => Volatile.Write(ref dispatched, true));
            await validating.Task.WaitAsync(Token);
            validation.SetResult();
            var cancellation = await cancellationStarted.Task.WaitAsync(Token);
            if (revokeWhileWaiting)
            {
                Func<Task> observe = async () => { await cancellation.WaitAsync(Token); };
                await observe.Should().ThrowAsync<InvalidOperationException>();
                f.CancelAudit.Events.Should().BeEmpty();
                f.Adapter.RunToken.IsCancellationRequested.Should().BeFalse();
            }
            else
            {
                var accepted = await cancellation.WaitAsync(Token);
                accepted.Phase.Should().Be(ConversationExecutionPhase.Cancelling);
                accepted.Target.Should().Be(observedTarget! with { TaskRevision = new(2) });
                await service.Invoking(value => value.CancelRunningConversationAsync(observedTarget!, () => true, Token))
                    .Should().ThrowAsync<InvalidOperationException>("an already stale observation cannot begin a new cancellation");
                f.CancelAudit.Events.Select(item => item.Outcome)
                    .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
            }
        }
        finally
        {
            validation.TrySetResult();
            provider.TrySetResult(LateAnswer());
        }
        var completed = (await running.Completion).RequireReceipt();
        completed.Task.State.Should().Be(revokeWhileWaiting ? HostTaskState.Succeeded : HostTaskState.Unknown);
        completed.Message.Outcome.Should().Be(revokeWhileWaiting ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.Cancelled);
        if (!revokeWhileWaiting) { completed.Message.AssistantResponse.Should().BeNull(); }
    }

    [Fact]
    public async Task StopAndSendReportsNothingRunningWhenTheEarlierTurnFinishedFirst()
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var running = await service.SubmitQueuedAsync(target, "running", () => true, Token);
        var replacement = await service.SubmitQueuedAsync(target, "replacement", () => true, Token, validateSource: async token =>
        {
            provider.TrySetResult(LateAnswer());
            await running.Completion.WaitAsync(token);
        }, mode: PromptSubmissionMode.StopAndSend);
        replacement.Stop.Should().Be(ConversationStopOutcome.NothingRunning);
        (await running.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
        (await replacement.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
        f.CancelAudit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task UnacceptedCancellationKeepsTheAcceptedPromptQueuedAndAFailedEarlierTurnStillHoldsDispatch()
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var running = await service.SubmitQueuedAsync(target, "running", () => true, Token);
        f.CancelAudit.FailAt = 0;
        var replacement = await service.SubmitQueuedAsync(target, "replacement", () => true, Token, mode: PromptSubmissionMode.StopAndSend);
        replacement.Stop.Should().Be(ConversationStopOutcome.NotStopped);
        replacement.Position.Should().Be(1);
        f.Adapter.RunToken.IsCancellationRequested.Should().BeFalse();
        f.CancelAudit.FailAt = null;
        f.Adapter.Pending = null;
        provider.SetResult(new(ModelTurnOutcome.Denied, ModelProviderSelection.OllamaCandidate));
        (await running.Completion).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Denied);
        var held = await service.ReadPendingConversationAsync(target, () => true, Token);
        held.Paused.Should().BeTrue("only an accepted Stop and send cancellation is exempt from the failure hold");
        replacement.Completion.IsCompleted.Should().BeFalse();
        await service.ResumePendingConversationAsync(target, held.Revision, () => true, Token);
        (await replacement.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
    }

    private sealed partial class Fixture
    {
        internal async Task WaitForPendingAsync(SessionWorkspaceEntry target,
            Kora.Application.Hosting.SessionConversationService service, int count)
        {
            var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Observe(ConversationPendingSnapshot snapshot)
            {
                if (snapshot.Turns.Count(item => item.Phase == ConversationPendingPhase.Pending) >= count) { changed.TrySetResult(); }
            }
            service.PendingConversationChanged += Observe;
            try
            {
                Observe(await service.ReadPendingConversationAsync(target, () => true, Token));
                await changed.Task.WaitAsync(Token);
            }
            finally { service.PendingConversationChanged -= Observe; }
        }
    }
}
