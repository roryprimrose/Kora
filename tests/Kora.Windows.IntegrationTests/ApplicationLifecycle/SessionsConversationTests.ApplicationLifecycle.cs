using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DebugHandoffReservesBothIdleWorkOwnersAndRefusesPendingCompatibilityReads(bool queued)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var native = new NativeUxFixtureSession(parent, listOverflow: queued);
            await native.InitializeAsync();
            var sessions = new Window();
            using var questions = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            using var lifecycle = new ApplicationLifecycleController(native.Main, composed.Conversation, native.Queue,
                questions, new(f.Tasks), new(NullLogger<NativeDetailRenderer>.Instance), () => sessions);

            var prepared = await native.Main.TryPrepareHandoffAsync();

            prepared.Should().Be(!queued);
            if (queued)
            {
                var target = native.LifecycleTarget ?? throw new InvalidOperationException("The queued fixture session is unavailable.");
                (await native.Interactions.ReadQueueAsync(target.SessionId, f.Token)).Entries
                    .Should().Contain(item => item.State == SessionQueueState.Pending);
                native.Main.CanRevealPrivatePresentation.Should().BeTrue();
            }
            else
            {
                var conversationReview = () => composed.Conversation.ReviewApplicationLifecycleAsync(
                    ApplicationLifecycleOperation.DebugHandoff, RequestOrigin.LocalUi, () => true, f.Token);
                var queueReview = () => native.Queue.ReviewApplicationLifecycleAsync(RequestOrigin.LocalUi, () => true, f.Token);
                await conversationReview.Should().ThrowAsync<InvalidOperationException>();
                await queueReview.Should().ThrowAsync<InvalidOperationException>();
                native.Main.AbandonHandoffPreparation();
                using var restoredConversation = await conversationReview();
                using var restoredQueue = await queueReview();
                restoredConversation.Work.Should().BeEmpty();
                restoredQueue.Queues.Should().BeEmpty();
                native.Main.CanRevealPrivatePresentation.Should().BeTrue();
            }
            sessions.Close();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DebugHandoffUsesTheNativeComposerDiscardDecisionBeforeAdmissionCloses(bool discard)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var sessions = new ChatTestWindow(model, owner);
            sessions.Show();
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var native = new NativeUxFixtureSession(parent);
            await native.InitializeAsync();
            using var questions = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            using var lifecycle = new ApplicationLifecycleController(native.Main, composed.Conversation, native.Queue,
                questions, new(f.Tasks), new(NullLogger<NativeDetailRenderer>.Instance), () => sessions);
            var bridge = new DesktopInstanceOwnershipBridge();
            var shutdowns = 0;
            var decisions = 0;
            Func<bool>? unsentCurrent = null;
            native.Main.BindConversationShutdown(async () =>
            {
                if (!await owner.PrepareShutdown()) { return false; }
                unsentCurrent = model.CaptureUnsentShutdownEligibility();
                return true;
            }, () => unsentCurrent?.Invoke() == true);
            bridge.BindCallbacks(_ => Task.CompletedTask, _ =>
            {
                shutdowns++;
                return Task.FromResult(true);
            }, _ => { native.Main.AbandonHandoffPreparation(); return Task.CompletedTask; },
                _ => native.Main.TryPrepareHandoffAsync());
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                // Ordinary unsent text is saved without asking; only text Kora can't save needs the discard decision.
                const string unsaveable = "api_key=synthetic-only-unsaved-marker";
                model.ComposerBody = unsaveable;
                model.DecideComposerDraft = () =>
                {
                    bridge.IsCapabilityAdmissionOpen.Should().BeTrue();
                    decisions++;
                    return Task.FromResult(discard ? ComposerDraftDecision.Discard : ComposerDraftDecision.Cancel);
                };

                (await bridge.QuiesceForHandoffAsync(f.Token)).Should().Be(discard);

                decisions.Should().Be(1);
                shutdowns.Should().Be(discard ? 1 : 0);
                if (!discard) { model.ComposerBody.Should().Be(unsaveable); }
                f.Count("conversation_drafts").Should().Be(0);
                f.Count("conversation_messages").Should().Be(0);
            }
            finally
            {
                native.Main.AbandonHandoffPreparation();
                sessions.ClosePrivate();
                owner.Revoke();
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DebugHandoffRefusesSubmittedWorkInAnotherSessionWithoutCancellation(bool addPending)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var original = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new PendingTurnAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var sessions = new ChatTestWindow(model, owner);
            sessions.Show();
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var native = new NativeUxFixtureSession(parent);
            await native.InitializeAsync();
            using var questions = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            using var lifecycle = new ApplicationLifecycleController(native.Main, composed.Conversation, native.Queue,
                questions, new(f.Tasks), new(NullLogger<NativeDetailRenderer>.Instance), () => sessions);
            var questionsOpened = 0;
            using var observe = Window.WindowOpenedEvent.AddClassHandler<QuestionWindow>((_, _) => questionsOpened++);
            Task? first = null;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(item => item.Authority.SessionId == original));
                model.ComposerBody = "running original in another session";
                sessions.Chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                first = sessions.Chat.Operation;
                var running = await adapter.NextAsync();
                await WhenModelAsync(model, () => model.CanCompose && !model.ComposerDirty);
                if (addPending)
                {
                    model.ComposerBody = "pending original in another session";
                    sessions.Chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await sessions.Chat.Operation;
                }
                await model.SelectAsync(model.Sessions.Single(item => item.Authority.SessionId != original));

                (await native.Main.TryPrepareHandoffAsync()).Should().BeFalse();

                questionsOpened.Should().Be(0, "a debug switch must not offer to cancel active work");
                first.IsCompleted.Should().BeFalse();
                adapter.Calls.Should().Be(1);
                native.Main.CanRevealPrivatePresentation.Should().BeTrue();
                if (addPending)
                {
                    var target = await f.Store.ReadMetadataAsync(original, f.Token);
                    (await composed.Conversation.ReadPendingConversationAsync(target, () => true, f.Token))
                        .Turns.Should().Contain(item => string.Equals(item.Submission.Message.Body, "pending original in another session", StringComparison.Ordinal));
                }
                running.Release();
            }
            finally
            {
                adapter.ReleaseAll();
                await composed.Conversation.DisposeAsync();
                if (first is not null) { await first; }
                sessions.ClosePrivate();
                owner.Revoke();
            }
        });
    }

    [Fact]
    public async Task NativeApplicationExitStopsEveryAcceptedOriginalAcrossSessionsWithoutAskingAndJoinsBeforeClose()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var original = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new PendingTurnAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var sessions = new ChatTestWindow(model, owner);
            sessions.Show();
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var native = new NativeUxFixtureSession(parent);
            await native.InitializeAsync();
            using var questions = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            questions.BindGate(() => native.Main.CanRevealPrivatePresentation);
            questions.BindAdmissionRevision(() => 1);
            questions.BindPrivateRevision(() => composed.Access.ControlRevision);
            using var lifecycle = new ApplicationLifecycleController(native.Main, composed.Conversation, native.Queue,
                questions, new(f.Tasks), new(NullLogger<NativeDetailRenderer>.Instance), () => sessions);
            Func<bool>? unsentCurrent = null;
            native.Main.BindConversationShutdown(async () =>
            {
                if (!await owner.PrepareShutdown()) { return false; }
                unsentCurrent = model.CaptureUnsentShutdownEligibility();
                return true;
            }, () => unsentCurrent?.Invoke() == true);
            var questionsOpened = 0;
            using var observe = Window.WindowOpenedEvent.AddClassHandler<QuestionWindow>((_, _) => questionsOpened++);
            var closed = 0;
            native.Main.WindowActionRequested += (_, action) => { if (action == WindowAction.Close) { closed++; } };
            PendingTurnInvocation? running = null;
            Task? first = null;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(item => item.Authority.SessionId == original));
                model.ComposerBody = "running original in another session";
                sessions.Chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                first = sessions.Chat.Operation;
                running = await adapter.NextAsync().WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                await WhenModelAsync(model, () => model.CanCompose && !model.ComposerDirty);
                model.ComposerBody = "pending original in another session";
                sessions.Chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await sessions.Chat.Operation;
                await model.SelectAsync(model.Sessions.Single(item => item.Authority.SessionId != original));
                model.ComposerBody.Should().BeEmpty();
                var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void Changed(Kora.Core.Conversation.ConversationExecutionStatus status)
                {
                    if (status.Phase == Kora.Core.Conversation.ConversationExecutionPhase.Cancelling) { stopped.TrySetResult(); }
                }
                composed.Conversation.RunningConversationChanged += Changed;
                Task exiting;
                try
                {
                    exiting = native.Main.ExitAsync();
                    (await Task.WhenAny(stopped.Task, exiting).WaitAsync(TimeSpan.FromSeconds(30), f.Token))
                        .Should().BeSameAs(stopped.Task, "exit must cancel accepted work without asking");
                }
                finally { composed.Conversation.RunningConversationChanged -= Changed; }
                questionsOpened.Should().Be(0, "exit stops current work without a confirmation question");
                exiting.IsCompleted.Should().BeFalse();
                first.IsCompleted.Should().BeFalse();
                closed.Should().Be(0, "the native effect cannot precede the noncooperative provider's physical join");
                running.Release();
                await exiting.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                closed.Should().Be(1);
                adapter.Calls.Should().Be(1);
                var page = await f.Store.ReadConversationPageAsync(original, null, 25, f.Token);
                page.Messages.Should().HaveCount(2).And.OnlyContain(item =>
                    item.Outcome == Kora.Core.Dependencies.ModelTurnOutcome.Cancelled && item.AssistantResponse == null);
            }
            finally
            {
                adapter.ReleaseAll();
                await composed.Conversation.DisposeAsync();
                if (first is not null) { await first; }
                sessions.ClosePrivate();
                owner.Revoke();
            }
        });
    }

    [Fact]
    public async Task QuarantinedExitRefusesHiddenRunningConversationWorkWithoutStoppingShowingOrRetryingIt()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new PendingTurnAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var sessions = new ChatTestWindow(model, owner);
            sessions.Show();
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var native = new NativeUxFixtureSession(parent);
            await native.InitializeAsync();
            using var questions = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            using var lifecycle = new ApplicationLifecycleController(native.Main, composed.Conversation, native.Queue,
                questions, new(f.Tasks), new(NullLogger<NativeDetailRenderer>.Instance),
                () => throw new InvalidOperationException("Hidden work must not be shown during quarantined Exit."));
            native.Main.BindConversationShutdown(() => throw new InvalidOperationException("Private review must not open."),
                () => true, () => () => true);
            var questionsOpened = 0;
            using var observe = Window.WindowOpenedEvent.AddClassHandler<QuestionWindow>((_, _) => questionsOpened++);
            var closed = 0;
            native.Main.WindowActionRequested += (_, action) => { if (action == WindowAction.Close) { closed++; } };
            var cancelling = 0;
            void Changed(Kora.Core.Conversation.ConversationExecutionStatus status)
            {
                if (status.Phase == Kora.Core.Conversation.ConversationExecutionPhase.Cancelling) { cancelling++; }
            }
            composed.Conversation.RunningConversationChanged += Changed;
            PendingTurnInvocation? running = null;
            Task? first = null;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "hidden running original";
                sessions.Chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                first = sessions.Chat.Operation;
                running = await adapter.NextAsync().WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                await WhenModelAsync(model, () => model.CanCompose && !model.ComposerDirty);
                model.ComposerBody = "hidden waiting follow-up";
                sessions.Chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await sessions.Chat.Operation;
                // Production access: hidden conversations can't be controlled, and only the exact quarantined Exit may review.
                composed.Access.CanInspect = false;
                composed.Access.CanControl = false;
                composed.Access.ReviewApplicationExit = () => native.Main.CanReviewApplicationExit;
                native.Main.CloseForObservedPrivacyEvent("Synthetic private retirement", hidePresentation: true);
                await native.Main.PrivacyClosureTask;

                using (var request = Kora.Core.Diagnostics.HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                    Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request))
                {
                    await native.Main.ExitAsync().WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                }

                closed.Should().Be(0, "quarantined Exit closes only past retired input and empty work");
                cancelling.Should().Be(0, "hidden work is refused before any stop is accepted");
                questionsOpened.Should().Be(0);
                native.Main.IsPrivacyPresentationHeld.Should().BeTrue();
                native.Main.TrayInputStatus.Should().Be(
                    "The requests review did not confirm that closing can continue. Review the current closing notice.");
                first.IsCompleted.Should().BeFalse("the hidden running original keeps running");
                // The queue review that was prepared before the conversation refused released its hold.
                using (var again = await native.Queue.ReviewApplicationLifecycleAsync(RequestOrigin.LocalUi, () => true, f.Token))
                { again.Queues.Should().BeEmpty(); }

                running.Release();
                await first.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                adapter.Calls.Should().BeGreaterThanOrEqualTo(1);
                cancelling.Should().Be(0);
                closed.Should().Be(0);
            }
            finally
            {
                composed.Conversation.RunningConversationChanged -= Changed;
                adapter.ReleaseAll();
                await composed.Conversation.DisposeAsync();
                if (first is not null) { await first; }
                sessions.ClosePrivate();
                owner.Revoke();
            }
        });
    }

    [Fact]
    public async Task ExitWhoseStopBookkeepingKeepsFailingClosesAndHostShutdownStillCancelsAndJoinsTheRunningWork()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var original = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            var other = f.Request.SessionId;
            var adapter = new PendingTurnAdapter();
            var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var sessions = new ChatTestWindow(model, owner);
            sessions.Show();
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var native = new NativeUxFixtureSession(parent);
            await native.InitializeAsync();
            using var questions = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            var lifecycle = new ApplicationLifecycleController(native.Main, composed.Conversation, native.Queue,
                questions, new(f.Tasks), new(NullLogger<NativeDetailRenderer>.Instance), () => sessions);
            Func<bool>? unsentCurrent = null;
            native.Main.BindConversationShutdown(async () =>
            {
                if (!await owner.PrepareShutdown()) { return false; }
                unsentCurrent = model.CaptureUnsentShutdownEligibility();
                return true;
            }, () => unsentCurrent?.Invoke() == true);
            var clock = new VirtualRetryClock();
            var stopAttempts = 0;
            // Stands in for stop bookkeeping that fails every time, such as an audit write that keeps throwing.
            native.Main.BindSubmittedWorkShutdown((_, _, _) =>
            {
                stopAttempts++;
                throw new IOException("Synthetic persistent stop bookkeeping failure.");
            }, clock);
            var questionsOpened = 0;
            using var observe = Window.WindowOpenedEvent.AddClassHandler<QuestionWindow>((_, _) => questionsOpened++);
            var closed = 0;
            native.Main.WindowActionRequested += (_, action) => { if (action == WindowAction.Close) { closed++; } };
            const string unsent = "unsent text kept through exit";
            Task? first = null;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(item => item.Authority.SessionId == original));
                model.ComposerBody = "running original";
                sessions.Chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                first = sessions.Chat.Operation;
                var running = await adapter.NextAsync().WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                await WhenModelAsync(model, () => model.CanCompose && !model.ComposerDirty);
                model.ComposerBody = "waiting original";
                sessions.Chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await sessions.Chat.Operation;
                await model.SelectAsync(model.Sessions.Single(item => item.Authority.SessionId == other));
                model.ComposerBody = unsent;

                await native.Main.ExitAsync().WaitAsync(TimeSpan.FromSeconds(30), f.Token);

                closed.Should().Be(1, "one Exit closes once the stop has failed for the full fallback period");
                questionsOpened.Should().Be(0);
                stopAttempts.Should().Be(6, "no new stop attempt starts once the 10-second limit is reached");
                clock.Elapsed.Should().Be(TimeSpan.FromSeconds(10));
                first.IsCompleted.Should().BeFalse("the fallback does not claim the running request stopped");
                f.Count("conversation_drafts").Should().Be(1, "unsent text is saved before closing");

                // Host shutdown after close: the conversation owner cancels its work and waits for the provider to return.
                lifecycle.Dispose();
                var disposing = composed.DisposeAsync().AsTask();
                disposing.IsCompleted.Should().BeFalse("disposal cannot finish while the provider still holds the request");
                running.Release();
                await disposing.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                await first.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                adapter.Calls.Should().Be(1, "the waiting request is never dispatched during shutdown");
                var page = await f.Store.ReadConversationPageAsync(original, null, 25, f.Token);
                page.Messages.Should().NotContain(item => item.Outcome == Kora.Core.Dependencies.ModelTurnOutcome.Succeeded,
                    "the provider's late answer arrived after cancellation");
                page.Messages.Should().OnlyContain(item => item.AssistantResponse == null);
            }
            finally
            {
                adapter.ReleaseAll();
                lifecycle.Dispose();
                await composed.DisposeAsync();
                if (first is not null) { await first.WaitAsync(TimeSpan.FromSeconds(30), f.Token); }
                sessions.ClosePrivate();
                owner.Revoke();
            }

            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            var replay = new PendingTurnAdapter();
            await using var restarted = new Composition(f, adapter: replay);
            await restarted.Model.RefreshAsync();
            await restarted.Model.SelectAsync(restarted.Model.Sessions.Single(item => item.Authority.SessionId == original));
            await restarted.Model.ReadConversationAsync();
            await restarted.Model.SelectAsync(restarted.Model.Sessions.Single(item => item.Authority.SessionId == other));
            await restarted.Model.ReadConversationAsync();
            restarted.Model.ComposerBody.Should().Be(unsent);
            replay.Calls.Should().Be(0, "nothing is replayed after restart");
            (await f.Store.ReadConversationPageAsync(original, null, 25, f.Token)).Messages
                .Should().OnlyContain(item => item.AssistantResponse == null);
        });
    }

    // Virtual monotonic clock for Exit retries: each wait advances time by its due time and completes without a real delay.
    internal sealed class VirtualRetryClock : TimeProvider
    {
        private long ticks;
        internal TimeSpan Elapsed => TimeSpan.FromTicks(Interlocked.Read(ref ticks));
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Interlocked.Add(ref ticks, dueTime.Ticks);
            ThreadPool.UnsafeQueueUserWorkItem(_ => callback(state), null);
            return new CompletedTimer();
        }

        private sealed class CompletedTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
