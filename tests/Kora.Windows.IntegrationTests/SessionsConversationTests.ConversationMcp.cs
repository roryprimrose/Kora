using System.Security.Cryptography;
using System.Text;

using Avalonia.Controls;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Mcp;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Communication;
using Kora.Core.Commands;
using Kora.Core.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Mcp;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private static readonly string[] RemovedMcpSubmitControls = ["SubmitMcp", "AnswerMcpResource", "AnswerMcpTemplate", "UseMcpPrompt"];

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false, true)]
    [InlineData(true, false, false, true)]
    public async Task OrdinarySubmitInvokesExactMcpThroughNativePermissionsAndPersistsDerivedLineage(
        bool spoken, bool approveAll, bool chooseSource = false, bool denyResult = false)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            f.Store.BindSessionPermissionDefault(() => approveAll ? SessionPermissionLevel.ApproveAll : SessionPermissionLevel.ReviewAll);
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var file = Path.Combine(f.Paths.RoamingRoot, "Mcp", "mcp.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, """{"servers":{"reference":{"url":"https://example.com/mcp"}}}""");
            var preferences = new NativeMcpPreferences();
            var configuration = new McpServerConfigurationService(f.Paths, preferences, Path.Combine(f.Paths.RoamingRoot, "test-profile"));
            var server = configuration.Load().Single();
            preferences.Value = new([], [], [], [], [], [server.Id]);
            using var broker = new McpTransportFixture();
            using var policy = new McpReadOnlyPolicy([new(broker.Account.Destination, broker.Account,
                Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))), "search", new McpToolSchema(NativeMcpSchema).Digest)]);
            using var native = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            native.BindGate(static () => true);
            native.BindAdmissionRevision(static () => 1);
            native.BindPrivateRevision(static () => 1);
            native.BindCallObservation(static () => new(1, CallState.Clear, false, CallAwareSettings.Default));
            using var nativeUi = chooseSource
                ? new NativeUxFixtureSession(f.Paths.RoamingRoot, timeProvider: f.Time) : null;
            if (nativeUi is not null) { await nativeUi.InitializeAsync(); }
            using var sourceQuestions = nativeUi is null ? null : new QuestionWindowController(
                nativeUi.Main, native, nativeUi.VersionQuery, new HostBoundary(),
                new(NullLogger<NativeDetailRenderer>.Instance), static () => true,
                NullLogger<QuestionWindowController>.Instance, static () => 1);
            var sourcePresenter = sourceQuestions is null ? null
                : new ConversationMcpPresenter(sourceQuestions, configuration, broker.Broker, _ => null);
            var sourceQuestion = new TaskCompletionSource<QuestionWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var sourceOpened = Window.WindowOpenedEvent.AddClassHandler<QuestionWindow>((window, _) =>
            {
                var pendingQuestion = sourceQuestion;
                window.Activated += (_, _) => pendingQuestion.TrySetResult(window);
            });
            await using var transport = new NativeConversationMcpModel();
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            var stages = new List<McpReviewStage>();
            Exception? sourceFailure = null;
            Exception? presentationFailure = null;
            await using var composed = new Composition(f, adapter: adapter, mcpConfiguration: configuration,
                mcpBroker: broker.Broker, mcpEffects: policy, conversationMcp: tool =>
                    tool.BindPresenters(async (review, generation, current, token) =>
                    {
                        broker.Methods.Should().BeEmpty();
                        review.Operation.Identity.Should().Be("search");
                        try
                        {
                            return sourcePresenter is null ? new(server.Id, broker.Account, () => true)
                                : await sourcePresenter.SelectAsync(review, generation, current, token);
                        }
                        catch (Exception exception)
                        {
                            sourceFailure = exception;
                            throw;
                        }
                    }, async (proposal, generation, review, current, token) =>
                    {
                        if (review.Stage == McpReviewStage.Connection) { broker.Methods.Should().BeEmpty(); }
                        if (review.Stage == McpReviewStage.Invocation) { broker.Calls.Should().Be(0); }
                        var result = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                            native.AskConversationAsync(proposal.Request, generation,
                                new("Exact MCP review", QuestionKind.SingleChoice, [new("once", "Approve once")]),
                                proposal.ExpiresAt, current, async state =>
                                {
                                    stages.Add(review.Stage);
                                    var window = new QuestionWindow(state, new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                                    try
                                    {
                                        await HeadlessSession.ShowActivatedAsync(window);
                                        await state.ReviewAsync();
                                        state.ReviewText.Should().Contain("original Settings-selected")
                                            .And.Contain("Ollama").And.Contain("https://example.com/mcp");
                                        var target = native.CaptureSpokenToolApprovals().Should().ContainSingle().Subject;
                                        target.Readback!.Text.Should().Contain("Result-use provider: Ollama")
                                            .And.Contain("Server: reference");
                                        if (review.Stage != McpReviewStage.ResultContinuation)
                                        { target.Readback.Text.Should().Contain("Destination: https://example.com/mcp"); }
                                        if (review.Stage is McpReviewStage.Connection or McpReviewStage.ToolSelection)
                                        {
                                            target.Readback.Text.Should().Contain("Account or local profile: Native delegated test account")
                                                .And.Contain("no tool invocation is approved.");
                                            broker.Methods.Should().NotContain("tools/call");
                                        }
                                        if (review.Stage == McpReviewStage.Connection)
                                        { target.Readback.Text.Should().Contain("Connection and bounded discovery only").And.NotContain("Tool:"); }
                                        else { target.Readback.Text.Should().Contain("Tool: search"); }
                                        if (review.Stage == McpReviewStage.ToolSelection)
                                        { target.Readback.Text.Should().Contain("Schema SHA-256: " + new McpToolSchema(NativeMcpSchema).Digest); }
                                        if (review.Arguments is not null) { target.Readback.Text.Should().NotContain(review.Arguments); }
                                        if (review.Continuation is { } continuation)
                                        {
                                            target.Readback.Text.Should().Contain("Result size: 12 characters, 1 line")
                                                .And.Contain("Structured data: 0 results.")
                                                .And.Contain("Destination: continue with that selected provider.")
                                                .And.Contain("Once only. The complete result is shown on screen and will not be spoken.")
                                                .And.NotContain(continuation.Result.Text);
                                            if (continuation.Result.StructuredJson is { } json)
                                            { target.Readback.Text.Should().NotContain(json); }
                                            target.Question.Spec.Options.Select(option => option.Id).Should().Equal("once");
                                        }
                                        if (spoken)
                                        {
                                            await target.ReviewAsync(RequestOrigin.ActivatedVoice, static () => true);
                                            var deny = denyResult && review.Stage == McpReviewStage.ResultContinuation;
                                            (await target.AnswerAsync(new(deny ? SpokenApprovalReply.Operation.Deny : SpokenApprovalReply.Operation.Once),
                                                RequestOrigin.ActivatedVoice, static () => true))
                                                .Outcome.Should().Be(deny ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
                                        }
                                        else
                                        {
                                            state.Edit(new(["once"]));
                                            await state.SubmitAsync();
                                        }
                                    }
                                    catch (Exception exception)
                                    {
                                        presentationFailure = exception;
                                        throw;
                                    }
                                    finally { window.Close(); }
                                }, token, webProposal: proposal, mcpReview: review));
                        return new(result.Presented, result.Completed);
                    }));
            var model = composed.Model;
            var chat = new SessionInteractionView { DataContext = model };
            var owner = new Window { Content = chat, Width = 1050, Height = 780 };
            owner.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                foreach (var removed in RemovedMcpSubmitControls)
                { chat.FindControl<Button>(removed).Should().BeNull(); }
                chat.FindControl<Button>("ToolsButton")!.IsEffectivelyVisible.Should().BeTrue();
                chat.FindControl<StackPanel>("McpPanel")!.IsVisible.Should().BeFalse();
                broker.AccountReads.Should().Be(0);
                model.ComposerBody = "Find the reviewed reference.";
                chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (chooseSource)
                {
                    for (var stage = 0; stage < 2; stage++)
                    {
                        await Task.WhenAny(sourceQuestion.Task, chat.Operation).WaitAsync(f.Token);
                        sourceQuestion.Task.IsCompleted.Should().BeTrue($"{model.ConversationStatus}; source failure: {sourceFailure}");
                        var question = await sourceQuestion.Task;
                        sourceQuestion = new(TaskCreationOptions.RunContinuationsAsynchronously);
                        broker.Methods.Should().BeEmpty("native source selection must precede all server contact");
                        var choice = question.FindControl<StackPanel>("ChoicePanel")!.Children.OfType<RadioButton>()
                            .Should().ContainSingle().Subject;
                        await QuestionClipboardAnswerTests.WhenEnabled(choice);
                        choice.IsChecked = true;
                        var submit = question.FindControl<Button>("SubmitAnswer")!;
                        await QuestionClipboardAnswerTests.WhenEnabled(submit);
                        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        question.Closed += (_, _) => closed.TrySetResult();
                        submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await closed.Task.WaitAsync(f.Token);
                    }
                }
                await chat.Operation;
                var retained = model.ConversationMessages.Should().ContainSingle(model.ConversationStatus).Subject;
                retained.Outcome.Should().Be(denyResult ? ModelTurnOutcome.Denied : ModelTurnOutcome.Succeeded,
                    $"{model.ConversationStatus}; stages: {string.Join(", ", stages)}; presentation failure: {presentationFailure}");
                if (denyResult)
                {
                    retained.AssistantResponse.Should().BeNull();
                    retained.ResourceLineage.Should().BeNull();
                }
                else
                {
                    retained.AssistantResponse!.Body.Should().Be("Actual fresh MCP reference: 42.");
                    retained.ResourceLineage!.Sources.Should().ContainSingle().Which.CapabilityId.Should().Be("mcp.use");
                }
                retained.Observations.Should().BeNull();
                broker.Calls.Should().Be(1);
                broker.Disposed.Should().BeTrue();
                transport.Requests.Should().HaveCount(denyResult ? 1 : 2);
                (await f.Store.ReadConversationMessageAsync(retained.Request.SessionId, retained.Request.RequestId, f.Token)).Should().Be(retained);
                var questions = await f.Store.ReadQuestionsAsync(retained.Request.SessionId, f.Token);
                if (approveAll)
                {
                    stages.Should().BeEmpty();
                    questions.Should().BeEmpty();
                    (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
                }
                else
                {
                    stages.Should().Equal(McpReviewStage.Connection, McpReviewStage.ToolSelection,
                        McpReviewStage.Invocation, McpReviewStage.ResultContinuation);
                    questions.Should().HaveCount(chooseSource ? 6 : 4);
                    questions.Count(question => question.AnswerChannel == RequestOrigin.ActivatedVoice).Should().Be(spoken ? 4 : 0);
                    if (denyResult)
                    {
                        questions.Should().Contain(question => question.Spec.SourceId == "mcp-selected-provider-result-continuation"
                            && question.Status == QuestionStatus.Cancelled && question.AnswerChannel == RequestOrigin.ActivatedVoice);
                    }
                }
            }
            finally { owner.Close(); model.Close(); }
        });
    }

    private sealed class NativeConversationMcpModel : IModelToolTransport
    {
        internal List<ModelToolRequest> Requests { get; } = [];
        public Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken token)
        {
            Requests.Add(request);
            var message = ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(Requests.Count == 1
                ? """{"kind":"toolCalls","calls":[{"callId":"mcp","capabilityId":"mcp.use","input":{"kind":"tool","identity":"search","arguments":"{\"query\":\"reference\"}"}}]}"""
                : """{"kind":"answer","answer":"Actual fresh MCP reference: 42."}"""), context: request.Context);
            return Task.FromResult(new ModelToolTransportReply(ModelTurnOutcome.Succeeded, request.Provenance, message,
                new(ModelToolProtocol.SerializeRequest(request).Length, ModelToolProtocol.SerializeMessage(message).Length)));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
