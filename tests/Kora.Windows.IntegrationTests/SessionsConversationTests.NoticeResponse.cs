using System.Reflection;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application;
using Kora.Application.Dependencies;
using Kora.Application.Interaction;
using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Providers;
using Kora.Core.Voice;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false, false, "valid")]
    [InlineData(true, false, "valid")]
    [InlineData(false, true, "valid")]
    [InlineData(false, false, "voice")]
    [InlineData(false, false, "valid", true)]
    [InlineData(false, false, "voice", true)]
    [InlineData(false, false, "multiple")]
    [InlineData(false, false, "output-choice")]
    [InlineData(false, false, "foreign-session")]
    [InlineData(false, false, "foreign-task")]
    [InlineData(false, false, "foreign-question")]
    [InlineData(false, false, "generation")]
    [InlineData(false, false, "channel")]
    [InlineData(false, false, "ledger")]
    [InlineData(false, false, "question")]
    [InlineData(false, false, "expired")]
    [InlineData(false, false, "close")]
    [InlineData(false, false, "private")]
    [InlineData(false, false, "input")]
    [InlineData(false, false, "editor")]
    [InlineData(false, false, "source-close")]
    [InlineData(false, false, "capture")]
    public async Task BrokerNoticeGestureOpensSameCanonicalQuestionAndOnlyRealAnswerResumesOriginalTask(
        bool text, bool cancel, string fault, bool ordinary = false)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            if (ordinary)
            {
                await f.RunAsync(() =>
                {
                    new Kora.Application.Configuration.LocalProviderProfilePreferences(f.Paths)
                        .Save(new(ProviderService.Local, [HandoffCatalogue.Local]));
                    return Task.CompletedTask;
                });
            }
            // Production-composed buffered evidence does not mask the window activation ordering below.
            using var native = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true, bufferedEvidence: true);
            await native.InitializeAsync();
            await using var transport = new QuestionTransport(text, multiple: fault is "multiple",
                interactive: ordinary, time: f.Time);
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(f, adapter: adapter,
                localRequestCatalogue: ordinary ? new HandoffCatalogue(f) : null);
            await using var broker = new LocalEventBroker(
                new AuthorityLocalEventSource(f.Store, composed.Access, native.CreateMaintenance(), new(), f.Time),
                new LocalEventStateStore(f.Paths), composed.Access, f.Time, native.Audit, NullLogger<LocalEventBroker>.Instance);
            var model = new SessionsViewModel(composed.Workspace, native.Evidence, composed.Access,
                NullLogger<SessionsViewModel>.Instance, broker, conversation: composed.Conversation);
            model.BindCompletionNotices(native.Main);
            HostQuestionVoiceReplyService? replies = null;
            using var host = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance, questions =>
                replies = new(questions, native.Voice, f.Time, new AvaloniaUiDispatcher(),
                    () => new QuestionVoiceAdmission(new("fixture-synthetic-microphone", "Synthetic fixture microphone"), 1, 1, 1),
                    (_, _, _) => Task.CompletedTask, NullLogger<HostQuestionVoiceReplyService>.Instance));
            host.BindPrivateRevision(() => composed.Access.ControlRevision);
            using var controller = new QuestionWindowController(native.Main, host, native.VersionQuery,
                new AssemblyApplicationInfo(), new(NullLogger<NativeDetailRenderer>.Instance),
                () => composed.Access.CanControl, NullLogger<QuestionWindowController>.Instance,
                () => composed.Access.ControlRevision);
            host.BindWorkspace(composed.Workspace);
            var owner = new ChatTestWindow(model);
            model.QuestionPresenter = (request, generation, spec, expiry, live, token) =>
                controller.AskConversationAsync(owner, request, generation, spec, expiry, live, token);
            model.ConversationNoticeQuestion = controller.CaptureConversationNoticeQuestion;
            var shown = new TaskCompletionSource<QuestionWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<QuestionWindow>((window, _) => shown.TrySetResult(window));
            owner.ShowActivity();
            Task operation = Task.CompletedTask;
            QuestionWindow? questionWindow = null;
            NativeQuestionViewModel? state = null;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "Original task needing an exact clarification";
                if (fault is "output-choice") { model.TaskOutputMode = TaskResponseMode.VoiceOnly; }
                if (ordinary)
                {
                    owner.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    operation = owner.Chat.Operation;
                }
                else { operation = model.SubmitConversationWithClarificationAsync(); }
                await (await Task.WhenAny(shown.Task, operation).WaitAsync(f.Token));
                shown.Task.IsCompletedSuccessfully.Should().BeTrue(model.ConversationStatus);
                questionWindow = await shown.Task;
                // The platform activates a shown window in a later dispatcher job, and activation starts the question's
                // own target refresh. Focus capture requires that operation to have settled (NativeQuestionHost.CaptureFocusEligibility).
                await QuestionWindowActivated(questionWindow, f.Token);
                // Inspect the existing controller-owned state without adding a production test accessor.
                state = (NativeQuestionViewModel)typeof(QuestionWindowController)
                    .GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
                await NoticeQuestionReady(state, f.Token);
                var canonical = state.Question;
                var request = canonical.Key.Request;
                if (fault is "multiple")
                {
                    canonical.Spec.Kind.Should().Be(QuestionKind.MultipleChoice);
                    canonical.Spec.Minimum.Should().Be(1);
                    canonical.Spec.Maximum.Should().Be(2);
                }
                var selected = model.SelectedSessionRecord;
                owner.Activate();
                model.CanRefreshWork.Should().BeTrue("the original task's wait must not block notice observation");
                var navigation = model.CaptureNavigationEligibility();
                var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void NoticeObserved(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (model.LocalEvents.Any(item => item.Event.Source == LocalEventSource.ConversationQuestion
                        && item.Event.SessionId == canonical.Key.Request.SessionId
                        && item.Event.TaskId == canonical.Key.Request.TaskId
                        && item.Event.SubjectId == canonical.Key.QuestionId.Value
                        && item.Event.SourceRevision == canonical.Key.Revision.Value))
                    { observed.TrySetResult(); }
                }
                model.PropertyChanged += NoticeObserved;
                try
                {
                    await model.RefreshWorkAsync();
                    // A passive refresh may already own observation; its task is not joined by another refresh call.
                    NoticeObserved(null, new(null));
                    await Task.WhenAny(observed.Task, operation).WaitAsync(f.Token);
                    observed.Task.IsCompletedSuccessfully.Should().BeTrue(model.ConversationStatus);
                }
                finally { model.PropertyChanged -= NoticeObserved; }
                model.LocalEvents.Should().ContainSingle(model.LocalEventStatus + " | " + model.WorkStatus
                    + " | " + model.ConversationStatus + " | navigation current: " + navigation());
                var notice = model.LocalEvents.Single();
                notice.Event.Source.Should().Be(LocalEventSource.ConversationQuestion);
                notice.Event.SubjectId.Should().Be(canonical.Key.QuestionId.Value);
                model.SelectLocalEvent(notice);
                model.CanAnswerConversationNotice.Should().BeFalse("the exact notice must be reviewed first");
                await model.ReviewLocalEventAsync();
                model.Detail.Should().Contain(request.SessionId.Value.ToString("D"))
                    .And.Contain(canonical.Key.QuestionId.Value.ToString("D")).And.NotContain("Which format?");
                model.CanAnswerConversationNotice.Should().BeTrue();
                model.CanEnableCompletionNotices.Should().BeFalse();
                native.Main.CompletionNoticeStatus.Should().Contain("Off");
                var tasks = f.Count("host_tasks");
                var questions = f.Count("host_questions");
                var activations = 0;
                string? closedStatus = null;
                questionWindow.Activated += (_, _) => activations++;
                var acceptedGesture = fault is "valid" or "voice" or "multiple" or "output-choice";
                if (!acceptedGesture)
                {
                    model.ConversationNoticeQuestion = target =>
                    {
                        if (fault is "capture") { throw new InvalidOperationException("Synthetic unavailable native capture"); }
                        var nativeTarget = fault switch
                        {
                            "foreign-session" => target with { SessionId = HostRequest.Create(RequestOrigin.LocalUi).SessionId },
                            "foreign-task" => target with { TaskId = HostRequest.Create(RequestOrigin.LocalUi).TaskId },
                            "foreign-question" => target with { SubjectId = Guid.NewGuid() },
                            "generation" => target with { Generation = target.Generation + 1 },
                            "channel" => target with { Origin = RequestOrigin.ActivatedVoice },
                            _ => target,
                        };
                        var captured = controller.CaptureConversationNoticeQuestion(nativeTarget);
                        return captured is null ? null : new NoticeFocusRace(captured, async () =>
                        {
                            switch (fault)
                            {
                                case "ledger":
                                    await broker.ExecuteNativeAsync(new(LocalEventOperation.Defer, target.Id, target.Revision),
                                        () => true, f.Token);
                                    break;
                                case "question":
                                    state.Edit(new(["option-0"]));
                                    await state.SaveDraftAsync();
                                    break;
                                case "expired": f.Time.Now = canonical.ExpiresAt; break;
                                case "close": questionWindow.Close(); break;
                                case "private": composed.Access.ControlRevision++; composed.Access.CanControl = false; break;
                                case "input": native.Main.CommandText = "independent input"; break;
                                case "editor": native.Main.BindRetainedAnswerReadDecisionGate(() => false); break;
                                case "source-close":
                                    owner.ClosePrivate();
                                    closedStatus = model.Status;
                                    closedStatus.Should().Be("Sessions closed. Anything already in progress may still have finished.");
                                    break;
                            }
                        });
                    };
                }
                owner.UpdateLayout();
                var openQuestion = owner.GetVisualDescendants().OfType<Button>().Single(item => item.Name is "OpenNoticeQuestion"
                    && item.DataContext is SessionsViewModel.ChatNotice row && row.Source.Event.SubjectId == canonical.Key.QuestionId.Value);
                openQuestion.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await owner.Chat.Operation;
                if (!acceptedGesture)
                {
                    if (closedStatus is not null)
                    {
                        model.Status.Should().Be(closedStatus, "refused late notice feedback cannot replace closed presentation");
                        model.LocalEvents.Should().BeEmpty();
                        model.SelectedLocalEvent.Should().BeNull();
                        model.Detail.Should().BeEmpty();
                        model.CanAnswerConversationNotice.Should().BeFalse();
                    }
                    else { model.Status.Should().Be("Kora could not open that notice. The cause is unknown. Refresh the session, select the current notice and review it. No question was answered."); }
                    activations.Should().Be(0, "a refused gesture must not activate any question presenter");
                    transport.Requests.Should().ContainSingle();
                    f.Count("host_tasks").Should().Be(tasks);
                    f.Count("host_questions").Should().Be(questions);
                    (await f.Store.ReadQuestionsAsync(request.SessionId, f.Token)).Should()
                        .NotContain(item => item.Status == QuestionStatus.Answered);
                    (await f.Store.ReadConversationMessageAsync(request.SessionId, request.RequestId, f.Token))!
                        .AssistantResponse.Should().BeNull();
                    f.Count("scoped_grants").Should().Be(0);
                    native.Voice.StartCalls.Should().Be(0);
                    native.Voice.ReplyCalls.Should().Be(0);
                    native.Main.IsSpeaking.Should().BeFalse();
                    return;
                }
                model.Status.Should().BeEmpty("opening the original question is routine");
                questionWindow.IsActive.Should().BeTrue();
                state.Question.Should().BeSameAs(canonical);
                model.SelectedSessionRecord.Should().Be(selected);
                state.Completion.IsCompleted.Should().BeFalse();
                operation.IsCompleted.Should().BeFalse();
                transport.Requests.Should().ContainSingle();
                f.Count("host_tasks").Should().Be(tasks);
                f.Count("host_questions").Should().Be(questions);
                f.Count("scoped_grants").Should().Be(0);
                native.Voice.StartCalls.Should().Be(0);
                native.Voice.ReplyCalls.Should().Be(0);
                native.Main.IsSpeaking.Should().BeFalse();
                native.Main.TaskResponseMode.Should().BeNull();
                native.Main.DefaultResponseMode.Should().Be(ResponseOutputMode.Hybrid);
                model.TaskOutputMode.Should().Be(fault is "output-choice" ? TaskResponseMode.VoiceOnly : TaskResponseMode.Inherit);
                model.CanAnswerConversationNotice.Should().BeFalse("the gesture is not a reusable answer capability");
                if (cancel) { await state.CancelAsync(); }
                else if (fault is "voice")
                {
                    state.CanAnswerByVoice.Should().BeTrue();
                    await state.AnswerByVoiceAsync();
                    native.Voice.ReplyCalls.Should().Be(1, state.VoiceReplyStatus);
                    await native.Voice.ReplyStarted.Task.WaitAsync(f.Token);
                    native.Voice.PublishTranscript("Detailed");
                    await replies!.Quiescence;
                }
                else
                {
                    if (text) { questionWindow.FindControl<TextBox>("AnswerInput")!.Text = "Fresh original user answer"; }
                    else { state.Edit(new(fault is "multiple" ? ["option-0", "option-1"] : ["option-1"])); }
                    await state.SubmitAsync();
                }
                await operation;
                var receipt = await state.Completion;
                receipt.Outcome.Should().Be(cancel ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Answered);
                var stored = (await f.Store.ReadQuestionsAsync(request.SessionId, f.Token)).Single();
                stored.Should().BeEquivalentTo(receipt.Question);
                var message = await f.Store.ReadConversationMessageAsync(request.SessionId, request.RequestId, f.Token);
                message!.Request.Should().Be(request);
                message.Outcome.Should().Be(cancel ? ModelTurnOutcome.Denied : ModelTurnOutcome.Succeeded, model.ConversationStatus);
                (message.AssistantResponse?.Body).Should().Be(cancel ? null : "Genuine final response after exact clarification");
                transport.Requests.Should().HaveCount(cancel ? 1 : ordinary ? 3 : 2);
                if (!cancel)
                {
                    var answer = transport.Requests[^1].Messages.OfType<ModelQuestionAnswerMessage>().Single();
                    answer.Question.Question.Prompt.Should().Be(canonical.Spec.Text);
                    answer.Answer.Should().BeEquivalentTo(stored.Draft);
                    answer.Answer.Choices.Should().Equal(text ? [] : fault is "multiple" ? ["option-0", "option-1"] : ["option-1"]);
                    answer.Channel.Should().Be(fault is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                }
                state.Edit(new(["option-0"]));
                await state.SubmitAsync();
                transport.Requests.Should().HaveCount(cancel ? 1 : ordinary ? 3 : 2);
                await state.OperationQuiescence;
                composed.Turns.IsQuiescent.Should().BeTrue();
                await model.RefreshWorkAsync();
                model.LocalEvents.Should().NotContain(item => item.Event.Source == LocalEventSource.ConversationQuestion);
                native.Main.CompletionNoticeStatus.Should().Contain("Off");
                native.Main.IsSpeaking.Should().BeFalse();
                native.Main.TaskResponseMode.Should().BeNull();
                native.Main.DefaultResponseMode.Should().Be(ResponseOutputMode.Hybrid);
                f.Count("host_tasks").Should().Be(tasks);
                f.Count("host_questions").Should().Be(questions);
                f.Count("scoped_grants").Should().Be(0);
            }
            finally
            {
                controller.Dispose();
                questionWindow?.Close();
                await operation;
                if (state is not null) { await state.OperationQuiescence; }
                if (replies is not null) { await replies.DisposeAsync(); }
                owner.ClosePrivate();
            }
        });
    }

    private sealed class NoticeFocusRace(IPendingQuestionFocus inner, Func<Task> change) : IPendingQuestionFocus
    {
        public async Task<bool> FocusAsync(Func<bool> isAdmitted)
        {
            await change();
            return await inner.FocusAsync(isAdmitted);
        }
    }

    private static async Task QuestionWindowActivated(QuestionWindow window, CancellationToken token)
    {
        var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Activated(object? sender, EventArgs args) => activated.TrySetResult();
        window.Activated += Activated;
        try
        {
            if (window.IsActive) { activated.TrySetResult(); }
            await activated.Task.WaitAsync(token);
        }
        finally { window.Activated -= Activated; }
    }

    private static async Task NoticeQuestionReady(NativeQuestionViewModel state, CancellationToken token)
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (state.IsEditable && !state.HasPendingOperation) { ready.TrySetResult(); }
        }
        state.PropertyChanged += Changed;
        try { Changed(null, new(null)); await ready.Task.WaitAsync(token); }
        finally { state.PropertyChanged -= Changed; }
    }
}
