using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using AwesomeAssertions;
using Kora.Application;
using Kora.Application.Interaction;
using Kora.Application.Hosting;
using Kora.Application.Voice;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Windows.Audio;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class NativeQuestionWindowContractTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_version_original_voice_answer_dispatches_the_original_query_once(bool afterPlayback)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            using var privacy = new ActivatedVoiceRecognitionTests.FakePrivacy();
            var factory = new ActivatedVoiceRecognitionTests.FakeFactory();
            var native = new ActivatedVoiceRecognitionTests.FakeCapture();
            factory.OpenResult.SetResult(native);
            await using var capture = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance,
                privacy, factory, VoiceCaptureLimits.Default);
            var time = new ReplyUiTime { Now = fixture.Time.Now };
            var playback = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var spoken = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            HostQuestionVoiceReplyService? replies = null;
            using var host = new NativeQuestionHost(fixture.Store, time, NullLogger<NativeQuestionViewModel>.Instance,
                questions => replies = new(questions, capture, time, new ReplyUiDispatcher(),
                    () => new QuestionVoiceAdmission(new("mic", "Synthetic"), 1, 1, 1),
                    async (text, eligible, token) =>
                    {
                        eligible().Should().BeTrue();
                        spoken.SetResult(text);
                        await playback.Task.WaitAsync(token);
                    }, NullLogger<HostQuestionVoiceReplyService>.Instance));
            await using var replyLifetime = replies!;
            host.BindGate(static () => true);
            host.BindAdmissionRevision(static () => 1);
            host.BindPrivateRevision(static () => 1);
            host.BindWorkspace(WindowsSqliteSessionWorkspaceTests.Service(fixture, new()));
            var shown = new TaskCompletionSource<NativeQuestionViewModel>(TaskCreationOptions.RunContinuationsAsynchronously);
            var query = new DurableVersionQuery(new(fixture.Tasks), new Kora.Application.Auditing.LoggerSecurityAuditLog(
                NullLogger<Kora.Application.Auditing.LoggerSecurityAuditLog>.Instance), NullLogger<DurableVersionQuery>.Instance);
            var dispatched = 0;
            var run = query.RunAsync(RequestOrigin.LocalUi, () =>
            {
                dispatched++;
                return Task.CompletedTask;
            }, fixture.Token, _ => host.AskVersionAsync(model =>
            {
                shown.SetResult(model);
                return Task.CompletedTask;
            }, fixture.Token));
            var model = await shown.Task.WaitAsync(fixture.Token);
            model.BindVisibleVoicePresenter(static () => true);
            var opening = model.AnswerByVoiceAsync(afterPlayback);
            try
            {
                if (afterPlayback)
                {
                    (await spoken.Task.WaitAsync(fixture.Token)).Should().Be("Show the local Kora version and private-storage disclosure? Option 1: Show local version. Choose one option.");
                    factory.OpenCount.Should().Be(0);
                }
                else { spoken.Task.IsCompleted.Should().BeFalse(); }
                dispatched.Should().Be(0);
                model.Completion.IsCompleted.Should().BeFalse();
            }
            finally { playback.TrySetResult(); await opening; }
            native.Transcript("Show local version");
            var answer = await model.Completion.WaitAsync(fixture.Token);
            await replyLifetime.Quiescence;
            var receipt = await run.WaitAsync(fixture.Token);
            answer.Outcome.Should().Be(HostInteractionOutcome.Answered);
            answer.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
            answer.Question.Draft!.Choices.Should().Equal("show");
            answer.Question.Key.Request.Should().Be(receipt.Request);
            receipt.Request.Origin.Should().Be(RequestOrigin.LocalUi);
            receipt.State.Should().Be(HostTaskState.Succeeded);
            dispatched.Should().Be(1);
            factory.OpenCount.Should().Be(1);
            capture.IsCaptureQuiescent.Should().BeTrue();
            native.Transcript("Show local version");
            dispatched.Should().Be(1);
        });
    }

    [Fact]
    public async Task Refused_clarification_voice_answer_exposes_accessible_recovery_and_native_input_still_completes()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var spec = LocalModelQuestionPolicy.CreateSpec(new("Describe format", []));
            var question = (await fixture.RunAsync(() => fixture.Questions.CreateAsync(
                fixture.Request, spec, fixture.Time.Now.AddMinutes(5), fixture.Token))).Question!;
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time, NullLogger<NativeQuestionViewModel>.Instance);
            using var privacy = new ActivatedVoiceRecognitionTests.FakePrivacy();
            var factory = new ActivatedVoiceRecognitionTests.FakeFactory();
            var native = new ActivatedVoiceRecognitionTests.FakeCapture();
            factory.OpenResult.SetResult(native);
            await using var capture = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance,
                privacy, factory, VoiceCaptureLimits.Default);
            var time = new ReplyUiTime { Now = fixture.Time.Now };
            await using var replies = new HostQuestionVoiceReplyService(fixture.Questions, capture, time,
                new ReplyUiDispatcher(), () => new QuestionVoiceAdmission(new("mic", "Synthetic"), 1, 1, 1),
                (_, _, _) => Task.CompletedTask, NullLogger<HostQuestionVoiceReplyService>.Instance);
            model.BindVoiceReplies(replies, static () => true);
            var window = CreateWindow(model);
            var retired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void ObserveStatus(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (string.Equals(args.PropertyName, nameof(NativeQuestionViewModel.VoiceReplyStatus), StringComparison.Ordinal)
                    && !replies.IsActive) { retired.TrySetResult(); }
            }
            try
            {
                await ShowAsync(window, model);
                await model.AnswerByVoiceAsync();
                model.PropertyChanged += ObserveStatus;
                native.Transcript("format\u0001");
                await retired.Task.WaitAsync(fixture.Token);
                await replies.Quiescence;

                var status = window.FindControl<TextBlock>("VoiceReplyStatus")!;
                status.Text.Should().Contain("not accepted").And.Contain("The microphone is closed")
                    .And.Contain("check the question's current on-screen status before answering it");
                ControlAutomationPeer.CreatePeerForElement(status)!.GetName().Should().Contain("not accepted");
                capture.IsCaptureQuiescent.Should().BeTrue();
                model.Completion.IsCompleted.Should().BeFalse();
                model.IsEditable.Should().BeTrue();
                var pending = (await fixture.Store.ReadQuestionsAsync(question.Key.Request.SessionId, fixture.Token)).Single();
                pending.Status.Should().Be(QuestionStatus.Pending);
                pending.Draft.Should().BeNull();
                pending.Key.Should().Be(question.Key);

                window.FindControl<TextBox>("AnswerInput")!.Text = "Plain text";
                window.FindControl<Button>("SubmitAnswer")!.IsEnabled.Should().BeTrue();
                await model.SubmitAsync();
                var completed = await model.Completion;
                completed.Outcome.Should().Be(HostInteractionOutcome.Answered);
                completed.Question!.Key.Should().Be(question.Key.Next());
                completed.Question.AnswerChannel.Should().Be(RequestOrigin.LocalUi);
                completed.Question.Draft!.Text.Should().Be("Plain text");
            }
            finally { model.PropertyChanged -= ObserveStatus; window.Close(); }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task External_cancellation_retires_reply_at_host_event_and_unknown_control_authority_never_opens(bool knownAuthority)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            using var privacy = new ActivatedVoiceRecognitionTests.FakePrivacy();
            var factory = new ActivatedVoiceRecognitionTests.FakeFactory();
            var native = new ActivatedVoiceRecognitionTests.FakeCapture();
            factory.OpenResult.SetResult(native);
            await using var capture = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance,
                privacy, factory, VoiceCaptureLimits.Default);
            var time = new ReplyUiTime { Now = fixture.Time.Now };
            HostQuestionVoiceReplyService? replies = null;
            using var host = new NativeQuestionHost(fixture.Store, time, NullLogger<NativeQuestionViewModel>.Instance,
                questions => replies = new(questions, capture, time, new ReplyUiDispatcher(),
                    () => new QuestionVoiceAdmission(new("mic", "Synthetic"), 1, 1, 1),
                    (_, _, _) => Task.CompletedTask, NullLogger<HostQuestionVoiceReplyService>.Instance));
            await using var replyLifetime = replies!;
            host.BindGate(static () => true);
            if (knownAuthority)
            {
                host.BindAdmissionRevision(static () => 1);
                host.BindPrivateRevision(static () => 1);
            }
            var controls = WindowsSqliteSessionWorkspaceTests.Service(fixture, new());
            host.BindWorkspace(controls);
            var shown = new TaskCompletionSource<NativeQuestionViewModel>(TaskCreationOptions.RunContinuationsAsynchronously);
            var query = new DurableVersionQuery(new(fixture.Tasks), new Kora.Application.Auditing.LoggerSecurityAuditLog(
                NullLogger<Kora.Application.Auditing.LoggerSecurityAuditLog>.Instance), NullLogger<DurableVersionQuery>.Instance);
            var dispatched = false;
            var run = query.RunAsync(RequestOrigin.LocalUi, () =>
            {
                dispatched = true;
                return Task.CompletedTask;
            }, fixture.Token, _ => host.AskVersionAsync(model =>
            {
                shown.SetResult(model);
                return Task.CompletedTask;
            }, fixture.Token));
            var model = await shown.Task;
            model.BindVisibleVoicePresenter(static () => true);
            model.CanAnswerByVoice.Should().Be(knownAuthority);
            await model.AnswerByVoiceAsync();
            capture.IsListening.Should().Be(knownAuthority);
            factory.OpenCount.Should().Be(knownAuthority ? 1 : 0);
            var delayed = native.QueueTranscript("Show local version");
            var observed = false;
            controls.WaitingTaskCancelled += _ =>
            {
                observed = true;
                capture.IsListening.Should().BeFalse();
                replyLifetime.IsActive.Should().BeFalse();
            };
            var key = model.Key;
            await controls.CancelTaskAsync(new(key.Request.SessionId, key.Request.TaskId, new(1),
                model.Question.SessionGeneration, key.QuestionId, key.Revision),
                RequestOrigin.LocalUi, static () => true, fixture.Token);
            observed.Should().BeTrue();
            delayed();
            await replyLifetime.Quiescence;
            (await run).State.Should().Be(HostTaskState.Cancelled);
            dispatched.Should().BeFalse();
            model.Question.Status.Should().Be(QuestionStatus.Cancelled);
        });
    }

    [Fact]
    public async Task Exact_voice_controls_have_accessible_state_countdown_cancel_and_timeout_preserves_native_question()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            var model = await CreateModelAsync(fixture, static () => true);
            using var privacy = new ActivatedVoiceRecognitionTests.FakePrivacy();
            var factory = new ActivatedVoiceRecognitionTests.FakeFactory();
            factory.OpenResult.SetResult(new ActivatedVoiceRecognitionTests.FakeCapture());
            await using var capture = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance,
                privacy, factory, VoiceCaptureLimits.Default);
            var time = new ReplyUiTime { Now = fixture.Time.Now };
            await using var replies = new HostQuestionVoiceReplyService(fixture.Questions, capture, time,
                new ReplyUiDispatcher(), () => new QuestionVoiceAdmission(new("mic", "Synthetic"), 1, 1, 1),
                (_, _, _) => Task.CompletedTask, NullLogger<HostQuestionVoiceReplyService>.Instance);
            model.BindVoiceReplies(replies, static () => true);
            var window = CreateWindow(model);
            try
            {
                await ShowAsync(window, model);
                var answer = window.FindControl<Button>("AnswerByVoice")!;
                var cancel = window.FindControl<Button>("CancelReply")!;
                var status = window.FindControl<TextBlock>("VoiceReplyStatus")!;
                ControlAutomationPeer.CreatePeerForElement(answer)!.GetName().Should().Contain("exact foreground question");
                ControlAutomationPeer.CreatePeerForElement(cancel)!.GetName().Should().Contain("close microphone");
                answer.IsEnabled.Should().BeTrue();
                answer.Focus().Should().BeTrue();
                await model.AnswerByVoiceAsync();
                capture.IsListening.Should().BeTrue();
                status.Text.Should().Contain("Awaiting reply").And.Contain("15 seconds");
                ControlAutomationPeer.CreatePeerForElement(status)!.GetName().Should().Contain("Awaiting reply");
                cancel.IsEnabled.Should().BeTrue();
                cancel.Focus().Should().BeTrue();
                time.Now += TimeSpan.FromSeconds(15);
                time.Timer!.Tick();
                await replies.Quiescence;
                capture.IsListening.Should().BeFalse();
                model.IsEditable.Should().BeTrue();
                model.Completion.IsCompleted.Should().BeFalse();
                status.Text.Should().Contain("timed out").And.Contain("question remains answerable");
                window.FindControl<Button>("CancelQuestion")!.IsEnabled.Should().BeTrue();
                window.FocusManager!.GetFocusedElement().Should().NotBeSameAs(answer);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Native_cancel_and_duplicate_presenters_stop_capture_without_cancelling_or_retargeting_question()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            var model = await CreateModelAsync(fixture, static () => true);
            using var privacy = new ActivatedVoiceRecognitionTests.FakePrivacy();
            var factory = new ActivatedVoiceRecognitionTests.FakeFactory();
            var native = new ActivatedVoiceRecognitionTests.FakeCapture();
            factory.OpenResult.SetResult(native);
            await using var capture = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance,
                privacy, factory, VoiceCaptureLimits.Default);
            await using var replies = new HostQuestionVoiceReplyService(fixture.Questions, capture, fixture.Time,
                new ReplyUiDispatcher(), () => new QuestionVoiceAdmission(new("mic", "Synthetic"), 1, 1, 1),
                (_, _, _) => Task.CompletedTask, NullLogger<HostQuestionVoiceReplyService>.Instance);
            model.BindVoiceReplies(replies, static () => true);
            var window = CreateWindow(model);
            QuestionWindow? duplicate = null;
            try
            {
                await ShowAsync(window, model);
                await model.AnswerByVoiceAsync();
                var old = native.QueueTranscript("Show local version");
                var cancel = window.FindControl<Button>("CancelReply")!;
                cancel.Focus().Should().BeTrue();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                capture.IsListening.Should().BeFalse();
                old();
                await replies.Quiescence;
                model.Completion.IsCompleted.Should().BeFalse();
                duplicate = CreateWindow(model);
                await ShowAsync(duplicate, model);
                model.HasPendingOperation.Should().BeFalse();
                model.CanAnswerByVoice.Should().BeFalse();
                await model.AnswerByVoiceAsync();
                factory.OpenCount.Should().Be(1);
                (await fixture.Store.ReadQuestionsAsync(fixture.Request.SessionId, fixture.Token)).Single().Status.Should().Be(QuestionStatus.Pending);
            }
            finally { duplicate?.Close(); window.Close(); }
        });
    }

    private sealed class ReplyUiDispatcher : IUiDispatcher
    {
        public Task InvokeAsync(Func<Task> action) => action();
        public void Post(Action action) => action();
    }

    private sealed class ReplyUiTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public ReplyUiTimer? Timer { get; private set; }
        public override DateTimeOffset GetUtcNow() => Now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Timer = new(() => callback(state));
            return Timer;
        }
        internal sealed class ReplyUiTimer(Action tick) : ITimer
        {
            public void Tick() => tick();
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
