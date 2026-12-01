using Avalonia.Controls;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public async Task NativeStopOfCurrentWaitingTurnSurvivesItsDispatchCommitAndRetainsNoLateAnswer()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new GateableConversationAdapter();
            var store = new HeldDispatchConversationStore(f.Store);
            await using var composed = new Composition(f, adapter: adapter, conversationStore: store);
            var model = composed.Model;
            var window = new SessionsWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "stop this exact waiting conversation";
                window.FindControl<Button>("SubmitConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var dispatched = await store.Committed.Task.WaitAsync(f.Token);
                await model.RefreshRunningConversationAsync();
                model.RunningConversationStatus.Should().Contain("Waiting");
                var cancel = window.FindControl<Button>("CancelRunningConversation")!;
                cancel.IsEnabled.Should().BeTrue();
                cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var stopping = window.ConversationCancellationOperation;
                stopping.IsCompleted.Should().BeFalse("the original dispatch commit still owns the lease transition");
                store.Release.SetResult();
                await stopping.WaitAsync(f.Token);
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate,
                    new("late forbidden answer", null)));
                await window.ConversationOperation.WaitAsync(f.Token);
                await WhenModelAsync(model, () => model.RunningConversationStatus.Contains("Terminal Cancelled", StringComparison.Ordinal));
                var request = dispatched.Message.Request;
                var stored = await f.Store.ReadConversationMessageAsync(request.SessionId, request.RequestId, f.Token);
                stored.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                stored.AssistantResponse.Should().BeNull();
                model.RunningConversationStatus.Should().Contain("resources joined");
                composed.Audit.Events.Where(value => string.Equals(value.ActionId, "conversation.cancel-request", StringComparison.Ordinal))
                    .Select(value => value.Outcome)
                    .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
            }
            finally
            {
                store.Release.TrySetResult();
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, ModelProviderSelection.OllamaCandidate));
                window.ClosePrivate();
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeExactRunningTaskCancellationShowsPendingJoinThenTruthfulTerminalWithoutLateAnswer(bool closePrivate)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new GateableConversationAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var window = new SessionsWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "original admitted conversation request";
                window.FindControl<Button>("SubmitConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var provenance = await adapter.Started.Task;
                await model.RefreshRunningConversationAsync();
                model.RunningConversationStatus.Should().Contain("Running").And.Contain(provenance.Request.TaskId.Value.ToString("D"));
                model.RunningConversationStatus.Should().Contain("configured maximum 2").And.Contain("qualified ceiling 1")
                    .And.Contain("effective ceiling 1").And.Contain("not a promise");
                var cancel = window.FindControl<Button>("CancelRunningConversation")!;
                cancel.IsEnabled.Should().BeTrue();
                cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.ConversationCancellationOperation;
                model.RunningConversationStatus.Should().Contain("Cancelling").And.Contain("waiting for owned resources");
                window.ConversationOperation.IsCompleted.Should().BeFalse();
                model.CanCancelRunningConversation.Should().BeFalse();
                model.ConversationMessages.Should().ContainSingle().Which.Outcome.Should().BeNull(
                    "accepted original intent is visible, but neither success nor terminal cancellation precedes the physical join");
                composed.Audit.Events.Count(value => string.Equals(value.ActionId, "conversation.cancel-request", StringComparison.Ordinal)).Should().Be(2);
                Task? physicalJoin = null;
                if (closePrivate)
                {
                    window.ClosePrivate();
                    model.RunningConversationStatus.Should().Contain("cleared");
                    physicalJoin = composed.Conversation.DisposeAsync().AsTask();
                    physicalJoin.IsCompleted.Should().BeFalse("retiring UI observation cannot release the host-owned physical worker");
                }
                adapter.Release.SetResult(new(ModelTurnOutcome.Succeeded, provenance.Selection, new("late forbidden answer", null)));
                await window.ConversationOperation;
                if (physicalJoin is not null) { await physicalJoin; }
                var stored = await f.Store.ReadConversationMessageAsync(provenance.Request.SessionId, provenance.Request.RequestId, f.Token);
                stored.AssistantResponse.Should().BeNull();
                if (closePrivate)
                {
                    model.ConversationMessages.Should().BeEmpty();
                    model.RunningConversationStatus.Should().Contain("cleared");
                    model.CanCancelRunningConversation.Should().BeFalse();
                }
                else
                {
                    await WhenModelAsync(model, () => model.RunningConversationStatus.Contains("Terminal Cancelled", StringComparison.Ordinal)
                        && model.RunningConversationStatus.Contains(provenance.Request.TaskId.Value.ToString("D"), StringComparison.Ordinal));
                    stored.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                    model.ConversationMessages.Single().Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                    model.RunningConversationStatus.Should().Contain("Terminal Cancelled").And.Contain("resources joined");
                    model.ConversationStatus.Should().Contain("No assistant answer retained");
                    model.ComposerBody.Should().BeEmpty();
                }
            }
            finally
            {
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, ModelProviderSelection.OllamaCandidate));
                window.ClosePrivate();
            }
        });
    }

    private sealed class HeldDispatchConversationStore(ISessionConversationStore inner) : ISessionConversationStore
    {
        internal TaskCompletionSource<ConversationSubmissionReceipt> Committed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<ConversationSubmissionReceipt> BeginConversationExecutionAsync(HostRequest request,
            ModelTurnProvenance provenance, long metadataRevision, Func<bool> admitted, CancellationToken token)
        {
            var committed = await inner.BeginConversationExecutionAsync(request, provenance, metadataRevision, admitted, token);
            Committed.SetResult(committed);
            await Release.Task.WaitAsync(token);
            return committed;
        }

        public ValueTask<HostTaskRecord> RecordConversationCredentialRejectionAsync(HostRequest request,
            HostRevision generation, Func<bool> admitted, CancellationToken token) =>
            inner.RecordConversationCredentialRejectionAsync(request, generation, admitted, token);
        public ValueTask<ConversationDraftSnapshot> ReadConversationDraftAsync(HostId<SessionIdentity> session, CancellationToken token) =>
            inner.ReadConversationDraftAsync(session, token);
        public ValueTask<ConversationDraftSnapshot> CommitConversationDraftAsync(HostRequest control,
            ConversationDraftSnapshot expected, string? body, Func<bool> admitted, CancellationToken token) =>
            inner.CommitConversationDraftAsync(control, expected, body, admitted, token);
        public ValueTask<ConversationSubmissionReceipt> RetainConversationMessageAsync(HostRequest request,
            HostRevision generation, long expectedMetadataRevision, string body, Func<bool> admitted, CancellationToken token) =>
            inner.RetainConversationMessageAsync(request, generation, expectedMetadataRevision, body, admitted, token);
        public ValueTask<ConversationSubmissionReceipt> RetainPendingConversationMessageAsync(HostRequest request,
            HostRevision generation, long expectedMetadataRevision, string body, IReadOnlyList<HostRequest> predecessors,
            Func<bool> admitted, CancellationToken token) =>
            inner.RetainPendingConversationMessageAsync(request, generation, expectedMetadataRevision, body, predecessors, admitted, token);
        public ValueTask<ConversationSubmissionReceipt> RetainOrdinaryPendingConversationAsync(HostRequest request,
            HostRevision generation, long expectedMetadataRevision, string body, IReadOnlyList<HostRequest> predecessors,
            ExpiredOrdinaryRequestSource? original, Func<bool> admitted, CancellationToken token) =>
            inner.RetainOrdinaryPendingConversationAsync(request, generation, expectedMetadataRevision, body, predecessors, original, admitted, token);
        public ValueTask<ConversationSubmissionReceipt> RetainPermissionBoundConversationAsync(HostRequest request,
            HostRevision generation, long expectedMetadataRevision, string body, IReadOnlyList<HostRequest> predecessors,
            SessionPermissionPolicy expected, AutomaticApprovalAudit approval, Func<bool> admitted, CancellationToken token) =>
            inner.RetainPermissionBoundConversationAsync(request, generation, expectedMetadataRevision, body, predecessors, expected, approval, admitted, token);
        public ValueTask<ConversationSubmissionReceipt> CompleteConversationSubmissionAsync(HostRequest request,
            ModelTurnOutcome outcome, ModelTurnReason reason, Func<bool> admitted, CancellationToken token) =>
            inner.CompleteConversationSubmissionAsync(request, outcome, reason, admitted, token);
        public ValueTask<ConversationSubmissionReceipt> CompleteConversationExecutionAsync(HostRequest request,
            ModelTurnResult result, Func<bool> admitted, CancellationToken token) =>
            inner.CompleteConversationExecutionAsync(request, result, admitted, token);
        public ValueTask<ConversationPage> ReadConversationPageAsync(HostId<SessionIdentity> session,
            ConversationCursor? cursor, int limit, CancellationToken token) =>
            inner.ReadConversationPageAsync(session, cursor, limit, token);
        public ValueTask<ConversationMessage> ReadConversationMessageAsync(HostId<SessionIdentity> session,
            HostId<RequestIdentity> request, CancellationToken token) =>
            inner.ReadConversationMessageAsync(session, request, token);
    }

    private sealed class GateableConversationAdapter : IModelTurnAdapter
    {
        internal TaskCompletionSource<ModelTurnProvenance> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<ModelProviderReply> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken token)
        {
            Started.SetResult(provenance);
            return Release.Task;
        }
    }
}
