using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Voice;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public async Task CompactAttentionSelectsTheExactSessionBeforeItsApprovalAndRetainsIndependentQuestions()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var first = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            var second = f.Request.SessionId;
            await using var composed = new Composition(f);
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await native.InitializeAsync();
            var model = composed.Model;
            using var host = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            host.BindWorkspace(composed.Workspace);
            host.BindAdmissionRevision(static () => 1);
            host.BindPrivateRevision(() => composed.Access.ControlRevision);
            host.BindCallObservation(static () => new(1, Kora.Core.Communication.CallState.Clear, false,
                Kora.Core.Communication.CallAwareSettings.Default));
            using var controller = new QuestionWindowController(native.Main, host, native.VersionQuery,
                new Kora.Application.AssemblyApplicationInfo(() => "session-attention-fixture"),
                new(NullLogger<NativeDetailRenderer>.Instance), static () => true,
                NullLogger<QuestionWindowController>.Instance, () => composed.Access.ControlRevision);
            var owner = new ResponseWindow(native.Main);
            owner.AttachSessions(model, new SessionsPresentationOwner(model), static () => { });
            controller.BindSessionWorkbench(owner);
            owner.ShowSessions(false);
            owner.Activate();
            var extraWindows = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<QuestionWindow>((_, _) => extraWindows++);
            Task<Kora.Application.Hosting.ConversationQuestionPresentation>? ordinary = null;
            Task<HostInteractionDecision>? approval = null;
            NativeQuestionViewModel? firstQuestion = null;
            NativeQuestionViewModel? secondQuestion = null;
            try
            {
                await owner.SessionView.Operation;
                await model.RefreshAsync();
                var firstEntry = model.Sessions.Single(entry => entry.Authority.SessionId == first);
                var secondEntry = model.Sessions.Single(entry => entry.Authority.SessionId == second);
                await model.OpenAsync(firstEntry);
                model.ComposerBody = "Unsent text belonging only to A";
                var composer = owner.SessionView.FindControl<TextBox>("SessionComposer")!;
                composer.Focus().Should().BeTrue();
                var focused = owner.FocusManager!.GetFocusedElement();
                var stack = owner.FindControl<StackPanel>("InlineQuestions")!;

                async Task Dispatch(HostRequest request)
                {
                    using var activity = Kora.Core.Diagnostics.HostActivity.BeginRoot(request,
                        Kora.Core.Diagnostics.HostActivityLayer.Desktop, Kora.Core.Diagnostics.HostOperation.Request);
                    var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
                    await f.Store.RetainConversationMessageAsync(request, new(1), 1, "Exact attention fixture request", static () => true, f.Token);
                    await f.Store.BeginConversationExecutionAsync(request, provenance, 1, static () => true, f.Token);
                }
                var ordinaryRequest = WindowsSqliteConversationTests.Fresh(first);
                await Dispatch(ordinaryRequest);
                async Task<ConversationQuestionPresentation> AskOrdinary()
                {
                    using var activity = Kora.Core.Diagnostics.HostActivity.BeginRoot(ordinaryRequest,
                        Kora.Core.Diagnostics.HostActivityLayer.Desktop, Kora.Core.Diagnostics.HostOperation.Request);
                    return await controller.AskConversationAsync(null, ordinaryRequest, new(1),
                        LocalModelQuestionPolicy.CreateSpec(new("Which option for A?", ["Option A", "Option B"])),
                        f.Time.Now.AddMinutes(5), static () => true, f.Token);
                }
                var firstShown = new TaskCompletionSource<QuestionView>(TaskCreationOptions.RunContinuationsAsynchronously);
                stack.Children.CollectionChanged += (_, args) =>
                {
                    if (args.NewItems is { Count: 1 } && args.NewItems[0] is QuestionView view
                        && view.State.Key.Request.SessionId == first) { firstShown.TrySetResult(view); }
                };
                ordinary = AskOrdinary();
                var firstView = await firstShown.Task.WaitAsync(TimeSpan.FromSeconds(5), f.Token);
                firstQuestion = firstView.State;
                await firstView.Operation;
                owner.FocusManager.GetFocusedElement().Should().BeSameAs(focused, "passive question arrival cannot steal the composer's focus");

                var approvalIntent = WindowsSqliteConversationTests.Fresh(second);
                await Dispatch(approvalIntent);
                var approvalRequest = new HostRequest(approvalIntent.RequestId, approvalIntent.SessionId,
                    approvalIntent.TaskId, approvalIntent.Origin, new(Guid.NewGuid()));
                var proposal = new Kora.Core.Authorization.HostOperationProposal(approvalRequest, new(Guid.NewGuid()), new(1),
                    Kora.Application.Screen.ScreenToolPermissionPolicy.CreateBinding(Kora.Core.Tools.ScreenTools.Monitors,
                        ModelProviderIdentity.Ollama), Kora.Core.Authorization.HostOperationEffect.BoundedRead, f.Time.Now.AddMinutes(5));
                var attention = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void Attention(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (model.NeedsAttention(second)) { attention.TrySetResult(); }
                }
                model.PropertyChanged += Attention;
                async Task<HostInteractionDecision> AskApproval()
                {
                    using var activity = Kora.Core.Diagnostics.HostActivity.BeginRoot(approvalRequest,
                        Kora.Core.Diagnostics.HostActivityLayer.Desktop, Kora.Core.Diagnostics.HostOperation.Request);
                    return await controller.RequestScreenToolPermissionAsync(null, proposal, new(1), static () => true, f.Token);
                }
                try
                {
                    approval = AskApproval();
                    await attention.Task.WaitAsync(TimeSpan.FromSeconds(5), f.Token);
                }
                finally { model.PropertyChanged -= Attention; }
                model.SelectedSessionRecord.Should().Be(firstEntry);
                model.ComposerBody.Should().Be("Unsent text belonging only to A");
                owner.IsExpanded.Should().BeFalse();
                owner.FocusManager.GetFocusedElement().Should().BeSameAs(focused);
                stack.Children.OfType<QuestionView>().Should().ContainSingle().Which.Should().Be(firstView);
                approval.IsCompleted.Should().BeFalse();
                ordinary.IsCompleted.Should().BeFalse();
                (await f.Store.ReadQuestionsAsync(first, f.Token)).Should().ContainSingle();
                (await f.Store.ReadQuestionsAsync(second, f.Token)).Should().ContainSingle();
                model.AttentionSummary.Should().Contain("Test conversation: permission needed");
                extraWindows.Should().Be(0, "the null-owner tool route must join the existing compact chat");
                var compactAction = owner.FindControl<Button>("CompactAttention")!;
                var expandedAction = owner.SessionView.FindControl<Button>("OpenAttentionSession")!;
                compactAction.IsEffectivelyVisible.Should().BeTrue();
                expandedAction.IsEffectivelyVisible.Should().BeFalse();

                await model.OpenNextAttentionAsync();
                model.SelectedSessionRecord.Should().Be(secondEntry);
                var secondView = stack.Children.OfType<QuestionView>().Should().ContainSingle().Subject;
                secondQuestion = secondView.State;
                await secondView.Operation;
                secondQuestion.Key.Request.Should().Be(approvalRequest);
                firstView.IsPresented.Should().BeFalse();
                firstQuestion.IsEditable.Should().BeFalse();
                await firstQuestion.CancelAsync();
                firstQuestion.Completion.IsCompleted.Should().BeFalse("another session cannot answer or cancel A");

                secondQuestion.Edit(new(["once"]));
                secondView.FindControl<Button>("ReviewQuestion")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await secondView.InteractionOperation;
                secondQuestion.CanSubmit.Should().BeTrue(secondQuestion.Status);
                owner.IsExpanded.Should().BeFalse("the exact native review remains readable in compact chat");
                await model.OpenAsync(firstEntry);
                model.ComposerBody.Should().Be("Unsent text belonging only to A");
                secondView.IsPresented.Should().BeFalse();
                secondQuestion.IsEditable.Should().BeFalse();
                secondView.FindControl<TextBox>("ExactReview")!.Text.Should().BeNullOrEmpty();
                await secondQuestion.SubmitAsync();
                secondQuestion.Completion.IsCompleted.Should().BeFalse();
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();

                owner.ShowSessions(expanded: true);
                compactAction.IsEffectivelyVisible.Should().BeFalse();
                expandedAction.IsEffectivelyVisible.Should().BeTrue();
                expandedAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await owner.SessionView.Operation;
                model.SelectedSessionRecord.Should().Be(secondEntry);
                owner.ShowSessions(expanded: false);
                await secondView.Operation;
                secondQuestion.CanSubmit.Should().BeFalse("selection cannot renew the retired exact review");
                secondQuestion.Edit(new(["once"]));
                secondView.FindControl<Button>("ReviewQuestion")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await secondView.InteractionOperation;
                await secondQuestion.SubmitAsync();
                (await approval.WaitAsync(TimeSpan.FromSeconds(5), f.Token)).Outcome.Should().Be(HostInteractionOutcome.Consumed);
                (await f.Store.ReadGrantsAsync(f.Token)).Should().ContainSingle();
                await model.OpenAsync(firstEntry);
                await firstView.Operation;
                firstQuestion.Edit(new(["option-0"]));
                firstQuestion.CanSubmit.Should().BeTrue(firstQuestion.Status);
                await firstQuestion.SubmitAsync();
                firstQuestion.Completion.IsCompleted.Should().BeTrue(firstQuestion.Status);
                (await ordinary.WaitAsync(TimeSpan.FromSeconds(5), f.Token)).Completed!.Outcome.Should().Be(HostInteractionOutcome.Answered);
                model.ComposerBody.Should().Be("Unsent text belonging only to A");
                owner.IsExpanded.Should().BeFalse();
            }
            finally
            {
                firstQuestion?.Close("Owned test question retired.");
                secondQuestion?.Close("Owned test approval retired.");
                controller.Dispose();
                if (ordinary is not null) { await ordinary; }
                if (approval is not null) { await approval; }
                owner.Close();
            }
        });
    }

    [Theory]
    [InlineData(false, false, false, "none")]
    [InlineData(false, false, true, "none")]
    [InlineData(false, true, false, "none")]
    [InlineData(false, true, true, "none")]
    [InlineData(true, false, false, "none")]
    [InlineData(true, false, true, "none")]
    [InlineData(true, true, false, "none")]
    [InlineData(true, true, true, "none")]
    [InlineData(false, false, false, "control")]
    [InlineData(true, true, false, "privacy")]
    [InlineData(false, true, false, "close")]
    [InlineData(true, false, false, "expiry")]
    [InlineData(false, false, false, "ordinary")]
    [InlineData(true, false, false, "ordinary")]
    [InlineData(false, false, false, "ordinary", true)]
    [InlineData(false, false, false, "ordinary", false, true)]
    [InlineData(true, false, false, "ordinary", false, true)]
    [InlineData(false, false, false, "ordinary", true, true, true)]
    public async Task OriginalQuestionSurvivesSessionSwitchAndRetainsOnlyItsOwnGenuineOutcome(
        bool compact, bool readOnly, bool cancel, string retirement, bool primary = false, bool form = false, bool spokenForm = false)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var originalSession = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            var ordinary = retirement is "ordinary";
            if (ordinary)
            {
                await f.RunAsync(() =>
                {
                    new Kora.Application.Configuration.LocalProviderProfilePreferences(f.Paths)
                        .Save(new(Kora.Core.Providers.ProviderService.Local, [HandoffCatalogue.Local]));
                    return Task.CompletedTask;
                });
            }
            await using var transport = new QuestionTransport(false, readOnly, interactive: ordinary, time: f.Time, form: form);
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(f, adapter: adapter,
                localRequestCatalogue: ordinary ? new HandoffCatalogue(f) : null);
            using var native = spokenForm ? new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true, bufferedEvidence: true) : null;
            if (native is not null) { await native.InitializeAsync(); }
            HostQuestionVoiceReplyService? replies = null;
            using var host = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance,
                questions =>
                {
                    if (native is null) { return null; }
                    replies = new(questions, native.Voice, f.Time, new AvaloniaUiDispatcher(),
                        () => new QuestionVoiceAdmission(new("fixture-synthetic-microphone", "Synthetic fixture microphone"), 1, 1, 1),
                        (_, _, _) => Task.CompletedTask, NullLogger<HostQuestionVoiceReplyService>.Instance);
                    return replies;
                });
            host.BindGate(static () => true);
            host.BindAdmissionRevision(static () => 1);
            host.BindPrivateRevision(static () => 1);
            var model = composed.Model;
            var presentation = new SessionsPresentationOwner(model);
            var workspace = compact || primary ? null : new ChatTestWindow(model, presentation);
            var compactWindow = compact && !primary ? new CompactSessionWindow(model, presentation) : null;
            var interaction = primary ? new SessionInteractionView { DataContext = model } : null;
            Window owner = workspace ?? (Window?)compactWindow ?? new Window { Content = interaction };
            var displayed = new TaskCompletionSource<NativeQuestionViewModel>(TaskCreationOptions.RunContinuationsAsynchronously);
            QuestionWindow? questionWindow = null;
            model.QuestionPresenter = async (request, generation, spec, expiry, admitted, token) =>
                await Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    try
                    {
                        return await host.AskConversationAsync(request, generation, spec, expiry, admitted, async state =>
                        {
                            questionWindow = new(state, new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                            questionWindow.Show(owner);
                            await state.OperationQuiescence;
                            displayed.TrySetResult(state);
                        }, token);
                    }
                    finally { questionWindow?.Close(); }
                });
            owner.Show();
            Task? operation = null;
            try
            {
                await model.RefreshAsync();
                var original = model.Sessions.Single(entry => entry.Authority.SessionId == originalSession);
                var other = model.Sessions.Single(entry => entry.Authority.SessionId != originalSession);
                await model.SelectAsync(original);
                await model.ReadConversationAsync();
                model.ComposerBody = "Original request requiring an exact answer";
                if (ordinary)
                {
                    var surface = (Control?)interaction ?? (Control?)workspace?.Chat ?? owner;
                    surface.FindControl<Button>("SubmitConversationWithClarification").Should().BeNull();
                    surface.FindControl<Button>("SubmitReadOnlyWithClarification").Should().BeNull();
                    surface.FindControl<Button>(compactWindow is null ? "SubmitMessage" : "SubmitConversation")!
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    operation = workspace?.Chat.Operation ?? compactWindow?.ConversationOperation ?? interaction!.Operation;
                }
                else
                {
                    operation = readOnly ? model.SubmitReadOnlyWithClarificationAsync()
                        : model.SubmitConversationWithClarificationAsync();
                }
                await (await Task.WhenAny(displayed.Task, operation).WaitAsync(f.Token));
                displayed.Task.IsCompletedSuccessfully.Should().BeTrue(model.ConversationStatus);
                var state = await displayed.Task;
                var question = state.Question;
                model.CanRead.Should().BeTrue("the dispatched question must not occupy the management UI");
                model.ComposerBody.Should().BeEmpty("the original request was already retained and dispatched");
                model.ComposerBody = "new unsent text in the original conversation";
                await model.SelectAsync(other);
                model.SelectedSessionRecord.Should().Be(other);
                await model.ReadConversationAsync();
                model.ComposerBody = "independent unsent text in the active conversation";
                await state.OperationQuiescence;
                state.Question.Key.Should().Be(question.Key);
                state.Question.Spec.Matches(question.Spec).Should().BeTrue();
                state.Question.ExpiresAt.Should().Be(question.ExpiresAt);
                state.Question.SessionGeneration.Should().Be(question.SessionGeneration);
                state.IsEditable.Should().BeTrue();
                if (!ordinary) { model.CanSubmitConversationWithClarification.Should().BeFalse("the original singleton question is still owned"); }
                if (retirement is not ("none" or "ordinary"))
                {
                    switch (retirement)
                    {
                        case "control": composed.Access.ControlRevision++; break;
                        case "privacy": composed.Access.CanInspect = false; break;
                        case "close": model.Close(); break;
                        case "expiry": f.Time.Now = question.ExpiresAt; break;
                        default: throw new InvalidOperationException("Unknown test retirement.");
                    }
                    state.RefreshEligibility();
                    state.IsEditable.Should().BeFalse();
                    state.Edit(new(["option-1"]));
                    await state.SubmitAsync();
                    await operation;
                    var originalRecord = (await f.Store.ReadConversationPageAsync(originalSession, null, 25, f.Token)).Messages.Single();
                    originalRecord.AssistantResponse.Should().BeNull();
                    (await f.Store.ReadQuestionsAsync(originalSession, f.Token)).Single().Status.Should().NotBe(QuestionStatus.Answered);
                    transport.Requests.Should().HaveCount(readOnly ? 2 : 1, "retired questions cannot resume the provider");
                    model.ComposerBody.Should().Be(string.Equals(retirement, "expiry", StringComparison.Ordinal)
                        ? "independent unsent text in the active conversation" : string.Empty);
                    f.Count("scoped_grants").Should().Be(0);
                    return;
                }
                await state.ReviewAsync();
                if (cancel) { await state.CancelAsync(); }
                else
                {
                    if (form)
                    {
                        state.Question.Spec.Kind.Should().Be(QuestionKind.Form);
                        var panel = questionWindow!.FindControl<StackPanel>("ChoicePanel")!;
                        panel.Children.OfType<TextBox>().Single().Text = "Readers";
                        if (spokenForm)
                        {
                            state.CanEditFieldByVoice.Should().BeTrue(state.VoiceReplyStatus);
                            await state.AnswerFieldByVoiceAsync("field-1");
                            native!.Voice.ReplyCalls.Should().Be(1, state.VoiceReplyStatus);
                            native.Voice.PublishTranscript("Detailed");
                            await replies!.Quiescence;
                            state.Completion.IsCompleted.Should().BeFalse("speaking a field never submits the form");
                            panel.Children.OfType<RadioButton>().Last().IsChecked.Should().BeTrue();
                        }
                        else { panel.Children.OfType<RadioButton>().Last().IsChecked = true; }
                        state.CanSaveDraft.Should().BeFalse();
                        await state.ReviewAsync();
                    }
                    else
                    {
                        state.Edit(new(["option-1"]));
                        await state.SaveDraftAsync();
                    }
                    state.Completion.IsCompleted.Should().BeFalse();
                    if (spokenForm)
                    {
                        var target = host.CaptureQuestionVoiceCommands().Should().ContainSingle().Subject;
                        (await target.ReviewAsync(static () => true)).Outcome.Should().Be(HostInteractionOutcome.Presented);
                        (await target.SubmitFormAsync!(RequestOrigin.ActivatedVoice, static () => true))
                            .Outcome.Should().Be(HostInteractionOutcome.Answered);
                    }
                    else { await state.SubmitAsync(); }
                }
                await operation;
                model.SelectedSessionRecord.Should().Be(other);
                model.ComposerBody.Should().Be("independent unsent text in the active conversation");
                model.ConversationMessages.Should().BeEmpty();
                var retained = (await f.Store.ReadConversationPageAsync(originalSession, null, 25, f.Token)).Messages.Single();
                retained.Request.Should().Be(question.Key.Request);
                retained.Body.Should().Be("Original request requiring an exact answer");
                retained.Outcome.Should().Be(cancel ? ModelTurnOutcome.Denied : ModelTurnOutcome.Succeeded,
                    "terminal reason: {0}; provider requests: {1}; context bytes: {2}; physical input bytes: {3}; charged input bytes: {4}",
                    retained.Reason, transport.Requests.Count, transport.Requests[0].Context.Wire.Length,
                    transport.NativeBodies.Sum(body => body.Length), transport.NativeUsage.Sum(usage => usage.InputUtf8Bytes));
                (retained.AssistantResponse?.Body).Should().Be(cancel ? null : "Genuine final response after exact clarification");
                (await f.Store.ReadConversationPageAsync(other.Authority.SessionId, null, 25, f.Token)).Messages.Should().BeEmpty();
                var answered = (await f.Store.ReadQuestionsAsync(originalSession, f.Token)).Single();
                answered.Key.QuestionId.Should().Be(question.Key.QuestionId);
                answered.Status.Should().Be(cancel ? QuestionStatus.Cancelled : QuestionStatus.Answered);
                if (!cancel)
                {
                    var reply = transport.Requests[^1].Messages.OfType<ModelQuestionAnswerMessage>().Single();
                    reply.Answer.Choices.Should().Equal(form ? [] : ["option-1"]);
                    if (form)
                    {
                        reply.Answer.Fields.Should().Equal(new QuestionFieldAnswer("field-0", "Readers"),
                            new("field-1", Choice: "option-1"));
                    }
                    reply.Channel.Should().Be(spokenForm ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                    if (ordinary)
                    {
                        transport.Requests.Should().HaveCount(3);
                        transport.Requests[^1].Messages.OfType<ModelToolResultMessage>().Should().ContainSingle();
                        transport.NativeBodies.Should().HaveCount(3);
                        // The three-round clarification flow fits the local conversation budget; each request keeps the shared bound.
                        transport.NativeUsage.Sum(usage => usage.InputUtf8Bytes)
                            .Should().BeLessThanOrEqualTo(ModelToolProtocol.LocalConversationInputUtf8Bytes);
                        transport.NativeUsage.Should().OnlyContain(usage => usage.InputUtf8Bytes <= ModelToolProtocol.MaximumInputUtf8Bytes);
                        TestContext.Current.TestOutputHelper!.WriteLine(
                            "context bytes: {0}; physical input bytes: {1}; charged input bytes: {2}",
                            transport.Requests[0].Context.Wire.Length, transport.NativeBodies.Sum(body => body.Length),
                            transport.NativeUsage.Sum(usage => usage.InputUtf8Bytes));
                    }
                }
                // The first message named the unnamed original chat; select its current row by identity.
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original.Authority.SessionId));
                model.ComposerBody.Should().Be("new unsent text in the original conversation");
                await model.ReadConversationAsync();
                model.ConversationMessages.Should().ContainSingle().Which.Should().Be(retained);
                f.Count("conversation_messages").Should().Be(1);
                f.Count("host_questions").Should().Be(1);
                f.Count("scoped_grants").Should().Be(0);
            }
            finally
            {
                if (displayed.Task.IsCompletedSuccessfully) { displayed.Task.Result.Close("Test owner retired."); }
                if (operation is not null) { await operation; }
                if (replies is not null) { await replies.DisposeAsync(); }
                presentation.Revoke();
                questionWindow?.Close();
                owner.Close();
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClarificationSubmissionWithoutQuestionRetainsItsRealAnswerAndReleasesInput(bool readOnly)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var transport = new ImmediateClarificationAnswer();
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            model.QuestionPresenter = (_, _, _, _, _, _) => throw new InvalidOperationException("No question was requested.");
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "Original request already has sufficient detail";
            if (readOnly) { await model.SubmitReadOnlyWithClarificationAsync(); }
            else { await model.SubmitConversationWithClarificationAsync(); }
            model.ConversationMessages.Single().AssistantResponse!.Body.Should().Be("Genuine answer without a question");
            model.ComposerBody.Should().BeEmpty();
            model.CanRead.Should().BeTrue();
            model.ComposerBody = "New independent input";
            model.CanSubmitConversationWithClarification.Should().BeTrue();
            f.Count("host_questions").Should().Be(0);
            f.Count("conversation_messages").Should().Be(1);
        });
    }

    private sealed class ImmediateClarificationAnswer : IModelToolTransport
    {
        public Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            request.ClarificationAllowed.Should().BeTrue();
            var answer = ModelToolProtocol.ParseAssistant("""{"kind":"answer","answer":"Genuine answer without a question"}"""u8);
            return Task.FromResult(new ModelToolTransportReply(ModelTurnOutcome.Succeeded, request.Provenance, answer,
                new(ModelToolProtocol.SerializeRequest(request).Length, ModelToolProtocol.SerializeMessage(answer).Length)));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
