using System.Text.Json;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Core.Conversation;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Commands;
using Kora.Core.Interaction;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData("normal")]
    [InlineData("queued")]
    [InlineData("revoked")]
    public Task NativeMarkDoneStopsOnlyItsRunningAnswerAndWaitsForJoin(string scenario) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new NativeRetryAdapter { HoldFirst = true, TimeoutSecond = false };
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            Task? submission = null;
            Task? done = null;
            try
            {
                await model.RefreshAsync();
                var target = model.Sessions.Single();
                await model.SelectAsync(target);
                model.ComposerBody = "first";
                submission = model.SubmitConversationAsync();
                var turn = await adapter.Started.Task.WaitAsync(f.Token);
                await WhenModelAsync(model, () => model.CanCompose && !model.ComposerDirty);
                if (scenario is "queued")
                {
                    model.ComposerBody = "keep this queued";
                    await model.SubmitConversationAsync(PromptSubmissionMode.Queue);
                }
                model.ComposerBody = "unsent draft";
                window.Chat.FindControl<Button>("ChatMarkSessionDone")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                done = window.Chat.Operation;
                await Task.WhenAny(adapter.CancellationObserved.Task, done).WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                adapter.CancellationObserved.Task.IsCompleted.Should().BeTrue(model.Status);
                done.IsCompleted.Should().BeFalse();
                (await f.Store.ReadMetadataAsync(turn.Request.SessionId, f.Token)).Should().Be(target);
                await composed.Conversation.Invoking(s => s.SubmitQueuedAsync(target, "no new work", static () => true, f.Token))
                    .Should().ThrowAsync<InvalidOperationException>();
                if (scenario is "revoked") { composed.Access.ControlRevision++; }
                adapter.Release.SetResult(new(ModelTurnOutcome.Succeeded, turn.Selection, new("ignored answer", null)));
                await Task.WhenAll(submission, done).WaitAsync(f.Token);
                var actual = await f.Store.ReadMetadataAsync(turn.Request.SessionId, f.Token);
                actual.Authority.IsActive.Should().Be(scenario is "revoked", model.Status);
                var message = await f.Store.ReadConversationMessageAsync(turn.Request.SessionId, turn.Request.RequestId, f.Token);
                message.AssistantResponse.Should().BeNull();
                adapter.Calls.Should().Be(1);
                composed.Audit.Events.Where(a => string.Equals(a.ActionId, "conversation.cancel-request", StringComparison.Ordinal)).Select(a => a.Outcome)
                    .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
                if (scenario is "revoked") { return; }
                message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                if (scenario is "queued")
                {
                    var waiting = model.ConversationMessages.Single(item => item.Request != turn.Request);
                    waiting.Body.Should().Be("keep this queued");
                    waiting.Execution.Should().BeNull();
                    waiting.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                    (await f.Tasks.ReadTaskAsync(waiting.Request.TaskId, f.Token))!.State.Should().Be(HostTaskState.Cancelled);
                    composed.Audit.Events.Where(a => a.ActionId is "conversation.pending-cancel").Select(a => a.Outcome)
                        .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
                }
                model.IsDoneConversation.Should().BeTrue(model.Status);
                model.ComposerBody.Should().BeEmpty();
                window.Chat.FindControl<Button>("ResumeDoneConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.Chat.Operation.WaitAsync(f.Token);
                model.ComposerBody.Should().Be("unsent draft");
                model.ConversationMessages.Should().OnlyContain(item => item.Outcome == ModelTurnOutcome.Cancelled);
                (await composed.Conversation.ReadPendingConversationAsync(model.SelectedSessionRecord!, static () => true, f.Token))
                    .Turns.Should().BeEmpty();
                adapter.Calls.Should().Be(1);
            }
            finally
            {
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, ModelProviderSelection.OllamaCandidate));
                if (submission is not null) { await submission; }
                if (done is not null) { await done; }
                window.Close();
                model.Close();
            }
        });

    [Fact]
    public Task StaleNativeDoneCannotStopAnotherSessionOrTheNextRunningTurn() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new PendingTurnAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                var other = await composed.Workspace.CreateAsync(new("Other"), RequestOrigin.LocalUi, f.Token);
                await model.RefreshAsync();
                var target = model.Sessions.Single(item => item.Authority.SessionId == f.Request.SessionId);
                await model.SelectAsync(target);
                var first = await composed.Conversation.SubmitQueuedAsync(target, "first", static () => true, f.Token);
                var firstTurn = await adapter.NextAsync();
                var stale = model.CaptureMarkDoneTarget(target);
                stale.Should().NotBeNull();
                firstTurn.Release();
                (await first.Completion.WaitAsync(f.Token)).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
                var next = await composed.Conversation.SubmitQueuedAsync(target, "next", static () => true, f.Token);
                var nextTurn = await adapter.NextAsync();
                await model.ChangeNativeLifecycleAsync(target, false, static () => true, stale);
                model.Status.Should().Contain("Couldn't mark this session done");
                await model.ChangeNativeLifecycleAsync(other, false, static () => true, model.CaptureMarkDoneTarget(target));
                model.Status.Should().Contain("Couldn't mark this session done");
                composed.Audit.Events.Should().NotContain(e => string.Equals(e.ActionId, "conversation.cancel-request", StringComparison.Ordinal));
                (await f.Store.ReadMetadataAsync(target.Authority.SessionId, f.Token)).Should().Be(target);
                (await f.Store.ReadMetadataAsync(other.Authority.SessionId, f.Token)).Should().Be(other);
                nextTurn.Release();
                (await next.Completion.WaitAsync(f.Token)).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
            }
            finally { adapter.ReleaseAll(); window.Close(); model.Close(); }
        });

    [Fact]
    public Task NativeDoneCancelsOnlyTheExactWaitingSetAndRestoreNeverSendsIt() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new NativeRetryAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                var target = model.Sessions.Single();
                await model.SelectAsync(target);
                var pending = await composed.Conversation.ReadPendingConversationAsync(target, static () => true, f.Token);
                await composed.Conversation.SetManualDispatchHoldAsync(pending.DispatchControl!,
                    ConversationDispatchHoldReason.OriginalUser, static () => true, f.Token);
                var first = await composed.Conversation.SubmitQueuedAsync(target, "first waiting", static () => true, f.Token);
                var stale = model.CaptureMarkDoneTarget(target);
                var second = await composed.Conversation.SubmitQueuedAsync(target, "second waiting", static () => true, f.Token);
                model.ComposerBody = "keep private";
                await model.ChangeNativeLifecycleAsync(target, false, static () => true, stale);
                model.Status.Should().Contain("Couldn't mark this session done");
                first.Completion.IsCompleted.Should().BeFalse();
                second.Completion.IsCompleted.Should().BeFalse();
                composed.Audit.Events.Should().NotContain(e => string.Equals(e.ActionId, "conversation.pending-cancel", StringComparison.Ordinal));
                window.Chat.FindControl<Button>("ChatMarkSessionDone")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.Chat.Operation.WaitAsync(f.Token);
                model.IsDoneConversation.Should().BeTrue(model.Status);
                model.ComposerBody.Should().BeEmpty();
                foreach (var item in new[] { first, second })
                {
                    var receipt = (await item.Completion.WaitAsync(f.Token)).RequireReceipt();
                    receipt.Message.Execution.Should().BeNull();
                    receipt.Message.Body.Should().Be(item.Receipt.Message.Body);
                    receipt.Task.State.Should().Be(HostTaskState.Cancelled);
                }
                window.Chat.FindControl<Button>("ResumeDoneConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.Chat.Operation.WaitAsync(f.Token);
                model.ComposerBody.Should().Be("keep private");
                model.ConversationMessages.Select(item => item.Body).Should().Equal("first waiting", "second waiting");
                model.ConversationMessages.Should().OnlyContain(item => item.Outcome == ModelTurnOutcome.Cancelled);
                adapter.Calls.Should().Be(0);
            }
            finally { window.Close(); model.Close(); }
        });

    [Theory]
    [InlineData("unconfirmed")]
    [InlineData("invocation")]
    public async Task ReopeningDoesNotSettleUnconfirmedDispatchOrToolAuthority(string fault)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var session = f.Request.SessionId;
        var target = await f.Store.ReadMetadataAsync(session, f.Token);
        var request = WindowsSqliteConversationTests.Fresh(session);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.CopilotCandidate);
        using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainConversationMessageAsync(request, new(1), 1, "unresolved", static () => true, f.Token);
            await f.Store.BeginConversationExecutionAsync(request, provenance, 1, static () => true, f.Token);
            if (fault is "invocation")
            {
                var child = new HostRequest(request.RequestId, session, request.TaskId, request.Origin, new(Guid.NewGuid()));
                using (HostActivity.BeginRoot(child, HostActivityLayer.Application, HostOperation.Request))
                { await f.Store.PublishTrustedSnapshotAsync(child, f.Policy, null, 0, f.Token); }
            }
            await f.Store.CompleteConversationExecutionAsync(request,
                new(fault is "invocation" ? ModelTurnOutcome.TimedOut : ModelTurnOutcome.Unknown,
                    ModelTurnReason.ProviderOutcome, provenance), static () => true, f.Token);
        }
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.HasExplicitLifecycleHoldAsync(target, f.Token)).Should().BeTrue();
        await f.Store.Invoking(store => store.PreviewDispositionAsync(session, new(1), 1, f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        (await f.Store.ReadMetadataAsync(session, f.Token)).Should().Be(target);
        (await f.Tasks.ReadTaskAsync(request.TaskId, f.Token))!.State.Should().Be(HostTaskState.Unknown);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public Task ReopenedHistoricalTurnDoesNotPreventNativeSessionManagement(bool deleteActive, bool recovered) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var session = f.Request.SessionId;
            var target = await f.Store.ReadMetadataAsync(session, f.Token);
            var command = await RetainContentCommand(WindowsSqliteSessionWorkspaceTests.Service(f, new()), target,
                "What can you do?", "Built-in commands are ready.", "I can run built-in commands.", f.Token);
            const string prompt = "What is the time in Melbourne?";
            const string draft = "Private unsent text\n\n| test | here |\n| - | - |\n| here | there |";
            var request = WindowsSqliteConversationTests.Fresh(session);
            var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.CopilotCandidate);
            using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
            {
                await f.Store.RetainConversationMessageAsync(request, target.Authority.Generation, 1, prompt, static () => true, f.Token);
                await f.Store.BeginConversationExecutionAsync(request, provenance, 1, static () => true, f.Token);
                if (deleteActive && !recovered)
                {
                    await f.Store.PublishTrustedSnapshotAsync(request, f.Policy, null, 0, f.Token);
                    var spec = LocalModelQuestionPolicy.CreateSpec(new("Choose format", ["Compact", "Detailed"]));
                    await f.Questions.CreateAsync(request, spec, f.Time.Now.AddMinutes(5), f.Token);
                }
                if (!recovered)
                {
                    await f.Store.CompleteConversationExecutionAsync(request,
                        new(ModelTurnOutcome.TimedOut, ModelTurnReason.DeadlineExceeded, provenance), static () => true, f.Token);
                }
            }
            if (recovered)
            {
                await WindowsSqliteConversationTests.Save(f, await f.Store.ReadConversationDraftAsync(session, f.Token), draft);
                f.Reopen();
                await f.Store.InitializeAsync(f.Token);
                (await new HostTaskCoordinator(f.Tasks).RecoverAsync(100, f.Token)).Single().State.Should().Be(HostTaskState.Unknown);
                WindowsSqliteConversationTests.AuditText(f).Should().Contain("conversation.recovery").And.NotContain("conversation.answer");
            }
            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            var adapter = new NativeRetryAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            model.SessionFilter = Kora.Core.Storage.SessionListFilter.All;
            var window = new ChatTestWindow(model);
            window.Show();
            WorkSessionAuthorization? replacement = null;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                if (recovered)
                {
                    model.ComposerBody.Should().Be(draft);
                    model.NeedsConversationWorkCheck.Should().BeFalse();
                    adapter.Calls.Should().Be(0);
                }
                else { model.ComposerBody = draft; }
                window.UpdateLayout();
                var original = model.ConversationMessages.Single();
                original.Outcome.Should().Be(recovered ? ModelTurnOutcome.Unknown : ModelTurnOutcome.TimedOut);
                original.AssistantResponse.Should().BeNull();
                model.KoraEntries.Should().ContainSingle().Which.Should().Be(command);
                if (!deleteActive)
                {
                    window.GetVisualDescendants().OfType<Button>().Should()
                        .NotContain(button => button.Name == "ShowClarificationExchange" && button.IsEffectivelyVisible);
                    await Click("ChatMarkSessionDone");
                    model.IsDoneConversation.Should().BeTrue(model.Status);
                    model.ComposerBody.Should().BeEmpty();
                    await Click("ResumeDoneConversation");
                    model.ComposerBody.Should().Be(draft, model.Status);
                    if (recovered)
                    {
                        adapter.Calls.Should().Be(0);
                        model.ConversationMessages.Should().ContainSingle().Which.Should().Be(original);
                        (await f.Store.ReadConversationDraftAsync(session, f.Token)).Draft.Body.Should().Be(draft);
                    }
                    await Click("ChatMarkSessionDone");
                    model.IsDoneConversation.Should().BeTrue(model.Status);
                    model.ConversationMessages.Should().ContainSingle().Which.Should().Be(original);
                    model.KoraEntries.Should().ContainSingle().Which.Should().Be(command);
                }
                await Click("ChatDeleteSession");
                model.HasSessionDeleteReview.Should().BeTrue(model.Status);
                await Click("CancelSessionDelete");
                (await f.Store.ReadConversationMessageAsync(session, request.RequestId, f.Token)).Should().Be(original);
                if (deleteActive)
                {
                    model.ComposerBody.Should().Be(draft);
                    if (!recovered)
                    { (await f.Store.ReadQuestionsAsync(session, f.Token)).Single().Status.Should().Be(QuestionStatus.Pending); }
                }
                (await f.Store.ReadRetentionObservationAsync(session, f.Token)).WorkHoldObserved.Should().BeTrue();
                f.Count("conversation_attempt_settlements").Should().Be(0);
                await Click("ChatDeleteSession");
                await Click("ConfirmSessionDelete");
                (await f.Store.ReadHistoryAsync(session, null, 25, f.Token)).Disposed.Should().BeTrue(model.Status);
                if (deleteActive)
                {
                    AssertBlankReplacement(model, session);
                    replacement = model.SelectedSessionRecord!.Authority;
                }
                (await f.Tasks.ReadTaskAsync(request.TaskId, f.Token))!.State.Should().Be(HostTaskState.Unknown);
                f.Count("scoped_grants").Should().Be(0);
                adapter.Calls.Should().Be(0);
            }
            finally { window.Close(); model.Close(); }
            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            var remaining = (await f.Store.ReadSessionsAsync(null, 25, f.Token)).Records;
            if (deleteActive) { remaining.Should().ContainSingle().Which.Should().Be(replacement); }
            else { remaining.Should().BeEmpty(); }
            (await new HostTaskCoordinator(f.Tasks).RecoverAsync(100, f.Token)).Should().BeEmpty();
            (await f.Tasks.ReadTaskAsync(request.TaskId, f.Token))!.State.Should().Be(HostTaskState.Unknown);
            f.Count("conversation_messages").Should().Be(0);
            f.Count("conversation_drafts").Should().Be(0);
            if (recovered)
            { WindowsSqliteConversationTests.AuditText(f).Should().Contain("conversation.recovery").And.NotContain("conversation.answer"); }

            async Task Click(string name)
            {
                var button = name is "ConfirmSessionDelete" or "CancelSessionDelete"
                    ? window.Chat.FindControl<SessionDeleteQuestion>("DeleteQuestion")!.FindControl<Button>(name)!
                    : window.Chat.FindControl<Button>(name)!;
                button.IsEnabled.Should().BeTrue(model.Status);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.Chat.Operation.WaitAsync(f.Token);
                await model.ListReloadOperation.WaitAsync(f.Token);
                await window.Chat.AutomaticSelection.WaitAsync(f.Token);
                window.UpdateLayout();
            }
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OrdinaryOnDeviceSendContinuesWithoutRetryAndShowsContextLeftOut(bool inputLimit)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new NativeRetryAdapter { TimeoutSecond = false, UnavailableSecond = !inputLimit };
            await using var composed = new Composition(f, adapter: adapter);
            var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
            var earlier = inputLimit ? 10 : 2;
            for (var index = 0; index < earlier; index++)
            { await composed.Conversation.SubmitAsync(target, "Earlier question " + index, static () => true, f.Token); }
            if (!inputLimit)
            {
                var pending = await composed.Conversation.ReadPendingConversationAsync(target, static () => true, f.Token);
                pending.Paused.Should().BeTrue();
                await composed.Conversation.ResumePendingConversationAsync(target, pending.Revision, static () => true, f.Token);
            }
            await composed.Model.RefreshAsync();
            await composed.Model.SelectAsync(composed.Model.Sessions.Single());
            composed.Model.ComposerBody = "Continue only when I send this";
            await composed.Model.ReadConversationAsync();
            composed.Model.CanSubmitConversation.Should().BeTrue("the next send is admitted: " + composed.Model.ConversationStatus);
            adapter.Calls.Should().Be(earlier);
            composed.Model.ComposerBody.Should().Be("Continue only when I send this");
            await composed.Model.SubmitConversationAsync();
            adapter.Calls.Should().Be(earlier + 1, "the native submission status is: " + composed.Model.ConversationStatus);
            adapter.Inputs[^1].Should().Contain("Earlier question " + (earlier - 1))
                .And.Contain("Continue only when I send this");
            composed.Model.ConversationStatus.Should().Contain("Some earlier context was left out")
                .And.Contain("Review earlier messages for a follow-up");
            composed.Model.ShowsConversationStatus.Should().BeTrue();
            composed.Model.ConversationStatus.Should().Contain(inputLimit ? "0 unavailable messages" : "1 unavailable messages");
            composed.Model.ComposerBody.Should().BeEmpty();
            f.Count("conversation_retry_links").Should().Be(0);
            f.Count("conversation_messages").Should().Be(earlier + 1);
            composed.Model.Close();
        });
    }

    [Fact]
    public async Task NativeDeadlineWaitsForPhysicalProviderSettlementBeforeAFreshRetryCanRun()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        f.Time.UseFrozenTimers = true;
        TimerCallback? deadline = null;
        object? deadlineState = null;
        f.Time.OnTimerCreated = (callback, state, due) =>
        {
            if (due != ModelToolProtocol.Deadline) { return; }
            deadline = callback;
            deadlineState = state;
        };
        var adapter = new NativeRetryAdapter { HoldFirst = true, TimeoutSecond = false };
        await using var composed = new Composition(f, adapter: new QuestionCapableRetryAdapter(adapter));
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var request = WindowsSqliteConversationTests.Fresh(target.Authority.SessionId);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var retrying = composed.Conversation.SubmitAsync(target, "original prompt", static () => true, f.Token,
            questionPresenter: (_, _, _, _, _, _) => throw new InvalidOperationException("This turn must not invent a clarification."));
        var execution = await adapter.Started.Task.WaitAsync(f.Token);
        try
        {
            deadline.Should().NotBeNull();
            deadline!(deadlineState);
            await adapter.CancellationObserved.Task.WaitAsync(f.Token);
            retrying.IsCompleted.Should().BeFalse();
            composed.Turns.IsQuiescent.Should().BeFalse();
            (await f.Store.ReadAttemptSettlementAsync(target.Authority.SessionId, execution.Request.RequestId, f.Token))
                .Should().BeNull();
            await composed.Workspace.Invoking(service => service.ChangeLifecycleAsync(target.Authority.SessionId,
                target.Authority.Generation, false, RequestOrigin.LocalUi, f.Token)).Should().ThrowAsync<InvalidOperationException>();
            (await f.Store.ReadMetadataAsync(target.Authority.SessionId, f.Token)).Should().Be(target);
            var running = await f.Store.ReadConversationMessageAsync(target.Authority.SessionId, execution.Request.RequestId, f.Token);
            await composed.Conversation.Invoking(value => value.ReviewNativeRetryAsync(target, running, static () => true, f.Token))
                .Should().ThrowAsync<InvalidOperationException>();
            adapter.Calls.Should().Be(1);
            adapter.Release.TrySetResult(new(ModelTurnOutcome.Succeeded, execution.Selection, new("forbidden late response", null)));
            var timedOut = await retrying;
            timedOut.Message.Outcome.Should().Be(ModelTurnOutcome.TimedOut);
            timedOut.Message.Reason.Should().Be(ModelTurnReason.DeadlineExceeded);
            timedOut.Message.AssistantResponse.Should().BeNull();
            (await f.Store.ReadAttemptSettlementAsync(target.Authority.SessionId, execution.Request.RequestId, f.Token))!
                .Effects.Should().Be(ConversationAttemptEffects.NoConsequentialDispatch);
            var next = await composed.Conversation.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, f.Token);
            (await composed.Conversation.ConfirmNativeRetryAsync(next, f.Token)).Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            adapter.Calls.Should().Be(2);
            (await f.Store.ReadConversationMessageAsync(target.Authority.SessionId, execution.Request.RequestId, f.Token))
                .Should().Be(timedOut.Message);
        }
        finally
        {
            adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, execution.Selection));
            await retrying;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task JoinedTimeoutAllowsExplicitLifecycleAndDeletionReviewAcrossRestartWithoutRetry(bool native)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var session = f.Request.SessionId;
        var adapter = new NativeRetryAdapter();
        ConversationMessage original;
        await using (var first = new Composition(f, adapter: adapter))
        {
            var model = first.Model;
            await model.RefreshAsync();
            var target = model.Sessions.Single();
            await model.SelectAsync(target);
            model.ComposerBody = "context";
            await model.SubmitConversationAsync();
            model.ComposerBody = "timeout without retry";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            original = model.ConversationMessages.Single(message => message.Outcome == ModelTurnOutcome.TimedOut);
            original.ExpectedTaskState.Should().Be(HostTaskState.Unknown);
            (await f.Store.ReadAttemptSettlementAsync(session, original.Request.RequestId, f.Token))!
                .Effects.Should().Be(ConversationAttemptEffects.NoConsequentialDispatch);
            (await f.Store.ReadRetentionObservationAsync(session, f.Token)).WorkHoldObserved.Should().BeTrue();
            await f.Store.Invoking(store => store.ReviewRetentionApplyAsync(session, f.Token).AsTask())
                .Should().ThrowAsync<InvalidOperationException>();
            (await f.Store.PreviewDispositionAsync(session, target.Authority.Generation,
                target.Metadata!.Revision.Value, f.Token)).Session.Should().Be(target);
            if (native)
            {
                model.ComposerBody = "  private unsent text  ";
                await model.ChangeNativeLifecycleAsync(target, false, static () => true);
                model.IsDoneConversation.Should().BeTrue(model.Status);
                model.CanCompose.Should().BeFalse();
                model.ComposerBody.Should().BeEmpty();
                (await model.SaveUnsentForCloseAsync()).Should().BeTrue();
            }
            else
            {
                await first.Workspace.ExecuteCommandAsync(new(SessionCommandOperation.Done, session.Value,
                    target.Authority.Generation.Value), RequestOrigin.LocalUi, static () => true, f.Token);
            }
            model.Close();
            await model.JoinStoreWorkAsync();
        }

        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var done = await f.Store.ReadMetadataAsync(session, f.Token);
        done.Authority.IsActive.Should().BeFalse();
        done.Authority.Generation.Value.Should().Be(original.Generation.Value + 1);
        (await f.Store.PreviewDispositionAsync(session, done.Authority.Generation,
            done.Metadata!.Revision.Value, f.Token)).Session.Should().Be(done);
        await using var second = new Composition(f, adapter: adapter);
        if (native)
        {
            var model = second.Model;
            model.SessionFilter = Kora.Core.Storage.SessionListFilter.All;
            await model.RefreshAsync();
            await model.SelectAsync(done);
            await model.ReadConversationAsync();
            model.ComposerBody.Should().BeEmpty();
            await model.ChangeNativeLifecycleAsync(done, true, static () => true);
            model.CanCompose.Should().BeTrue(model.Status);
            model.ComposerBody.Should().Be("  private unsent text  ");
        }
        else
        {
            await second.Workspace.ExecuteCommandAsync(new(SessionCommandOperation.Resume, session.Value,
                done.Authority.Generation.Value), RequestOrigin.ActivatedVoice, static () => true, f.Token);
        }
        var active = await f.Store.ReadMetadataAsync(session, f.Token);
        active.Authority.IsActive.Should().BeTrue();
        active.Authority.Generation.Value.Should().Be(done.Authority.Generation.Value + 1);
        (await f.Store.ReadConversationMessageAsync(session, original.Request.RequestId, f.Token)).Should().Be(original);
        (await f.Store.ReadTaskAsync(session, original.Request.TaskId, f.Token))!.Task.State.Should().Be(HostTaskState.Unknown);
        (await f.Store.ReadRetentionObservationAsync(session, f.Token)).WorkHoldObserved.Should().BeTrue();
        (await f.Store.PreviewDispositionAsync(session, active.Authority.Generation,
            active.Metadata!.Revision.Value, f.Token)).Session.Should().Be(active);
        var next = WindowsSqliteConversationTests.Fresh(session);
        using (HostActivity.BeginRoot(next, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.Invoking(store => store.RetainOrdinaryPendingConversationAsync(next, active.Authority.Generation,
                active.Metadata!.Revision.Value, "not admitted", [], null, static () => true, f.Token).AsTask())
                .Should().ThrowAsync<InvalidOperationException>();
        }
        f.Count("conversation_messages").Should().Be(2);
        f.Count("conversation_retry_links").Should().Be(0);
        adapter.Calls.Should().Be(2);
        f.Time.Now = (await f.Store.ReadRetentionAsync(session, f.Token)).ArchiveDue.AddMinutes(1);
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Retention))
        {
            var batch = await f.Store.ApplyRetentionAsync(static () => true,
                static (_, _) => throw new InvalidOperationException("Automatic archive must remain held."), f.Token);
            batch.Held.Should().Be(1);
            batch.Archived.Should().Be(0);
        }
        (await f.Store.ReadMetadataAsync(session, f.Token)).Should().Be(active);
        second.Model.Close();
    }

    [Theory]
    [InlineData("other-unknown")]
    [InlineData("proof-removed-at-commit")]
    [InlineData("foreign-at-commit")]
    public async Task JoinedTimeoutCannotExemptAnotherTaskOrOutliveItsSettlement(string change)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var checkpoint = new InteractionTransactionCheckpoint();
        f.Reopen(checkpoint);
        await f.Store.InitializeAsync(f.Token);
        var adapter = new NativeRetryAdapter();
        await using var composed = new Composition(f, adapter: adapter);
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var session = target.Authority.SessionId;
        await composed.Conversation.SubmitAsync(target, "context", static () => true, f.Token);
        var original = await composed.Conversation.SubmitAsync(target, "timeout", static () => true, f.Token);
        original.Message.Outcome.Should().Be(ModelTurnOutcome.TimedOut);
        (await f.Store.HasExplicitLifecycleHoldAsync(target, f.Token)).Should().BeFalse();
        var injected = false;
        if (change is "other-unknown")
        {
            var other = WindowsSqliteConversationTests.Fresh(session);
            using var root = HostActivity.BeginRoot(other, HostActivityLayer.Application, HostOperation.Request);
            var intent = new HostTaskRecord(other, new(1), HostTaskState.IntentRecorded);
            await f.Tasks.CommitAsync(intent, 0, f.Token);
            var dispatch = intent.Next(HostTaskState.DispatchRecorded);
            await f.Tasks.CommitAsync(dispatch, 1, f.Token);
            await f.Tasks.CommitAsync(dispatch.Next(HostTaskState.Unknown), 2, f.Token);
            (await f.Store.HasExplicitLifecycleHoldAsync(target, f.Token)).Should().BeTrue();
        }
        else
        {
            var other = await composed.Workspace.CreateAsync(new("Other session"), RequestOrigin.LocalUi, f.Token);
            checkpoint.Commit = (connection, transaction) =>
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = change is "foreign-at-commit"
                    ? "UPDATE conversation_attempt_settlements SET session_id=$foreign WHERE request_id=$request;"
                    : "DELETE FROM conversation_attempt_settlements WHERE request_id=$request;";
                if (change is "foreign-at-commit") { command.Parameters.AddWithValue("$foreign", other.Authority.SessionId.Value.ToString("D")); }
                command.Parameters.AddWithValue("$request", original.Message.Request.RequestId.Value.ToString("D"));
                injected = command.ExecuteNonQuery() == 1;
                checkpoint.Commit = null;
            };
        }
        var done = () => composed.Workspace.ChangeLifecycleAsync(session, target.Authority.Generation, false, RequestOrigin.LocalUi, f.Token);
        if (change is "foreign-at-commit") { await done.Should().ThrowAsync<InvalidDataException>(); }
        else { await done.Should().ThrowAsync<InvalidOperationException>(); }
        injected.Should().Be(change is not "other-unknown");
        (await f.Store.ReadMetadataAsync(session, f.Token)).Should().Be(target);
        (await f.Store.ReadAttemptSettlementAsync(session, original.Message.Request.RequestId, f.Token))!
            .Effects.Should().Be(ConversationAttemptEffects.NoConsequentialDispatch);
        adapter.Calls.Should().Be(2);
        f.Count("conversation_retry_links").Should().Be(0);
        composed.Model.Close();
    }

    [Theory]
    [InlineData("run")]
    [InlineData("generation")]
    [InlineData("replacement")]
    [InlineData("extra")]
    [InlineData("foreign")]
    public async Task StopAndDeleteRejectsForeignOrChangedSettlementAfterItsRunningPreview(string fault)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var earlier = WindowsSqliteConversationTests.Fresh(target.Authority.SessionId);
        using (HostActivity.BeginRoot(earlier, HostActivityLayer.Application, HostOperation.Request))
        {
            var execution = new ModelTurnProvenance(new(Guid.NewGuid()), earlier, ModelProviderSelection.OllamaCandidate);
            await f.Store.RetainConversationMessageAsync(earlier, target.Authority.Generation,
                target.Metadata!.Revision.Value, "earlier unchanged request", static () => true, f.Token);
            await f.Store.BeginConversationExecutionAsync(earlier, execution, target.Metadata.Revision.Value, static () => true, f.Token);
            await f.Store.CompleteConversationExecutionAsync(earlier,
                new(ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderOutcome, execution), static () => true, f.Token);
        }
        var adapter = new GateableConversationAdapter();
        await using var composed = new Composition(f, adapter: adapter);
        var submission = composed.Conversation.SubmitAsync(target, "exact running request", static () => true, f.Token);
        var provenance = await adapter.Started.Task.WaitAsync(f.Token);
        try
        {
            var running = (await composed.Conversation.ReadRunningConversationAsync(target, static () => true, f.Token))!;
            var preview = await f.Store.PreviewStopAndDeleteAsync(target, running.Target, f.Token);
            preview.StoppedWork!.PendingAttemptSettlement.Should().BeTrue();
            await composed.Conversation.CancelRunningConversationAsync(running.Target, static () => true, f.Token);
            adapter.Release.TrySetResult(new(ModelTurnOutcome.Succeeded, provenance.Selection, new("forbidden late answer", null)));
            (await submission).Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
            (await f.Store.ReadAttemptSettlementAsync(target.Authority.SessionId, provenance.Request.RequestId, f.Token))
                .Should().NotBeNull();
            var control = WindowsSqliteConversationTests.Fresh(target.Authority.SessionId);
            using var root = HostActivity.BeginRoot(control, HostActivityLayer.Application, HostOperation.Request);
            await f.Store.RecordControlIntentAsync(control, f.Token);
            if (fault is "run")
            { preview = preview with { StoppedWork = preview.StoppedWork with { Run = Guid.NewGuid() } }; }
            else
            {
                using var connection = f.OpenRaw();
                using var command = connection.CreateCommand();
                command.CommandText = fault switch
                {
                    "generation" => "UPDATE conversation_attempt_settlements SET payload=json_set(payload,'$.Generation.Value',2) WHERE request_id=$request;",
                    "replacement" => "UPDATE conversation_attempt_settlements SET payload=json_set(payload,'$.Effects',1) WHERE request_id=$request;",
                    "foreign" => "UPDATE conversation_attempt_settlements SET payload=json_set(payload,'$.Execution.Request.SessionId.Value',$foreign) WHERE request_id=$request;",
                    _ => """
                        INSERT INTO conversation_attempt_settlements
                        SELECT $earlier,session_id,payload,audit_sequence FROM conversation_attempt_settlements WHERE request_id=$request;
                        """,
                };
                command.Parameters.AddWithValue("$request", provenance.Request.RequestId.Value.ToString("D"));
                command.Parameters.AddWithValue("$earlier", earlier.RequestId.Value.ToString("D"));
                command.Parameters.AddWithValue("$foreign", Guid.NewGuid().ToString("D"));
                command.ExecuteNonQuery().Should().Be(1);
            }
            var audit = f.Count("security_audit_events");
            var messages = f.Count("conversation_messages");
            var dispose = () => f.Store.DisposeSessionAsync(control, preview, static () => true, f.Token).AsTask();
            if (fault is "run" or "extra") { await dispose.Should().ThrowAsync<InvalidOperationException>(); }
            else { await dispose.Should().ThrowAsync<InvalidDataException>(); }
            f.Count("security_audit_events").Should().Be(audit);
            f.Count("conversation_messages").Should().Be(messages);
        }
        finally
        {
            adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, provenance.Selection));
            await submission;
        }
    }

    [Fact]
    public async Task UnrelatedUnknownKeepsRetryLifecycleDispositionAndRetentionHeld()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f, adapter: new NativeRetryAdapter { TimeoutSecond = false });
        await composed.Model.RefreshAsync();
        await composed.Model.SelectAsync(composed.Model.Sessions.Single());
        composed.Model.ComposerBody = "safe original";
        await composed.Model.SubmitConversationAsync();
        var target = composed.Model.SelectedSessionRecord!;
        var source = (await f.Store.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages.Single();
        var other = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using (HostActivity.BeginRoot(other, HostActivityLayer.Application, HostOperation.Request))
        {
            var intent = new HostTaskRecord(other, new(1), HostTaskState.IntentRecorded);
            await f.Tasks.CommitAsync(intent, 0, f.Token);
            var dispatch = intent.Next(HostTaskState.DispatchRecorded);
            await f.Tasks.CommitAsync(dispatch, 1, f.Token);
            await f.Tasks.CommitAsync(dispatch.Next(HostTaskState.Unknown), 2, f.Token);
        }
        var retry = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using (HostActivity.BeginRoot(retry, HostActivityLayer.Application, HostOperation.Request))
        {
            var head = (await f.Store.ReadConversationPathAsync(target.Authority.SessionId, f.Token)).Head;
            await f.Store.Invoking(store => store.RetainConversationRetryAsync(retry, target, head,
                ConversationMessageReference.From(source), static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
        }
        var control = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using (HostActivity.BeginRoot(control, HostActivityLayer.Application, HostOperation.Request))
        {
            var intent = await f.Store.RecordControlIntentAsync(control, f.Token);
            await f.Store.Invoking(store => store.ChangeIdleLifecycleAsync(control, target.Authority.Generation,
                false, static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
            await f.Tasks.CommitAsync(intent.Next(HostTaskState.Denied), 1, f.Token);
        }
        await f.Store.Invoking(store => store.PreviewDispositionAsync(target.Authority.SessionId,
            target.Authority.Generation, target.Metadata!.Revision.Value, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
        (await f.Store.ReadRetentionObservationAsync(target.Authority.SessionId, f.Token)).WorkHoldObserved.Should().BeTrue();
        f.Count("conversation_messages").Should().Be(1);
        f.Count("conversation_retry_links").Should().Be(0);
        (await f.Tasks.ReadTaskAsync(other.TaskId, f.Token))!.State.Should().Be(HostTaskState.Unknown);
        composed.Model.Close();
    }
    [Theory]
    [InlineData(SessionPermissionLevel.ApproveAll)]
    [InlineData(SessionPermissionLevel.ModelReview)]
    public async Task RetryInvocationCannotUseOldGrantAutomaticAdmissionOrStrippedRestriction(SessionPermissionLevel level)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f, adapter: new NativeRetryAdapter { TimeoutSecond = false });
        await composed.Model.RefreshAsync();
        await composed.Model.SelectAsync(composed.Model.Sessions.Single());
        composed.Model.ComposerBody = "original for exact review";
        await composed.Model.SubmitConversationAsync();
        var target = composed.Model.SelectedSessionRecord!;
        var source = (await f.Store.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages.Single();
        f.Request = new(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi, new(Guid.NewGuid()));
        await f.AdmitAsync(newSession: false);
        var binding = f.Proposal.Binding;
        f.Proposal = new(f.Request, new(Guid.NewGuid()), new(1), binding, HostOperationEffect.BoundedWrite, f.Time.Now.AddHours(1));
        await f.PublishAsync();
        var old = await f.GrantAsync("session");
        await f.RunAsync(async () =>
        {
            var intent = (await f.Tasks.ReadTaskAsync(f.Request.TaskId, f.Token))!;
            await f.Tasks.CommitAsync(intent.Next(HostTaskState.Succeeded), intent.Revision.Value, f.Token);
        });
        var control = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using (HostActivity.BeginRoot(control, HostActivityLayer.Application, HostOperation.Request))
        {
            var intent = await f.Store.RecordControlIntentAsync(control, f.Token);
            var policy = await f.Store.ReadSessionPermissionAsync(target.Authority.SessionId, f.Token);
            await f.Store.SetSessionPermissionAsync(control, policy, level, static () => true, f.Token);
            await f.Tasks.CommitAsync(intent.Next(HostTaskState.Succeeded), intent.Revision.Value, f.Token);
        }
        var retry = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using (HostActivity.BeginRoot(retry, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainConversationRetryAsync(retry, target,
                (await f.Store.ReadConversationPathAsync(target.Authority.SessionId, f.Token)).Head,
                ConversationMessageReference.From(source), static () => true, f.Token);
        }
        f.Request = new(retry.RequestId, retry.SessionId, retry.TaskId, retry.Origin, new(Guid.NewGuid()));
        f.Proposal = new(f.Request, new(Guid.NewGuid()), new(1), binding, HostOperationEffect.BoundedWrite, f.Time.Now.AddHours(1));
        f.ObservationRevision = 0;
        await f.PublishAsync();
        var presented = await f.RunAsync(() => f.Authorization.RequestGrantAsync(f.Request,
            new QuestionSpec("Review this effect", QuestionKind.SingleChoice, [new("once", "Once"), new("session", "This session")],
                purpose: "authorization", sourceId: "host-operation"), f.Token));
        presented.Outcome.Should().Be(HostInteractionOutcome.Presented);
        presented.Question!.Spec.Options.Select(option => option.Id).Should().Equal("once");
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, old.Id, old.Revision, f.Token)))
            .Outcome.Should().Be(HostInteractionOutcome.Denied);
        await f.Invoking(fixture => fixture.RunAsync(() => fixture.Store.TransactAsync(fixture.Request, snapshot =>
            new(snapshot with { RequiresFreshRetryReview = false }, new(HostInteractionOutcome.Drafted, "stripped"),
                new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, "approval.test-strip",
                    SecurityAuditOutcome.Denied, SecurityAuditInitiator.TypedCommand, fixture.Request.TaskId.Value.ToString("D"))),
            fixture.Token))).Should().ThrowAsync<InvalidDataException>();
        await f.Invoking(fixture => fixture.RunAsync(() => fixture.Store.TransactAsync(fixture.Request, snapshot =>
        {
            var forged = new SessionPermissionAdmission(Guid.NewGuid(), fixture.Proposal, snapshot.EffectivePermission,
                SessionPermissionBasis.ApproveAll);
            return new(snapshot with { Admissions = snapshot.Admissions.Add(forged) },
                new(HostInteractionOutcome.Consumed, "forged", Admission: forged),
                new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, "approval.test-forge",
                    SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.TypedCommand, fixture.Request.TaskId.Value.ToString("D")));
        }, fixture.Token))).Should().ThrowAsync<InvalidDataException>();
        var approved = await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question!, new(["once"]),
            RequestOrigin.LocalUi, static () => true, f.Token));
        approved.Outcome.Should().Be(HostInteractionOutcome.Approved);
        var consumed = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, approved.Grant!.Id, approved.Grant.Revision, f.Token));
        consumed.Outcome.Should().Be(HostInteractionOutcome.Consumed);
        (await f.RunAsync(() => f.Authorization.DispatchAsync(f.Request, consumed.Admission!, f.Token)))
            .Outcome.Should().Be(HostInteractionOutcome.Consumed);
        f.Request = new(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi, new(Guid.NewGuid()));
        await f.AdmitAsync(newSession: false);
        f.Proposal = new(f.Request, new(Guid.NewGuid()), new(1), binding, HostOperationEffect.BoundedWrite, f.Time.Now.AddHours(1));
        await f.PublishAsync();
        var ordinaryRestricted = true;
        await f.RunAsync(() => new InteractionTransaction(f.Store).RunAsync(f.Request, "approval.observe", snapshot =>
        {
            ordinaryRestricted = snapshot.RequiresFreshRetryReview;
            return (snapshot, new HostInteractionDecision(HostInteractionOutcome.Drafted, "observed"));
        }, f.Token));
        ordinaryRestricted.Should().BeFalse("an unrelated future Send does not inherit a past retry's restriction");
        composed.Model.Close();
    }
    [Fact]
    public async Task RetryRootAndTargetedUnknownOccupancySurviveRestartAndPermitNativeDoneAndReviewedDelete()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            HostRequest originalRequest;
            await using (var first = new Composition(f, adapter: new NativeRetryAdapter()))
            {
                await first.Model.RefreshAsync();
                await first.Model.SelectAsync(first.Model.Sessions.Single());
                first.Model.ComposerBody = "first context";
                await first.Model.SubmitConversationAsync();
                first.Model.ComposerBody = "timeout before restart";
                await first.Model.SubmitConversationAsync();
                await first.Model.ReadConversationAsync();
                var source = first.Model.ConversationMessages.Single(item => item.Outcome == ModelTurnOutcome.TimedOut);
                originalRequest = source.Request;
                await first.Model.ReviewNativeRetryAsync(source, static () => true);
                first.Model.HasNativeRetryReview.Should().BeTrue(first.Model.ConversationStatus);
                await first.Model.ConfirmNativeRetryAsync();
                first.Model.Close();
            }
            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            var adapter = new NativeRetryAdapter { TimeoutSecond = false };
            await using var reopened = new Composition(f, adapter: adapter);
            var model = reopened.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ConversationMessages.Should().HaveCount(2);
            model.ComposerBody = "followup after restart";
            await model.SubmitConversationAsync();
            adapter.Calls.Should().Be(1, model.ConversationStatus);
            adapter.Inputs.Single().Should().Contain("first context").And.Contain("timeout before restart");
            await model.ChangeNativeLifecycleAsync(model.SelectedSessionRecord!, false, static () => true);
            model.IsDoneConversation.Should().BeTrue(model.Status);
            await model.ReviewNativeDeleteAsync(static () => true);
            model.HasSessionDeleteReview.Should().BeTrue(model.Status);
            await model.ConfirmDispositionAsync();
            f.Count("conversation_messages").Should().Be(0);
            f.Count("conversation_retry_links").Should().Be(0);
            f.Count("conversation_attempt_settlements").Should().Be(0);
            (await f.Tasks.ReadTaskAsync(originalRequest.TaskId, f.Token))!.State.Should().Be(HostTaskState.Unknown);
            model.Close();
        });
    }

    [Fact]
    public async Task CancellationIgnoringProviderBlocksDoneAndRetryUntilJoinThenAllowsDoneRestoreAndReviewedDeletion()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new NativeRetryAdapter { HoldFirst = true, TimeoutSecond = false };
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "cancel and join exactly";
            var operation = model.SubmitConversationAsync();
            var turn = await adapter.Started.Task.WaitAsync(f.Token);
            try
            {
                await model.RefreshRunningConversationAsync();
                await model.CancelRunningConversationAsync();
                operation.IsCompleted.Should().BeFalse();
                f.Count("conversation_attempt_settlements").Should().Be(0);
                var source = await f.Store.ReadConversationMessageAsync(turn.Request.SessionId, turn.Request.RequestId, f.Token);
                (await f.Store.HasExplicitLifecycleHoldAsync(model.SelectedSessionRecord!, f.Token)).Should().BeTrue();
                using (HostActivity.BeginRoot(new(new(Guid.NewGuid()), turn.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi),
                    HostActivityLayer.Application, HostOperation.Request))
                {
                    await composed.Conversation.Invoking(service => service.ReviewNativeRetryAsync(
                        model.SelectedSessionRecord!, source, static () => true, f.Token))
                        .Should().ThrowAsync<InvalidOperationException>();
                }
                adapter.Calls.Should().Be(1);
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Succeeded, turn.Selection, new("late answer must not publish", null)));
                await operation.WaitAsync(f.Token);
                var completed = await f.Store.ReadConversationMessageAsync(turn.Request.SessionId, turn.Request.RequestId, f.Token);
                completed.AssistantResponse.Should().BeNull();
                completed.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                f.Count("conversation_attempt_settlements").Should().Be(1);
                composed.Turns.IsQuiescent.Should().BeTrue();
                var session = turn.Request.SessionId;
                (await f.Store.PreviewDispositionAsync(session, completed.Generation,
                    model.SelectedSessionRecord!.Metadata!.Revision.Value, f.Token)).Session.Should().Be(model.SelectedSessionRecord);
                await model.ChangeNativeLifecycleAsync(model.SelectedSessionRecord!, false, static () => true);
                model.IsDoneConversation.Should().BeTrue(model.Status);
                model.ConversationMessages.Should().ContainSingle().Which.Should().Be(completed);
                (await f.Store.ReadRetentionObservationAsync(session, f.Token)).WorkHoldObserved.Should().BeTrue();
                await model.ChangeNativeLifecycleAsync(model.SelectedSessionRecord!, true, static () => true);
                model.SelectedSessionRecord!.Authority.IsActive.Should().BeTrue(model.Status);
                await model.ChangeNativeLifecycleAsync(model.SelectedSessionRecord!, false, static () => true);
                model.IsDoneConversation.Should().BeTrue(model.Status);
                await model.ReviewNativeDeleteAsync(static () => true);
                model.HasSessionDeleteReview.Should().BeTrue(model.Status);
                f.Count("conversation_messages").Should().Be(1);
                await model.ConfirmDispositionAsync();
                f.Count("conversation_messages").Should().Be(0);
                (await f.Tasks.ReadTaskAsync(turn.Request.TaskId, f.Token))!.State.Should().Be(HostTaskState.Unknown);
                adapter.Calls.Should().Be(1);
            }
            finally
            {
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, turn.Selection));
                await operation;
                model.Close();
            }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AtomicRetryRejectsStaleHeadAndReturnsExactExistingCommitWithoutAnotherExecution(bool changed)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var adapter = new NativeRetryAdapter { TimeoutSecond = false };
        await using var composed = new Composition(f, adapter: adapter);
        await composed.Model.RefreshAsync();
        await composed.Model.SelectAsync(composed.Model.Sessions.Single());
        composed.Model.ComposerBody = "atomic original";
        await composed.Model.SubmitConversationAsync();
        var target = composed.Model.SelectedSessionRecord!;
        var source = (await f.Store.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages.Single();
        var path = await f.Store.ReadConversationPathAsync(target.Authority.SessionId, f.Token);
        var request = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            if (changed)
            {
                await f.Store.Invoking(store => store.RetainConversationRetryAsync(request, target,
                    path.Head with { MessageRevision = path.Head.MessageRevision + 1 }, ConversationMessageReference.From(source),
                    static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
                f.Count("conversation_messages").Should().Be(1);
                f.Count("conversation_retry_links").Should().Be(0);
            }
            else
            {
                var first = await f.Store.RetainConversationRetryAsync(request, target, path.Head,
                    ConversationMessageReference.From(source), static () => true, f.Token);
                first.NewlyCommitted.Should().BeTrue();
                var existing = await f.Store.RetainConversationRetryAsync(request, target, path.Head,
                    ConversationMessageReference.From(source), static () => true, f.Token);
                existing.NewlyCommitted.Should().BeFalse();
                existing.Receipt.Should().Be(first.Receipt);
                await f.Store.Invoking(store => store.RetainConversationRetryAsync(request, target,
                    path.Head with { KoraCeiling = 1 }, ConversationMessageReference.From(source),
                    static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
                f.Count("conversation_messages").Should().Be(2);
            }
        }
        adapter.Calls.Should().Be(1);
        composed.Model.Close();
    }
    [Fact]
    public async Task NativeHistoryRetryPreservesPrivateAttemptsAndComposerAndSupportsFollowupRewindAndDone()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new NativeRetryAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var failures = new List<Exception>();
            composed.Conversation.SubmittedConversationCompleted += (_, completion) =>
            {
                if (completion.Failure is { } failure) { failures.Add(failure); }
            };
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view };
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "prefix original";
                await model.SubmitConversationAsync();
                failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
                model.ComposerBody = "  retry exact e\u0301\r\nprompt  ";
                await model.SubmitConversationAsync();
                failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
                await model.ReadConversationAsync();
                var original = model.ConversationMessages.Single(item => item.Outcome == ModelTurnOutcome.TimedOut);
                original.ExpectedTaskState.Should().Be(HostTaskState.Unknown);
                window.UpdateLayout();
                var rows = view.FindControl<ItemsControl>("ConversationMessageItems")!.GetVisualDescendants().OfType<TextBlock>()
                    .Where(block => block.IsEffectivelyVisible).ToArray();
                rows.Where(block => block.Name is "MessageOutcome").Should().ContainSingle().Which.Text.Should()
                    .Be("The request timed out.");
                rows.Select(block => block.Text).Should().NotContain("DeadlineExceeded").And.NotContain("ProviderOutcome")
                    .And.NotContain(ConversationResponse.OnDeviceAnswerNotice);
                original.Reason.Should().Be(ModelTurnReason.DeadlineExceeded);
                (await f.Store.ReadAttemptSettlementAsync(original.Request.SessionId, original.Request.RequestId, f.Token))
                    .Should().NotBeNull();
                model.ComposerBody = "independent unsent text";
                var retention = await f.Store.ReadRetentionAsync(original.Request.SessionId, f.Token);
                await model.ReviewNativeRetryAsync(original, static () => true);
                model.HasNativeRetryReview.Should().BeTrue(model.ConversationStatus);
                model.NativeRetryReviewText.Should().Contain(original.Body).And.Contain("2 included");
                (await f.Store.ReadRetentionAsync(original.Request.SessionId, f.Token)).Should().Be(retention);
                model.CancelNativeRetry();
                adapter.Calls.Should().Be(2);
                model.ComposerBody.Should().Be("independent unsent text");
                await model.ReviewNativeRetryAsync(original, static () => true);
                view.FindControl<Button>("ConfirmNativeRetry")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.Operation.WaitAsync(f.Token);
                adapter.Calls.Should().Be(3, model.ConversationStatus);
                model.ComposerBody.Should().Be("independent unsent text");
                await model.ReadConversationAsync();
                model.ConversationMessages.Should().HaveCount(2);
                var retried = model.ConversationMessages.Single(item => string.Equals(item.Body, original.Body, StringComparison.Ordinal));
                retried.Request.Should().NotBe(original.Request);
                adapter.Inputs[2].Should().Contain("prefix original").And.NotContain("DeadlineExceeded");
                (await f.Store.ReadConversationMessageAsync(original.Request.SessionId, original.Request.RequestId, f.Token))
                    .Should().Be(original);
                model.ComposerBody = "later active prompt";
                await model.SubmitConversationAsync();
                await model.ReadConversationAsync();
                retried = model.ConversationMessages.Single(item => item.Request == retried.Request);
                await model.ReviewNativeRetryAsync(retried, static () => true);
                model.NativeRetryReviewText.Should().Contain("Later messages: 1.");
                await model.ConfirmNativeRetryAsync();
                adapter.Calls.Should().Be(5, model.ConversationStatus);
                adapter.Inputs[4].Should().Contain("prefix original").And.NotContain("later active prompt");
                await model.ReadConversationAsync();
                model.ConversationMessages.Should().HaveCount(2);
                f.Count("conversation_messages").Should().Be(5);
                f.Count("conversation_retry_links").Should().Be(2);
                (await f.Store.ReadTaskAsync(original.Request.SessionId, original.Request.TaskId, f.Token))!
                    .Task.State.Should().Be(HostTaskState.Unknown);
                model.ComposerBody = string.Empty;
                await model.ChangeNativeLifecycleAsync(model.SelectedSessionRecord!, false, static () => true);
                model.SelectedSessionRecord!.Authority.IsActive.Should().BeFalse(model.Status);
                composed.Turns.IsQuiescent.Should().BeTrue();
                WindowsSqliteConversationTests.AuditText(f).Should().NotContain(original.Body).And.NotContain("prefix original");
            }
            finally { window.Close(); model.Close(); }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LegacyRetryAdmitsOnlyExactNeverDispatchedExpiryAndDoesNotFabricateOldTimeoutSettlement(bool neverDispatched)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var request = new HostRequest(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            if (neverDispatched)
            {
                await f.Store.RetainOrdinaryPendingConversationAsync(request, new(1), 1, "old exact prompt",
                    [], null, static () => true, f.Token);
                await f.Store.CompleteConversationSubmissionAsync(request, ModelTurnOutcome.Denied,
                    ModelTurnReason.ContextExpired, static () => true, f.Token);
            }
            else
            {
                var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
                await f.Store.RetainConversationMessageAsync(request, new(1), 1, "old exact prompt", static () => true, f.Token);
                await f.Store.BeginConversationExecutionAsync(request, provenance, 1, static () => true, f.Token);
                await f.Store.CompleteConversationExecutionAsync(request,
                    new(ModelTurnOutcome.TimedOut, ModelTurnReason.DeadlineExceeded, provenance), static () => true, f.Token);
            }
        }
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var adapter = new NativeRetryAdapter { TimeoutSecond = false };
        await using var composed = new Composition(f, adapter: adapter);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        var original = model.ConversationMessages.Single();
        model.ComposerBody = "still unsent";
        await model.ReviewNativeRetryAsync(original, static () => true);
        if (neverDispatched)
        {
            model.HasNativeRetryReview.Should().BeTrue(model.ConversationStatus);
            var target = model.SelectedSessionRecord!;
            using (HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
                new(Guid.NewGuid()), RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
            {
                var review = await composed.Conversation.ReviewNativeRetryAsync(target, original, static () => true, f.Token);
                await composed.Conversation.ConfirmNativeRetryAsync(review, f.Token);
            }
            adapter.Calls.Should().Be(1, model.ConversationStatus);
            f.Count("conversation_messages").Should().Be(2);
        }
        else
        {
            model.HasNativeRetryReview.Should().BeFalse();
            model.ConversationStatus.Should().Contain("older attempt").And.Contain("cannot recover");
            adapter.Calls.Should().Be(0);
            f.Count("conversation_messages").Should().Be(1);
            f.Count("conversation_attempt_settlements").Should().Be(0);
        }
        model.ComposerBody.Should().Be("still unsent");
        (await f.Store.ReadConversationMessageAsync(request.SessionId, request.RequestId, f.Token)).Should().Be(original);
        model.Close();
    }

    private sealed class NativeRetryAdapter : IModelTurnAdapter
    {
        internal int Calls { get; private set; }
        internal bool TimeoutSecond { get; init; } = true;
        internal bool UnavailableSecond { get; init; }
        internal List<string> Inputs { get; } = [];
        internal bool HoldFirst { get; init; }
        internal TaskCompletionSource CancellationObserved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<ModelTurnProvenance> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<ModelProviderReply> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken token)
        {
            Calls++;
            Inputs.Add(System.Text.Encoding.UTF8.GetString(context.Span));
            if (Calls == 1 && HoldFirst)
            {
                using var cancellation = token.Register(() => CancellationObserved.TrySetResult());
                Started.TrySetResult(provenance);
                return await Release.Task;
            }
            using var wire = JsonDocument.Parse(context);
            var prompt = wire.RootElement.GetProperty("UserRequest").GetString()!;
            if (Calls == 2 && UnavailableSecond) { return new(ModelTurnOutcome.Unavailable, provenance.Selection); }
            return Calls == 2 && TimeoutSecond
                ? new ModelProviderReply(ModelTurnOutcome.TimedOut, provenance.Selection, Reason: ModelTurnReason.DeadlineExceeded)
                : new(ModelTurnOutcome.Succeeded, provenance.Selection, new("answer for " + prompt, null));
        }
    }

    private sealed class QuestionCapableRetryAdapter(NativeRetryAdapter inner) : IModelTurnAdapter, IModelQuestionTurnAdapter
    {
        public bool IsQuiescent => ((IModelTurnAdapter)inner).IsQuiescent;
        public Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken token) => inner.RunAsync(provenance, profile, context, invokeTool, token);
        public Task<ModelProviderReply> RunWithQuestionAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            Func<CancellationToken, ValueTask<ModelTurnReason>> validateContinuation,
            Func<ModelClarificationQuestion, CancellationToken, Task<ModelQuestionAnswerMessage>> ask,
            CancellationToken token) => inner.RunAsync(provenance, profile, context, invokeTool, token);
    }
}
