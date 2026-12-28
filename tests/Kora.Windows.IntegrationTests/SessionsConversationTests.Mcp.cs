using System.Security.Cryptography;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Mcp;
using Kora.Core.Authorization;
using Kora.Core.Communication;
using Kora.Core.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Interaction;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Mcp;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private const string NativeMcpSchema = """{"type":"object","additionalProperties":false,"properties":{"query":{"type":"string","maxLength":32}},"required":["query"]}""";

    private static void PressToolButton(SessionInteractionView chat, string name)
    {
        chat.UpdateLayout();
        var button = chat.FindControl<Button>(name)!;
        button.IsEffectivelyVisible.Should().BeTrue(name);
        button.IsEffectivelyEnabled.Should().BeTrue(name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task ChooseOnlineToolAsync(SessionInteractionView chat, McpTransportFixture broker)
    {
        chat.FindControl<StackPanel>("McpPanel")!.IsVisible.Should().BeFalse();
        PressToolButton(chat, "ToolsButton");
        await chat.Operation;
        var servers = chat.FindControl<ComboBox>("McpServer")!;
        servers.SelectedIndex.Should().Be(-1);
        servers.SelectedIndex = 0;
        broker.AccountReads.Should().Be(0);
        PressToolButton(chat, "LoadMcpAccounts");
        await chat.Operation;
        broker.AccountReads.Should().Be(1);
        var accounts = chat.FindControl<ComboBox>("McpAccount")!;
        accounts.SelectedIndex.Should().Be(-1);
        accounts.SelectedIndex = 0;
        var actions = chat.FindControl<ComboBox>("McpAction")!;
        actions.IsEffectivelyVisible.Should().BeTrue();
        actions.SelectedIndex.Should().Be(-1);
        actions.SelectedItem = chat.FindControl<ComboBoxItem>("InvokeMcp")!;
        broker.Methods.Should().BeEmpty();
        broker.Acquisitions.Should().Be(0);
    }

    [Fact]
    public async Task ChatToolsKeepLocalChoicesAndDraftWhenOnlineAccountsAreUnavailable()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var file = Path.Combine(f.Paths.RoamingRoot, "Mcp", "mcp.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, """{"servers":{"remote":{"url":"https://example.com/mcp"},"local":{"command":"synthetic.exe"}}}""");
            var preferences = new NativeMcpPreferences();
            using var configuration = new McpServerConfigurationService(f.Paths, preferences, Path.Combine(f.Paths.RoamingRoot, "test-profile"));
            var servers = configuration.Load();
            preferences.Value = new([], [], [], [], [], [.. servers.Select(server => server.Id)]);
            using var broker = new McpTransportFixture { Qualified = false };
            await using var composed = new Composition(f, mcpConfiguration: configuration, mcpBroker: broker.Broker);
            var model = composed.Model;
            var chat = new SessionInteractionView { DataContext = model };
            var owner = new Window { Content = chat, Width = 1050, Height = 780 };
            owner.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "unsent";
                model.McpServers.Should().BeEmpty();
                PressToolButton(chat, "ToolsButton");
                await chat.Operation;
                model.McpServers.Should().HaveCount(2);
                var picker = chat.FindControl<ComboBox>("McpServer")!;
                picker.SelectedItem = model.McpServers.Single(server => server.Transport is "http");
                broker.AccountReads.Should().Be(0);
                chat.FindControl<ComboBox>("McpAction")!.IsEffectivelyVisible.Should().BeFalse();
                PressToolButton(chat, "LoadMcpAccounts");
                await chat.Operation;
                broker.AccountReads.Should().Be(1);
                model.McpOptionsHint.Should().Contain("Couldn't read saved HTTPS access");
                model.ConversationStatus.Should().NotContain("Couldn't read saved HTTPS access");
                model.CanSubmitConversation.Should().BeTrue();
                picker.SelectedItem = model.McpServers.Single(server => server.Transport is "stdio");
                chat.FindControl<Button>("LoadMcpAccounts")!.IsEffectivelyVisible.Should().BeFalse();
                chat.FindControl<ComboBox>("McpAction")!.IsEffectivelyVisible.Should().BeTrue();
                model.McpOptionsHint.Should().Contain("without a sandbox");
                var source = model.CaptureConversationMcpSource(f.Request.SessionId);
                source.Should().NotBeNull();
                source!.IsCurrent().Should().BeTrue();
                PressToolButton(chat, "CloseMcp");
                source.IsCurrent().Should().BeFalse();
                model.CaptureConversationMcpSource(f.Request.SessionId).Should().BeNull();
                model.McpServers.Should().BeEmpty();
                model.ComposerBody.Should().Be("unsent");
                broker.AccountReads.Should().Be(1);
                broker.Acquisitions.Should().Be(0);
                broker.Methods.Should().BeEmpty();
                f.Count("conversation_messages").Should().Be(0);
            }
            finally { owner.Close(); model.Close(); }
        });
    }

    [Fact]
    public void Native_mcp_model_wire_exposes_only_the_exact_tool_schema_and_rejects_other_names()
    {
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.LocalUi),
            ModelProviderSelection.OllamaCandidate);
        var tool = new McpModelTool("mcp.search", NativeMcpSchema);
        var envelope = new ModelContextEnvelope(provenance.Request, "host-owned local policy", "find reference", [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(15), ModelToolMode.McpReadOnly, mcpTool: tool);
        var context = ModelToolProtocol.ReadContext(envelope.Serialize(), provenance);
        var request = ModelToolProtocol.CreateRequest(provenance,
            new Kora.Core.Providers.ProviderProfileTuple(Kora.Core.Providers.ProviderService.Local, new("schema-fixture"), new(1),
                new("fake-model"), new("off"), new("bounded")), context, [], 1);
        using var wire = System.Text.Json.JsonSerializer.SerializeToDocument(
            Kora.Windows.Dependencies.OllamaChatMessages.CreateRequest(request, "fake-model", []).Request);
        var function = wire.RootElement.GetProperty("tools").EnumerateArray().Should().ContainSingle().Subject.GetProperty("function");
        function.GetProperty("name").GetString().Should().Be("mcp.search");
        function.GetProperty("parameters").GetRawText().Should().Be(NativeMcpSchema);
        const string reply = """{"model":"fake-model","done":true,"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"mcp.search","arguments":{"query":"reference"}}}]}}""";
        Kora.Windows.Dependencies.OllamaToolWire.ReadReply(Encoding.UTF8.GetBytes(reply), "fake-model", 1, mcpTool: tool)
            .Message.Should().BeOfType<ModelAssistantToolCalls>();
        FluentActions.Invoking(() => Kora.Windows.Dependencies.OllamaToolWire.ReadReply(Encoding.UTF8.GetBytes(
            reply.Replace("mcp.search", "mcp.other", StringComparison.Ordinal)), "fake-model", 1, mcpTool: tool))
            .Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(true, false, false, false, false)]
    [InlineData(false, true, false, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(false, true, true, false, false)]
    [InlineData(false, false, false, true, false)]
    [InlineData(false, false, false, false, true)]
    [InlineData(false, true, false, false, true)]
    [InlineData(false, false, false, false, false, "once")]
    [InlineData(false, true, false, false, false, "session")]
    [InlineData(false, false, false, false, false, "perpetual")]
    [InlineData(false, false, false, false, false, "deny")]
    [InlineData(false, false, false, false, false, null, true)]
    public async Task Native_mcp_reviews_connects_selects_invokes_and_retains_actual_result_without_live_account_or_network(
        bool deny, bool explicitUser, bool cancelIgnored, bool denyResult, bool cancelSelection,
        string? spokenScope = null, bool nativeDenyInvocation = false)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var denyInvocation = spokenScope is "deny" || nativeDenyInvocation;
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var file = Path.Combine(f.Paths.RoamingRoot, "Mcp", "mcp.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, """{"servers":{"reference":{"url":"https://example.com/mcp"}}}""");
            var preferences = new NativeMcpPreferences();
            var configuration = new McpServerConfigurationService(f.Paths, preferences,
                Path.Combine(f.Paths.RoamingRoot, "test-profile"));
            var server = configuration.Load().Single();
            preferences.Value = new([], [], [], [], [], [server.Id]);
            // McpTransportTests proves every accepted UTF-8 JSON content-type spelling through the real connection.
            using var broker = new McpTransportFixture { ResponseContentType = "application/json; charset=\"utf-8\"" };
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = new TaskCompletionSource<System.Net.Http.HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (cancelIgnored)
            {
                broker.Send = async (sent, _) =>
                {
                    using var document = System.Text.Json.JsonDocument.Parse(sent.Bytes);
                    return await (document.RootElement.GetProperty("method").GetString() switch
                    {
                        "initialize" => Task.FromResult(McpTransportFixture.Json(McpTransportFixture.Initialization)),
                        "notifications/initialized" => Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.Accepted)
                            { Content = new System.Net.Http.ByteArrayContent([]) }),
                        "tools/list" => Task.FromResult(McpTransportFixture.Json(
                            "{\"jsonrpc\":\"2.0\",\"id\":2,\"result\":{\"tools\":[{\"name\":\"search\",\"inputSchema\":" + NativeMcpSchema + "}]}}")),
                        _ => Hold(),
                    });
                };
                Task<System.Net.Http.HttpResponseMessage> Hold() { entered.SetResult(); return pending.Task; }
            }
            var sourceRevision = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
            var policy = new McpReadOnlyPolicy([new(broker.Account.Destination, broker.Account,
                sourceRevision, "search", new McpToolSchema(NativeMcpSchema).Digest)]);
            await using var transport = new NativeMcpModel();
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(f, adapter: adapter, mcpConfiguration: configuration,
                mcpBroker: broker.Broker, mcpEffects: policy);
            using var native = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            native.BindGate(static () => true);
            native.BindAdmissionRevision(static () => 1);
            native.BindPrivateRevision(static () => 1);
            native.BindCallObservation(static () => new(1, CallState.Clear, false, CallAwareSettings.Default));
            var model = composed.Model;
            var chat = new SessionInteractionView { DataContext = model };
            var owner = new Window { Content = chat, Width = 1050, Height = 780 };
            owner.Show();
            var stages = new List<McpReviewStage>();
            var selectorFault = string.Empty;
            Exception? presentationFault = null;
            model.McpPresenter = async (proposal, generation, review, admitted, token) =>
            {
                HostInteractionLifetime.IsUntilAnswered(proposal.ExpiresAt).Should().BeTrue();
                var lifetime = ModelTurnLifetime.Current;
                if (!explicitUser && review.Stage == McpReviewStage.Invocation)
                {
                    lifetime.Should().NotBeNull();
                    lifetime!.IsWaitingForHost.Should().BeTrue();
                }
                var receipt = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    native.AskConversationAsync(proposal.Request, generation,
                        new("Exact MCP review", QuestionKind.SingleChoice, [new("once", "Approve once")]),
                        proposal.ExpiresAt, admitted, async state =>
                        {
                            stages.Add(review.Stage);
                            state.IsApproval.Should().BeTrue();
                            var window = new QuestionWindow(state, new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                            try
                            {
                                // Activation refreshes the native target asynchronously; capture spoken targets after it settles.
                                await HeadlessSession.ShowActivatedAsync(window, owner);
                                await state.ReviewAsync();
                                state.ReviewText.Should().Contain("https://example.com/mcp").And.Contain("Native delegated test account");
                                if (explicitUser)
                                {
                                    state.ReviewText.Should().Contain("Configured server: reference").And.Contain(file);
                                    review.Source!.Path.Should().Be(file);
                                }
                                if (review.Stage == McpReviewStage.Invocation)
                                { state.ReviewText.Should().Contain(NativeMcpSchema).And.Contain("""{"query":"reference"}"""); }
                                if (review.Stage == McpReviewStage.ResultContinuation)
                                {
                                    transport.Calls.Should().Be(1);
                                    broker.Disposed.Should().BeTrue();
                                    review.Continuation.Should().NotBeNull();
                                    state.ReviewText.Should().Contain(review.Continuation!.Result.Text)
                                        .And.Contain("SEPARATE ONE-USE").And.Contain("Find the reviewed reference.");
                                    state.Question!.Spec.Options.Should().ContainSingle().Which.Id.Should().Be("once");
                                    var continuationTarget = native.CaptureSpokenToolApprovals().Should().ContainSingle().Subject;
                                    continuationTarget.Readback!.Text.Should().Contain("Tool: search")
                                        .And.Contain("Server: reference")
                                        .And.Contain("Result size: 12 characters, 1 line")
                                        .And.Contain("Structured data: 0 results.")
                                        .And.Contain("Destination: continue locally.")
                                        .And.Contain("Once only. The complete result is shown on screen and will not be spoken.")
                                        .And.NotContain(review.Continuation.Result.Text);
                                    if (review.Continuation.Result.StructuredJson is { } json)
                                    { continuationTarget.Readback.Text.Should().NotContain(json); }
                                }
                                if (spokenScope is not null && review.Stage is McpReviewStage.Connection
                                    or McpReviewStage.ToolSelection or McpReviewStage.Invocation)
                                {
                                    var denyThisCard = denyInvocation && review.Stage == McpReviewStage.Invocation;
                                    var target = native.CaptureSpokenToolApprovals().Should().ContainSingle().Subject;
                                    target.Readback!.Text.Should().Contain("Server: ")
                                        .And.Contain("https://example.com/mcp").And.Contain(state.Question.Spec.Text)
                                        .And.Contain(review.Stage == McpReviewStage.Connection
                                            ? "Connection and bounded discovery only" : "Tool: search");
                                    if (review.Arguments is not null) { target.Readback.Text.Should().NotContain(review.Arguments); }
                                    if (review.Stage is McpReviewStage.Connection or McpReviewStage.ToolSelection)
                                    {
                                        target.Readback.Text.Should().Contain("Account or local profile: Native delegated test account");
                                        broker.Methods.Should().NotContain("tools/call");
                                    }
                                    if (review.Stage == McpReviewStage.ToolSelection)
                                    { target.Readback.Text.Should().Contain("Schema SHA-256: " + new McpToolSchema(NativeMcpSchema).Digest); }
                                    (await target.ReviewAsync(RequestOrigin.ActivatedVoice, static () => true))
                                        .Outcome.Should().Be(HostInteractionOutcome.Presented);
                                    var decision = await target.AnswerAsync(new(denyThisCard ? SpokenApprovalReply.Operation.Deny
                                        : spokenScope is "session" ? SpokenApprovalReply.Operation.Session
                                        : spokenScope is "perpetual" ? SpokenApprovalReply.Operation.Always : SpokenApprovalReply.Operation.Once),
                                        RequestOrigin.ActivatedVoice, static () => true);
                                    decision.Outcome.Should().Be(denyThisCard ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
                                    state.Question.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
                                    if (!explicitUser && review.Stage == McpReviewStage.Invocation)
                                    { lifetime!.IsWaitingForHost.Should().BeTrue(); }
                                }
                                else if (nativeDenyInvocation && review.Stage == McpReviewStage.Invocation)
                                {
                                    var cancel = window.FindControl<Button>("CancelQuestion")!;
                                    cancel.IsEnabled.Should().BeTrue();
                                    cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                    await state.Completion.WaitAsync(f.Token);
                                    lifetime!.IsWaitingForHost.Should().BeTrue();
                                }
                                else if (review.Stage == McpReviewStage.ResultContinuation && (denyResult || spokenScope is not null))
                                {
                                    var target = native.CaptureSpokenToolApprovals().Should().ContainSingle().Subject;
                                    await target.AnswerAsync(new(denyResult ? SpokenApprovalReply.Operation.Deny
                                        : SpokenApprovalReply.Operation.Once), RequestOrigin.ActivatedVoice, static () => true);
                                }
                                else if (deny)
                                { await state.CancelAsync(); }
                                else
                                {
                                    state.Edit(new(["once"]));
                                    state.CanSubmit.Should().BeTrue(state.Status);
                                    await state.SubmitAsync();
                                }
                            }
                            catch (Exception exception)
                            {
                                presentationFault = exception;
                                throw;
                            }
                            finally { window.Close(); }
                        }, token, webProposal: proposal, mcpReview: review));
                if (denyInvocation && review.Stage == McpReviewStage.Invocation)
                {
                    receipt.Completed.Outcome.Should().Be(HostInteractionOutcome.Cancelled);
                    receipt.Completed.Grant.Should().BeNull();
                }
                else if (!deny && !(denyResult && review.Stage == McpReviewStage.ResultContinuation))
                {
                    receipt.Completed.Outcome.Should().Be(HostInteractionOutcome.Approved, receipt.Completed.Reason);
                    receipt.Completed.Question!.Draft!.Choices.Should().Equal(
                        review.Stage != McpReviewStage.ResultContinuation && spokenScope is "session" or "perpetual"
                            ? spokenScope : "once");
                }
                return new(receipt.Presented, receipt.Completed);
            };
            model.McpSelector = async (request, generation, expiresAt, tools, admitted, token) =>
            {
                tools.Should().ContainSingle().Which.Name.Should().Be("search");
                Kora.Application.Hosting.ConversationQuestionPresentation receipt;
                try
                {
                    receipt = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                        native.AskConversationAsync(request, generation,
                        new("Select exact mapped tool", QuestionKind.SingleChoice, [new("tool-0", "search")], sourceId: "mcp-tool-selection"),
                        expiresAt, admitted, async state =>
                        {
                            var window = new QuestionWindow(state, new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                            try
                            {
                                window.Show(owner);
                                if (cancelSelection)
                                {
                                    if (explicitUser) { window.Close(); }
                                    else { await state.CancelAsync(); }
                                    return;
                                }
                                state.Edit(new(["tool-0"]));
                                state.CanSubmit.Should().BeTrue(state.Status);
                                await state.SubmitAsync();
                                state.Completion.IsCompleted.Should().BeTrue(state.Status);
                            }
                            finally { window.Close(); }
                        }, token, mcpSelection: true));
                }
                catch (InvalidOperationException exception) { selectorFault = exception.Message; throw; }
                receipt.Completed.Outcome.Should().Be(cancelSelection
                    ? explicitUser ? HostInteractionOutcome.Denied : HostInteractionOutcome.Cancelled
                    : HostInteractionOutcome.Answered);
                return cancelSelection ? null : "search";
            };
            model.McpInput = async (request, generation, expiresAt, tool, admitted, token) =>
            {
                cancelSelection.Should().BeFalse("dismissed tool selection must not request arguments");
                tool.Id.Should().Be("mcp.search");
                tool.InputSchema.Should().Be(NativeMcpSchema);
                var spec = McpNativeReview.CreateToolSpec(tool)!;
                var receipt = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    native.AskConversationAsync(request, generation,
                        spec,
                        expiresAt, admitted, async state =>
                        {
                            var window = new QuestionWindow(state, new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                            try
                            {
                                window.Show(owner);
                                state.ReviewText.Should().BeEmpty("schema presentation is not an explicit review or approval");
                                state.Question.Spec.IsMcpArgumentsForm.Should().BeTrue();
                                state.EditField(new("field-0", "reference"));
                                state.CanSubmit.Should().BeTrue(state.Status);
                                await state.SubmitAsync();
                                state.Completion.IsCompleted.Should().BeTrue(state.Status);
                            }
                            finally { window.Close(); }
                        }, token, mcpInput: true));
                receipt.Completed.Outcome.Should().Be(HostInteractionOutcome.Answered);
                broker.Calls.Should().Be(0, "input alone is not invocation approval");
                var arguments = McpNativeReview.SerializeFormArguments(spec, receipt.Completed.Question!.Draft!);
                new McpToolSchema(tool.InputSchema).ValidateArguments(arguments);
                return arguments;
            };
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                await ChooseOnlineToolAsync(chat, broker);
                model.ComposerBody = "Find the reviewed reference.";
                Task operation;
                if (explicitUser)
                {
                    PressToolButton(chat, "ContinueMcp");
                    operation = chat.Operation;
                }
                else { operation = model.SubmitMcpConversationAsync(); }
                if (cancelIgnored)
                {
                    await Task.WhenAny(entered.Task, operation).WaitAsync(f.Token);
                    if (chat.Operation.IsCompleted) { await chat.Operation; }
                    entered.Task.IsCompleted.Should().BeTrue(model.ConversationStatus);
                    PressToolButton(chat, "CancelMcp");
                    chat.CancellationOperation.IsCompleted.Should().BeFalse();
                    chat.Operation.IsCompleted.Should().BeFalse();
                    model.IsMcpActive.Should().BeTrue();
                    model.McpResultText.Should().BeEmpty();
                    broker.Disposed.Should().BeFalse();
                    pending.SetResult(McpTransportFixture.Json(McpTransportFixture.Result));
                    await chat.CancellationOperation;
                }
                await operation;
                var presentationDetail = model.ConversationStatus + " | reviews " + string.Join(", ", stages)
                    + " | presentation fault " + presentationFault;
                broker.Calls.Should().Be(deny || denyInvocation || cancelSelection ? 0 : 1, presentationDetail);
                transport.Calls.Should().Be(explicitUser || deny || cancelSelection ? 0 : denyResult || denyInvocation ? 1 : 2,
                    presentationDetail);
                if (denyInvocation) { broker.Methods.Should().Equal("initialize", "notifications/initialized", "tools/list"); }
                if (explicitUser)
                {
                    model.ConversationMessages.Should().BeEmpty("explicit tools do not fabricate model turns or assistant answers");
                    model.ComposerBody.Should().Be("Find the reviewed reference.");
                    model.ConversationStatus.Should().Contain(deny || denyInvocation ? "Tool result: Denied"
                        : cancelIgnored || cancelSelection ? "Tool result: Cancelled" : "Tool result: Succeeded");
                    if (cancelIgnored) { model.ConversationStatus.Should().Contain("isn't sure whether the tool finished its work"); }
                    transport.Calls.Should().Be(0);
                }
                else
                {
                    var retained = model.ConversationMessages.Should().ContainSingle(model.ConversationStatus).Subject;
                    retained.Outcome.Should().Be(deny || denyResult || denyInvocation ? ModelTurnOutcome.Denied
                        : cancelSelection ? ModelTurnOutcome.Cancelled : ModelTurnOutcome.Succeeded,
                    model.ConversationStatus + " | reviews " + string.Join(", ", stages)
                    + " | connected " + broker.Connected + " | exchanges " + string.Join(", ", broker.Methods)
                    + " | calls " + broker.Calls + " | selector " + selectorFault);
                    (retained.AssistantResponse?.Body).Should().Be(deny || denyResult || denyInvocation || cancelSelection ? null : "Actual reviewed MCP reference: 42.");
                    (await f.Store.ReadConversationMessageAsync(retained.Request.SessionId, retained.Request.RequestId, f.Token))
                        .Should().Be(retained);
                }
                if (!deny && !denyInvocation && !cancelSelection)
                {
                    using var call = System.Text.Json.JsonDocument.Parse(broker.Requests[^1].Bytes);
                    call.RootElement.GetProperty("method").GetString().Should().Be("tools/call");
                    var parameters = call.RootElement.GetProperty("params");
                    parameters.GetProperty("name").GetString().Should().Be("search");
                    parameters.GetProperty("arguments").GetRawText().Should().Be("""{"query":"reference"}""");
                }
                if (deny || denyResult || denyInvocation || cancelIgnored || cancelSelection) { model.McpResultText.Should().BeEmpty(); }
                else { model.McpResultText.Should().Contain("reference 42").And.Contain("mcp.search").And.Contain("Observed:"); }
                broker.Disposed.Should().Be(!deny);
                stages.Should().Equal(deny || cancelSelection ? [McpReviewStage.Connection]
                    : explicitUser || denyInvocation ? [McpReviewStage.Connection, McpReviewStage.ToolSelection, McpReviewStage.Invocation]
                    : [McpReviewStage.Connection, McpReviewStage.ToolSelection, McpReviewStage.Invocation, McpReviewStage.ResultContinuation]);
                if (cancelSelection) { broker.Methods.Should().Equal("initialize", "notifications/initialized", "tools/list"); }
                var grants = await f.Store.ReadGrantsAsync(f.Token);
                if (deny) { grants.Should().BeEmpty(); }
                else
                {
                    grants.Should().HaveCount(cancelSelection ? 1 : denyInvocation ? 2 : explicitUser || denyResult ? 3 : 4);
                    var reusableSpokenScope = spokenScope is "session" or "perpetual";
                    if (reusableSpokenScope)
                    {
                        var expectedScope = spokenScope is "session" ? OperationGrantScope.Session : OperationGrantScope.Perpetual;
                        var spokenGrants = grants.Where(grant => grant.CreatorChannel == RequestOrigin.ActivatedVoice
                            && grant.Scope != OperationGrantScope.Once).ToArray();
                        spokenGrants.Should().HaveCount(3).And.OnlyContain(grant =>
                            grant.Scope == expectedScope && grant.Status == OperationGrantStatus.Active);
                        spokenGrants.Select(grant => grant.ApprovedProposal.Binding).Should().OnlyHaveUniqueItems();
                    }
                    grants.Should().OnlyContain(grant => grant.Status ==
                        (grant.Scope == OperationGrantScope.Once ? OperationGrantStatus.Consumed : OperationGrantStatus.Active));
                }
                model.IsMcpActive.Should().BeFalse();
            }
            finally { owner.Close(); model.Close(); }
        });
    }

    private sealed class NativeMcpPreferences : IArtifactDirectoryPreferences
    {
        internal ArtifactDirectorySettings Value { get; set; } = ArtifactDirectorySettings.Empty;
        public ArtifactDirectorySettings Load() => Value;
        public void Save(ArtifactDirectorySettings settings) => Value = settings;
    }

    private sealed class NativeMcpModel : IModelToolTransport
    {
        internal int Calls { get; private set; }
        internal List<ModelToolRequest> Requests { get; } = [];
        internal Func<Task>? BeforeFreshAnswer { get; set; }
        public async Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            Requests.Add(request);
            request.Provenance.Selection.Provider.Should().Be(ModelProviderIdentity.Ollama);
            if (request.Context.ToolMode == ModelToolMode.None && BeforeFreshAnswer is { } before) { await before(); }
            var message = ModelToolProtocol.ParseAssistant(request.Context.ToolMode == ModelToolMode.None
                ? """{"kind":"answer","answer":"The unchanged observed reference is 42; no source was refreshed."}"""u8
                : request.Round == 1
                ? """{"kind":"toolCalls","calls":[{"callId":"reference_1","capabilityId":"mcp.search","input":{"query":"reference"}}]}"""u8
                : """{"kind":"answer","answer":"Actual reviewed MCP reference: 42."}"""u8, mcpTool: request.Context.McpTool);
            return new ModelToolTransportReply(ModelTurnOutcome.Succeeded, request.Provenance, message,
                new(ModelToolProtocol.SerializeRequest(request).Length, ModelToolProtocol.SerializeMessage(message).Length));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
