using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Interaction;
using Kora.Core.Dependencies;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Windows.Dependencies;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private static readonly string[] RetainedMcpActions =
        ["InvokeMcp", "ReadMcpResource", "ReadMcpTemplate", "PreviewMcpPrompt", "ManageMcpCapabilities"];

    [Fact]
    public async Task ClosingQuestionDoesNotClaimQuiescenceBeforeItsInFlightAuditedReviewFinishes()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var spec = LocalModelQuestionPolicy.CreateSpec(new("Describe format", []));
        var record = (await f.RunAsync(() => f.Questions.CreateAsync(f.Request, spec, f.Time.Now.AddSeconds(15), f.Token))).Question!;
        var gated = new GatedQuestionStore(f.Store);
        var state = new NativeQuestionViewModel(record, new(gated, f.Time), new(gated, f.Time),
            new(gated, f.Time), static () => true, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
        var review = state.ReviewAsync();
        try
        {
            await gated.Entered.Task.WaitAsync(f.Token);
            state.Close("Original question cancellation");
            state.Completion.IsCompleted.Should().BeTrue("logical question withdrawal is immediate");
            state.OperationQuiescence.IsCompleted.Should().BeFalse("the owned audit/store operation is still in flight");
            state.IsEditable.Should().BeFalse();
        }
        finally { gated.Release.TrySetResult(); }
        await review;
        await state.OperationQuiescence;
        state.HasPendingOperation.Should().BeFalse();
        state.HasPresentation.Should().BeFalse();
    }

    private sealed class GatedQuestionStore(IHostInteractionStore inner) : IHostInteractionStore
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async ValueTask<HostInteractionDecision> TransactAsync(HostRequest request,
            Func<HostInteractionSnapshot, HostInteractionCommit> transition, CancellationToken cancellationToken)
        {
            Entered.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return await inner.TransactAsync(request, transition, cancellationToken);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExistingExactRunningTaskControlsCancelPendingClarificationAndRejectLateNativeReply(bool compact)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var transport = new QuestionTransport(false);
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(f, adapter: adapter);
            using var host = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            host.BindGate(static () => true);
            host.BindAdmissionRevision(static () => 1);
            host.BindPrivateRevision(static () => 1);
            var model = composed.Model;
            var presentation = new SessionsPresentationOwner(model);
            var workspace = compact ? null : new ChatTestWindow(model, presentation);
            var compactWindow = compact ? new CompactSessionWindow(model, presentation) : null;
            Window owner = workspace ?? (Window)compactWindow!;
            owner.Show();
            var displayed = new TaskCompletionSource<NativeQuestionViewModel>(TaskCreationOptions.RunContinuationsAsynchronously);
            QuestionWindow? questionWindow = null;
            model.QuestionPresenter = async (request, generation, spec, expiry, admitted, token) =>
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    try
                    {
                        return await host.AskConversationAsync(request, generation, spec, expiry, admitted, state =>
                        {
                            questionWindow = new(state, new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                            questionWindow.Show(owner);
                            displayed.TrySetResult(state);
                            return Task.CompletedTask;
                        }, token);
                    }
                    finally { questionWindow?.Close(); }
                });
            var terminalPresented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            string? exactTaskId = null;
            // The running status names no task; this session has exactly one, so its terminal phase identifies it.
            void ObserveTerminal(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (string.Equals(args.PropertyName, nameof(model.RunningConversationStatus), StringComparison.Ordinal)
                    && exactTaskId is not null
                    && model.RunningConversationStatus.Contains("Finished: Cancelled", StringComparison.Ordinal))
                { terminalPresented.TrySetResult(); }
            }
            model.PropertyChanged += ObserveTerminal;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "cancel this exact clarification task";
                var operation = model.SubmitConversationWithClarificationAsync();
                var state = await displayed.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
                exactTaskId = state.Question.Key.Request.TaskId.Value.ToString("D");
                await model.RefreshRunningConversationAsync();
                model.CanCancelRunningConversation.Should().BeTrue();
                var cancel = owner.FindControl<Button>(compact ? "CancelRunningConversation" : "StopLocalAnswer")!;
                cancel.IsEffectivelyEnabled.Should().BeTrue();
                cancel.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await (workspace?.Chat.CancellationOperation ?? compactWindow!.ConversationCancellationOperation);
                model.RunningConversationStatus.Should().NotContain("isn't sure");
                model.RunningConversationStatus.Should().Match(text =>
                    text.Contains("Stopping", StringComparison.Ordinal)
                    || text.Contains("Finished: Cancelled", StringComparison.Ordinal));
                await operation;
                if (!model.RunningConversationStatus.Contains("Finished: Cancelled", StringComparison.Ordinal))
                { await terminalPresented.Task.WaitAsync(TimeSpan.FromSeconds(30), f.Token); }
                state.IsEditable.Should().BeFalse();
                state.Edit(new(["option-0"]));
                await state.SubmitAsync();
                var retained = model.ConversationMessages.Single();
                retained.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                retained.Reason.Should().Be(ModelTurnReason.CallerCancelled);
                retained.ExpectedTaskState.Should().Be(HostTaskState.Unknown);
                retained.AssistantResponse.Should().BeNull();
                transport.Requests.Should().ContainSingle();
                await WhenModelAsync(model, () => model.RunningConversationStatus.Contains("Finished: Cancelled", StringComparison.Ordinal));
                retained.Request.TaskId.Value.ToString("D").Should().Be(exactTaskId, "the cancelled task is the exact clarification task");
                model.RunningConversationStatus.Should().Contain("Finished: Cancelled");
                model.CanCancelRunningConversation.Should().BeFalse();
                composed.Audit.Events.Where(item => string.Equals(item.ActionId, "conversation.cancel-request", StringComparison.Ordinal))
                    .Select(item => item.Outcome).Should().Equal(
                        Kora.Core.Auditing.SecurityAuditOutcome.Requested, Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
                (await f.Store.ReadConversationMessageAsync(retained.Request.SessionId, retained.Request.RequestId, f.Token))
                    .Should().Be(retained);
                (await f.Store.ReadQuestionsAsync(retained.Request.SessionId, f.Token)).Single().Status.Should().NotBe(QuestionStatus.Answered);
            }
            finally { model.PropertyChanged -= ObserveTerminal; questionWindow?.Close(); presentation.Revoke(); }
        });
    }

    [Fact]
    public async Task BoundQuestionPresenterDoesNotChangeOrdinarySubmissionToolAdmissionOrRequestShape()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var adapter = new AnswerAdapter();
        await using var composed = new Composition(f, adapter: adapter);
        var model = composed.Model;
        model.QuestionPresenter = (_, _, _, _, _, _) =>
            throw new InvalidOperationException("Ordinary Submit must never request clarification.");
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        model.ComposerBody = "Use the existing admitted read-only tool";
        await model.SubmitConversationAsync();
        adapter.ToolCalls.Should().Be(1);
        model.ConversationMessages.Single().AssistantResponse.Should().NotBeNull(model.ConversationStatus);
        model.ConversationMessages.Single().AssistantResponse!.Body.Should().Be("Host version: 1.0.0");
        f.Count("host_questions").Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetiredClarificationControlsAreAbsentAndLegacyApiFailsClosedWithoutPresenter(bool compact)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            var presentation = new SessionsPresentationOwner(model);
            Window window = compact ? new CompactSessionWindow(model, presentation) : new ChatTestWindow(model, presentation);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "Original unsent text";
                window.FindControl<Button>("SubmitConversationWithClarification").Should().BeNull();
                window.FindControl<Button>("SubmitReadOnlyWithClarification").Should().BeNull();
                window.FindControl<Button>(compact ? "SubmitConversation" : "SubmitMessage").Should().NotBeNull();
                window.FindControl<Button>("SubmitOptions").Should().NotBeNull();
                window.FindControl<Button>(compact ? "AnswerRemainingWork" : "CheckWork").Should().NotBeNull();
                window.FindControl<Button>(compact ? "CancelRunningConversation" : "StopLocalAnswer").Should().NotBeNull();
                if (!compact)
                {
                    window.FindControl<Button>("SubmitInstruction").Should().NotBeNull();
                    window.FindControl<Button>("AnswerAttachment").Should().NotBeNull();
                    window.FindControl<ItemsControl>("ActivityNotices").Should().NotBeNull();
                    window.FindControl<ComboBox>("McpAction")!.Items.OfType<ComboBoxItem>().Select(item => item.Name)
                        .Should().Equal(RetainedMcpActions);
                    window.FindControl<Button>("ContinueMcp").Should().NotBeNull();
                }
                model.CanSubmitConversation.Should().BeTrue();
                await model.SubmitConversationWithClarificationAsync();
                f.Count("conversation_messages").Should().Be(0);
                model.ComposerBody.Should().Be("Original unsent text");
                model.ConversationStatus.Should().Contain("can't ask follow-up questions").And.Contain("Nothing was sent");
            }
            finally { presentation.Revoke(); }
        });
    }

    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(true, false, false, false, false)]
    [InlineData(false, true, false, false, false)]
    [InlineData(false, false, true, false, false)]
    [InlineData(false, false, false, true, false)]
    [InlineData(false, false, true, true, false)]
    [InlineData(false, true, false, true, false)]
    [InlineData(false, true, true, true, false)]
    [InlineData(true, false, false, true, false)]
    [InlineData(true, false, true, true, false)]
    [InlineData(false, false, false, true, true)]
    [InlineData(false, false, true, true, true)]
    [InlineData(false, false, false, false, true)]
    public async Task ExactNativeClarificationUsesExistingQuestionWindowAndRetainsGenuineAnswerOrExplicitFailure(
        bool text, bool cancel, bool compact, bool readOnly, bool multiple)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var transport = new QuestionTransport(text, readOnly, multiple);
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(f, adapter: adapter);
            using var host = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            host.BindGate(static () => true);
            host.BindAdmissionRevision(static () => 1);
            host.BindPrivateRevision(static () => 1);
            var model = composed.Model;
            var presentation = new SessionsPresentationOwner(model);
            var workspace = compact ? null : new ChatTestWindow(model, presentation);
            var compactWindow = compact ? new CompactSessionWindow(model, presentation) : null;
            Window owner = workspace ?? (Window)compactWindow!;
            owner.Show();
            var presentations = 0;
            var presentationState = string.Empty;
            model.QuestionPresenter = async (request, generation, spec, expires, admitted, token) =>
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                host.AskConversationAsync(request, generation, spec, expires, admitted, async state =>
                {
                    presentations++;
                    var window = new QuestionWindow(state, new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                    var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    void OnReady(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                    {
                        if (window.IsActive && state.IsEditable && !state.HasPendingOperation) { ready.TrySetResult(); }
                    }
                    state.PropertyChanged += OnReady;
                    try
                    {
                        window.Show(owner);
                        window.Activate();
                        if (window.IsActive && state.IsEditable && !state.HasPendingOperation) { ready.TrySetResult(); }
                        await ready.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
                        state.Question.Proposal.Should().BeNull();
                        state.Question.Key.Request.Should().Be(request);
                        state.IsApproval.Should().BeFalse();
                        spec.Kind.Should().Be(text ? QuestionKind.Text : multiple ? QuestionKind.MultipleChoice : QuestionKind.SingleChoice);
                        spec.Minimum.Should().Be(1);
                        spec.Maximum.Should().Be(multiple ? 2 : 1);
                        await state.ReviewAsync();
                        presentationState = state.Status + " editable=" + state.IsEditable + " busy=" + state.HasPendingOperation;
                        if (cancel)
                        {
                            await state.CancelAsync();
                            presentationState += " cancel=" + state.Status;
                            return;
                        }
                        if (multiple)
                        {
                            var checkboxes = window.FindControl<StackPanel>("ChoicePanel")!.Children.OfType<CheckBox>().ToArray();
                            checkboxes.Should().HaveCount(2);
                            foreach (var checkbox in checkboxes) { checkbox.IsChecked = true; }
                        }
                        else if (text) { window.FindControl<TextBox>("AnswerInput")!.Text = "Fresh exact user answer"; }
                        else { state.Edit(new(["option-1"])); }
                        await state.SaveDraftAsync();
                        presentationState += " draft=" + state.Status + " revision=" + state.Key.Revision.Value;
                        state.Completion.IsCompleted.Should().BeFalse("a draft is never a submitted clarification");
                        await state.SubmitAsync();
                        presentationState += " submit=" + state.Status;
                    }
                    finally { state.PropertyChanged -= OnReady; window.Close(); }
                }, token));
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "An original request that needs clarification";
                await (readOnly ? model.SubmitReadOnlyWithClarificationAsync() : model.SubmitConversationWithClarificationAsync());
                presentations.Should().Be(1);
                var retained = model.ConversationMessages.Single();
                retained.Body.Should().Be("An original request that needs clarification");
                retained.Outcome.Should().Be(cancel ? ModelTurnOutcome.Denied : ModelTurnOutcome.Succeeded, presentationState);
                (retained.AssistantResponse?.Body).Should().Be(cancel ? null : "Genuine final response after exact clarification");
                transport.Requests.Should().HaveCount(readOnly ? cancel ? 2 : 4 : cancel ? 1 : 2);
                if (!cancel)
                {
                    var answer = transport.Requests[^1].Messages.OfType<ModelQuestionAnswerMessage>().Single();
                    answer.Answer.Text.Should().Be(text ? "Fresh exact user answer" : null);
                    answer.Answer.Choices.Should().Equal(text ? [] : multiple ? ["option-0", "option-1"] : ["option-1"]);
                    answer.Channel.Should().Be(RequestOrigin.LocalUi);
                    if (readOnly) { transport.Requests[^1].Messages.OfType<ModelToolResultMessage>().Should().HaveCount(2); }
                }
                var persisted = await f.Store.ReadConversationMessageAsync(retained.Request.SessionId, retained.Request.RequestId, f.Token);
                persisted.Should().Be(retained);
                var questions = await f.Store.ReadQuestionsAsync(retained.Request.SessionId, f.Token);
                questions.Should().ContainSingle();
                questions[0].Status.Should().Be(cancel ? QuestionStatus.Cancelled : QuestionStatus.Answered, presentationState);
                f.Count("scoped_grants").Should().Be(0);
                model.ComposerBody.Should().BeEmpty();
            }
            finally { presentation.Revoke(); }
        });
    }

    private sealed class QuestionTransport(bool text, bool readOnly = false, bool multiple = false,
        bool interactive = false, TimeProvider? time = null, bool form = false) : IModelToolTransport
    {
        internal List<ModelToolRequest> Requests { get; } = [];
        internal List<byte[]> NativeBodies { get; } = [];
        internal List<ModelToolUsage> NativeUsage { get; } = [];
        private WindowsOllamaToolTransport? native;
        private byte[]? nativeReply;

        public async Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            request.ClarificationAllowed.Should().BeTrue();
            request.Context.ToolMode.Should().Be(interactive ? ModelToolMode.InteractiveConversation
                : readOnly ? ModelToolMode.ReadOnly : ModelToolMode.None);
            if (readOnly || interactive)
            {
                request.Context.Tools.Select(tool => tool.Id).Should().Equal(ModelToolProtocol.GetTools(request.Context.ToolMode).Select(tool => tool.Id));
            }
            else { request.Context.Tools.Should().BeEmpty(); }
            Requests.Add(request);
            ModelAssistantMessage message = Requests.Count == (readOnly ? 2 : 1)
                ? new ModelClarificationQuestion(form
                    ? new("Describe the answer", [], Fields:
                        [new("field-0", "Audience", QuestionKind.Text, [], 40, 100),
                         new("field-1", "Style", QuestionKind.SingleChoice, [new("option-0", "Compact"), new("option-1", "Detailed")])])
                    : new("Which format?", text ? [] : ["Compact", "Detailed"], Maximum: multiple ? 2 : 1), "ask_format")
                : readOnly && Requests.Count is 1 or 3 || interactive && Requests.Count == 2
                ? ModelToolProtocol.ParseAssistant(System.Text.Encoding.UTF8.GetBytes(
                    $$$"""{"kind":"toolCalls","calls":[{"callId":"version_{{{Requests.Count}}}","capabilityId":"application.get_version","input":{}}]}"""))
                : ModelToolProtocol.ParseAssistant("""{"kind":"answer","answer":"Genuine final response after exact clarification"}"""u8);
            if (interactive)
            {
                nativeReply = NativeReply(message);
                native ??= CreateNative(request);
                var reply = await native.CompleteAsync(request, cancellationToken);
                if (reply.Usage is { } usage) { NativeUsage.Add(usage); }
                return reply;
            }
            return new ModelToolTransportReply(ModelTurnOutcome.Succeeded, request.Provenance, message,
                new(ModelToolProtocol.SerializeRequest(request).Length, ModelToolProtocol.SerializeMessage(message).Length));
        }

        private const string NativeModel = "deterministic-fake:conversation";
        private static readonly string NativeDigest = new('a', 64);

        private WindowsOllamaToolTransport CreateNative(ModelToolRequest original)
        {
            var clock = time ?? throw new InvalidOperationException("The native conversation test requires its host clock.");
            var profile = original.Profile ?? throw new InvalidOperationException("The native conversation test requires its selected profile.");
            var handler = new QuestionNativeHttpHandler(async (request, token) =>
            {
                var path = request.RequestUri!.AbsolutePath;
                byte[] body;
                if (path is "/api/chat")
                {
                    NativeBodies.Add(await request.Content!.ReadAsByteArrayAsync(token));
                    body = nativeReply ?? throw new InvalidOperationException("The native conversation script has no reply.");
                }
                else if (path is "/api/version") { body = """{"version":"fake-runtime"}"""u8.ToArray(); }
                else if (path is "/api/tags")
                {
                    body = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
                    { models = new[] { new { name = NativeModel, digest = NativeDigest } } });
                }
                else { throw new InvalidOperationException("The native conversation test has no admitted route."); }
                var content = new ByteArrayContent(body);
                content.Headers.ContentType = new("application/json");
                return new(System.Net.HttpStatusCode.OK) { Content = content, RequestMessage = request };
            });
            return new(new HttpClient(handler), _ => new(original.Provenance, profile, NativeModel, NativeDigest,
                "fake-runtime", 4242, clock.GetUtcNow(), @"C:\fake\ollama.exe", NativeDigest,
                clock.GetUtcNow().AddMinutes(1), static () => true, CancellationToken.None),
                (_, token) => { token.ThrowIfCancellationRequested(); return Task.FromResult(true); },
                clock, NullLogger<WindowsOllamaToolTransport>.Instance);
        }

        private static byte[] NativeReply(ModelAssistantMessage message) => message switch
        {
            ModelClarificationQuestion question => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
            {
                model = NativeModel, done = true, message = new { role = "assistant", content = "",
                    tool_calls = new[] { new { id = question.CallId, function = new { name = ModelToolProtocol.AskUserToolName,
                        arguments = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(
                            ModelToolProtocol.SerializeQuestionArguments(question.Question)) } } } },
            }),
            ModelAssistantToolCalls calls => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
            {
                model = NativeModel, done = true, message = new { role = "assistant", content = "",
                    tool_calls = calls.Calls.Select(call => new { id = call.CallId, function = new { name = call.CapabilityId,
                        arguments = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(call.InputJson) } }) },
            }),
            ModelFinalResponse answer => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
            { model = NativeModel, done = true, message = new { role = "assistant",
                content = System.Text.Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(answer)) } }),
            _ => throw new InvalidOperationException("The native conversation test received an unsupported message."),
        };

        public async ValueTask DisposeAsync()
        {
            if (native is not null) { await native.DisposeAsync(); }
        }
    }

    private sealed class QuestionNativeHttpHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> exchange) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            exchange(request, token);
    }
}
