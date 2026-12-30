using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Application.UnitTests.Screen;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CopilotScreenCaptureRequiresTransportVisionBeforePermissionOrCapture(bool vision)
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var screen = new ScreenToolHarness(request: f.Request);
        screen.Time.Now = f.Time.Now;
        screen.UseMonitors();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var transport = new CopilotToolTransport("screen") { Vision = vision };
        var host = f.CopilotScreens(new CopilotToolRuntime { Transport = transport }, reviews, screen.Workflow);
        var context = new HostedConversationHistoryContext(f.Request, "request", f.Time.Now, f.Time.Now.AddMinutes(2),
            ModelToolMode.InteractiveConversation).Context;
        var turn = (await host.AdmitCopilotAsync(reviews.PrepareTurn(context, Profile(ProviderService.Copilot)), Token)).Turn!;
        var result = await host.RunAsync(turn, Token);
        result.Outcome.Should().Be(vision ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.Unavailable);
        screen.Questions.Should().Be(vision ? 1 : 0);
        screen.Capture.Calls.Should().Be(vision ? 3 : 0);
        screen.Screenshots.Retained.Should().HaveCount(vision ? 1 : 0);
        screen.Proposals.Should().HaveCount(vision ? 1 : 0);
        if (vision)
        {
            transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Single().Images.Should().HaveCount(2);
            screen.Proposals.Single().Proposal.Binding.Should().Be(
                Kora.Application.Screen.ScreenToolPermissionPolicy.CreateBinding(ScreenTools.Capture, ModelProviderIdentity.Copilot));
        }
        transport.Disposed.Should().BeTrue();
    }

    private sealed partial class Fixture
    {
        internal ModelTurnHost CopilotScreens(ICopilotTurnRuntime runtime, HostedTransmissionReviewService reviews,
            Kora.Application.Screen.ScreenToolWorkflow screen)
        {
            Time.ExpectedDeadline = CopilotTurnAuthorization.MaximumDuration;
            ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
            ProfilePreferences.Value = new(ProviderService.Copilot, [Profile(ProviderService.Copilot)]);
            ProviderPreferences.Mode = ModelProviderMode.HostedPreferred;
            var selection = ModelProviderSelection.OllamaCandidate with { Provider = ModelProviderIdentity.Copilot };
            var host = new ModelTurnHost(this, this, this, registry, this, this, Time,
                [new(selection, Gates(selection), Time.Now.AddMinutes(5), new CopilotModelTurnAdapter(runtime, reviews, Time,
                    NullLogger<BoundedModelTurnAdapter>.Instance))],
                ProviderConfiguration, ProfileConfiguration, this, hostedReviews: reviews, screenTools: screen);
            ownedHosts.Add(host);
            return host;
        }
    }

    [Theory]
    [InlineData("success", ModelTurnOutcome.Succeeded)]
    [InlineData("missing-runtime", ModelTurnOutcome.Unavailable)]
    [InlineData("missing-transport", ModelTurnOutcome.Unavailable)]
    [InlineData("wrong-policy", ModelTurnOutcome.Denied)]
    [InlineData("stream", ModelTurnOutcome.Denied)]
    [InlineData("tool-free-question", ModelTurnOutcome.Denied)]
    [InlineData("revoked-after-open", ModelTurnOutcome.Denied)]
    [InlineData("revoked-on-dispose", ModelTurnOutcome.DeniedEgress)]
    [InlineData("foreign-transmission", ModelTurnOutcome.DeniedEgress)]
    [InlineData("foreign-reply", ModelTurnOutcome.Unknown)]
    [InlineData("undercharged", ModelTurnOutcome.Unknown)]
    [InlineData("overcharged", ModelTurnOutcome.Unknown)]
    [InlineData("unknown-tool", ModelTurnOutcome.Unknown)]
    public async Task CopilotConversationToolsRequireExactOwnedTransportAndNeverUseLegacyFallback(string fault,
        ModelTurnOutcome expected)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var context = new HostedConversationHistoryContext(f.Request, "request", f.Time.Now, f.Time.Now.AddMinutes(2),
            ModelToolMode.InteractiveConversation).Context;
        if (fault is "wrong-policy")
        {
            context = new(f.Request, "unversioned policy", "request", [], context.CreatedAt, context.ExpiresAt,
                ModelToolMode.InteractiveConversation);
        }
        if (fault is "tool-free-question")
        { context = new(f.Request, "policy", "request", [], context.CreatedAt, context.ExpiresAt, ModelToolMode.None); }
        var profile = Profile(ProviderService.Copilot);
        var live = true;
        var transport = new CopilotToolTransport(fault)
        {
            OnDispose = () => { if (fault is "revoked-on-dispose") { live = false; } },
        };
        var runtime = new CopilotToolRuntime
        {
            Transport = fault is "missing-transport" ? null : transport,
            AfterOpen = () => { if (fault is "revoked-after-open") { live = false; } },
        };
        var adapter = new CopilotModelTurnAdapter(fault is "missing-runtime" ? new ProbeCopilotRuntime() : runtime,
            reviews, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance)
            .Bind(reviews.PrepareTurn(context, profile), _ => ValueTask.FromResult(live));
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), f.Request, ModelProviderSelection.CopilotCandidate);
        var calls = 0;
        ValueTask<CapabilityReply> Invoke(string id, string input, CancellationToken token)
        {
            id.Should().Be(ReadOnlyCapabilityCatalog.Version);
            input.Should().Be("{}");
            calls++;
            return ValueTask.FromResult(new CapabilityReply(CapabilityOutcome.Succeeded, "observed",
                Version: new("1.0", "Not observed by the current version provider.")));
        }
        var result = fault is "stream"
            ? await adapter.RunWithAnswerAsync(provenance, profile, context.Serialize(), Invoke,
                _ => ValueTask.FromResult(ModelTurnReason.None), (_, _) => throw new InvalidOperationException("No streaming."),
                Token)
            : fault is "tool-free-question"
                ? await adapter.RunWithQuestionAsync(provenance, profile, context.Serialize(), Invoke,
                    _ => ValueTask.FromResult(ModelTurnReason.None), (_, _) => throw new InvalidOperationException("No question."),
                    Token)
                : await adapter.RunAsync(provenance, profile, context.Serialize(), Invoke, Token);
        result.Outcome.Should().Be(expected);
        result.Response?.Answer.Should().Be(fault is "success" ? "bounded Copilot answer" : null);
        calls.Should().Be(fault is "success" or "revoked-on-dispose" ? 1 : 0);
        transport.Requests.Should().HaveCount(fault is "success" or "revoked-on-dispose" ? 2
            : fault is "foreign-transmission" or "foreign-reply" or "undercharged" or "overcharged" or "unknown-tool" ? 1 : 0);
        transport.Disposed.Should().Be(fault is not ("missing-runtime" or "missing-transport" or "wrong-policy" or "stream" or "tool-free-question"));
        adapter.IsQuiescent.Should().BeTrue();
        if (fault is "missing-runtime")
        { result.Reason.Should().Be(ModelTurnReason.UnregisteredModel); }
        if (fault is "missing-transport")
        { result.Reason.Should().Be(ModelTurnReason.CopilotSessionUnavailable); }
        if (fault is "success")
        {
            f.Audits.Where(item => string.Equals(item.ActionId, "model.copilot.transmission", StringComparison.Ordinal))
                .Select(item => item.Outcome).Should().Equal(
                    Kora.Core.Auditing.SecurityAuditOutcome.Requested, Kora.Core.Auditing.SecurityAuditOutcome.Succeeded,
                    Kora.Core.Auditing.SecurityAuditOutcome.Requested, Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
        }
    }

    [Fact]
    public async Task CopilotConversationBridgeDispatchesObservationThroughExistingModelTurnHostAdmission()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var context = new HostedConversationHistoryContext(f.Request, "request", f.Time.Now, f.Time.Now.AddMinutes(2),
            ModelToolMode.InteractiveConversation).Context;
        var transport = new CopilotToolTransport("success");
        var host = f.CopilotProfiles(new CopilotToolRuntime { Transport = transport }, reviews);
        var admitted = await host.AdmitCopilotAsync(reviews.PrepareTurn(context, Profile(ProviderService.Copilot)), Token);
        admitted.Turn.Should().NotBeNull();
        admitted.Turn!.ConversationTarget = new(f.Session, null);
        admitted.Turn.PublishAnswer = (_, _) => throw new InvalidOperationException("Tool turns must remain buffered.");
        var result = await host.RunAsync(admitted.Turn!, Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        transport.Requests.Should().HaveCount(2);
        var observation = transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Should().ContainSingle().Subject;
        using var document = JsonDocument.Parse(observation.Result.ToArray());
        document.RootElement.GetProperty("version").GetProperty("version").GetString().Should().Be("1.0");
        transport.Disposed.Should().BeTrue();
    }

    [Theory]
    [InlineData("before-observation", RequestOrigin.LocalUi, ModelTurnOutcome.Succeeded)]
    [InlineData("after-observation", RequestOrigin.ActivatedVoice, ModelTurnOutcome.Succeeded)]
    [InlineData("repeated-question", RequestOrigin.LocalUi, ModelTurnOutcome.Denied)]
    [InlineData("host-closed", RequestOrigin.LocalUi, ModelTurnOutcome.Denied)]
    [InlineData("answer-revoked", RequestOrigin.ActivatedVoice, ModelTurnOutcome.Denied)]
    [InlineData("host-closed-on-dispose", RequestOrigin.LocalUi, ModelTurnOutcome.Denied)]
    public async Task CopilotConversationClarificationUsesOneExactHostAnswerBetweenCompleteExchanges(string scenario,
        RequestOrigin channel, ModelTurnOutcome expected)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var context = new HostedConversationHistoryContext(f.Request, "request", f.Time.Now, f.Time.Now.AddMinutes(2),
            ModelToolMode.InteractiveConversation).Context;
        var closed = false;
        var transport = new CopilotToolTransport(scenario)
        {
            OnDispose = () => { if (scenario is "host-closed-on-dispose") { closed = true; } },
        };
        var profile = Profile(ProviderService.Copilot);
        var adapter = new CopilotModelTurnAdapter(new CopilotToolRuntime { Transport = transport }, reviews, f.Time,
            NullLogger<BoundedModelTurnAdapter>.Instance)
            .Bind(reviews.PrepareTurn(context, profile), _ => ValueTask.FromResult(true));
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), f.Request, ModelProviderSelection.CopilotCandidate);
        var asks = 0;
        var calls = 0;
        var result = await adapter.RunWithQuestionAsync(provenance, profile, context.Serialize(), (_, _, _) =>
        {
            calls++;
            return ValueTask.FromResult(new CapabilityReply(CapabilityOutcome.Succeeded, "observed",
                Version: new("1.0", "Not observed by the current version provider.")));
        }, _ => ValueTask.FromResult(closed || scenario is "host-closed" || scenario is "answer-revoked" && asks != 0
            ? ModelTurnReason.HostAdmissionClosed : ModelTurnReason.None),
        (question, _) =>
        {
            asks++;
            return Task.FromResult(new ModelQuestionAnswerMessage(question, new(["option-1"]), channel));
        }, Token);
        result.Outcome.Should().Be(expected);
        result.Response?.Answer.Should().Be(expected == ModelTurnOutcome.Succeeded ? "bounded Copilot answer" : null);
        asks.Should().Be(scenario is "host-closed" ? 0 : 1);
        calls.Should().Be(expected == ModelTurnOutcome.Succeeded || scenario is "host-closed-on-dispose" ? 1 : 0);
        transport.Disposed.Should().BeTrue();
        if (expected == ModelTurnOutcome.Succeeded)
        {
            transport.Requests.Should().HaveCount(3);
            var answer = transport.Requests.Last().Messages.OfType<ModelQuestionAnswerMessage>().Single();
            answer.Answer.Choices.Should().Equal("option-1");
            answer.Channel.Should().Be(channel);
        }
    }

    [Fact]
    public async Task CopilotToolTransportFailureSurfacesAndJoinsOwnedDisposal()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var context = new HostedConversationHistoryContext(f.Request, "request", f.Time.Now, f.Time.Now.AddMinutes(2),
            ModelToolMode.InteractiveConversation).Context;
        var transport = new CopilotToolTransport("failure");
        var profile = Profile(ProviderService.Copilot);
        var adapter = new CopilotModelTurnAdapter(new CopilotToolRuntime { Transport = transport }, reviews, f.Time,
            NullLogger<BoundedModelTurnAdapter>.Instance)
            .Bind(reviews.PrepareTurn(context, profile), _ => ValueTask.FromResult(true));
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), f.Request, ModelProviderSelection.CopilotCandidate);
        await Assert.ThrowsAsync<IOException>(() => adapter.RunAsync(provenance, profile, context.Serialize(),
            (_, _, _) => throw new InvalidOperationException("No tools after transport failure."), Token));
        transport.Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task CopilotCancellationWaitsForIgnoringExchangeAndTransportDisposalBeforeReleasingOwnership()
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var context = new HostedConversationHistoryContext(f.Request, "request", f.Time.Now, f.Time.Now.AddMinutes(2),
            ModelToolMode.InteractiveConversation).Context;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var exchange = new TaskCompletionSource<ModelToolTransportReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var joined = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new CopilotToolTransport("cancellation")
        {
            Complete = _ => { entered.SetResult(); return exchange.Task; },
            Close = async () => { closing.SetResult(); await joined.Task; },
        };
        var profile = Profile(ProviderService.Copilot);
        var adapter = new CopilotModelTurnAdapter(new CopilotToolRuntime { Transport = transport }, reviews, f.Time,
            NullLogger<BoundedModelTurnAdapter>.Instance)
            .Bind(reviews.PrepareTurn(context, profile), _ => ValueTask.FromResult(true));
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), f.Request, ModelProviderSelection.CopilotCandidate);
        var running = adapter.RunAsync(provenance, profile, context.Serialize(),
            (_, _, _) => throw new InvalidOperationException("Cancelled turn must execute no effects."), cancellation.Token);
        await entered.Task.WaitAsync(Token);
        await cancellation.CancelAsync();
        running.IsCompleted.Should().BeFalse();
        adapter.IsQuiescent.Should().BeFalse();
        exchange.SetResult(new(ModelTurnOutcome.Cancelled, provenance));
        await closing.Task.WaitAsync(Token);
        running.IsCompleted.Should().BeFalse();
        adapter.IsQuiescent.Should().BeFalse();
        joined.SetResult();
        var result = await running;
        result.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
        result.Response.Should().BeNull();
        adapter.IsQuiescent.Should().BeTrue();
    }

    private sealed class CopilotToolRuntime : ICopilotToolTurnRuntime
    {
        internal CopilotToolTransport? Transport { get; init; }
        internal Action? AfterOpen { get; init; }
        private bool opened;
        public bool IsQuiescent => !opened || Transport is null || Transport.Disposed;
        public Task<CopilotTurnReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ReadOnlyMemory<byte> context, Func<CancellationToken, ValueTask<bool>> current,
            Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admitTransmission, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The canonical bridge cannot fall back to the legacy runtime.");
        public Task<IModelToolTransport?> OpenToolTurnAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ModelContextEnvelope context, Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token)
        {
            opened = true;
            if (Transport is not null) { Transport.Admit = admit; }
            AfterOpen?.Invoke();
            return Task.FromResult<IModelToolTransport?>(Transport);
        }
    }

    private sealed class CopilotToolTransport(string scenario) : IModelToolTransport, IModelVisionCapability
    {
        internal bool Vision { get; init; }
        public ValueTask<bool> SupportsVisionAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile, CancellationToken token) =>
            ValueTask.FromResult(Vision && !Disposed && Requests.Any(request =>
                ReferenceEquals(request.Provenance, provenance) && request.Profile == profile));
        internal List<ModelToolRequest> Requests { get; } = [];
        internal bool Disposed { get; private set; }
        internal Action? OnDispose { get; init; }
        internal Func<ModelToolRequest, Task<ModelToolTransportReply>>? Complete { get; init; }
        internal string[]? Replies { get; init; }
        internal Func<ValueTask>? Close { get; init; }
        internal Func<CopilotTransmission, CancellationToken, ValueTask<bool>>? Admit { get; set; }
        public async Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken token)
        {
            Requests.Add(request);
            if (Complete is not null) { return await Complete(request); }
            if (scenario is "failure") { throw new IOException("Synthetic transport failure."); }
            var bytes = ModelToolProtocol.SerializeRequest(request);
            var provenance = scenario is "foreign-transmission" ? request.Provenance with { Turn = new(Guid.NewGuid()) }
                : request.Provenance;
            if (!await Admit!(new(provenance, request.Profile!, new("https://api.githubcopilot.com/chat/completions"), bytes), token))
            { return new(ModelTurnOutcome.DeniedEgress, request.Provenance); }
            var questionRound = scenario is "after-observation" ? 2 : 1;
            var toolCall = scenario switch
            {
                "settings" => """{"kind":"toolCalls","calls":[{"callId":"tool_1","capabilityId":"settings.view","input":{"query":"speech"}}]}""",
                "screen" => $$$"""{"kind":"toolCalls","calls":[{"callId":"tool_1","capabilityId":"{{{ScreenTools.Capture}}}","input":{}}]}""",
                "page" => $$$"""{"kind":"toolCalls","calls":[{"callId":"tool_1","capabilityId":"{{{Kora.Core.Network.LocalWebPageTool.Descriptor.Id}}}","input":{}}]}""",
                "mcp" => $$$"""{"kind":"toolCalls","calls":[{"callId":"tool_1","capabilityId":"{{{Kora.Core.Mcp.ConversationMcpTool.Id}}}","input":{}}]}""",
                "metadata" => $$$"""{"kind":"toolCalls","calls":[{"callId":"tool_1","capabilityId":"{{{SessionMetadataTool.Id}}}","input":{}}]}""",
                "unknown-tool" => """{"kind":"toolCalls","calls":[{"callId":"version_1","capabilityId":"machine.lock","input":{}}]}""",
                _ => """{"kind":"toolCalls","calls":[{"callId":"version_1","capabilityId":"application.get_version","input":{}}]}""",
            };
            ModelAssistantMessage message = Replies is not null
                ? ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(Replies[request.Round - 1]), context: request.Context)
                : scenario is "before-observation" or "after-observation" or "answer-revoked" or "host-closed-on-dispose"
                    && request.Round == questionRound || scenario is "repeated-question"
                ? new ModelClarificationQuestion(new("Which format?", ["Compact", "Detailed"]), $"question_{request.Round}")
                : request.Round == (scenario is "before-observation" or "host-closed-on-dispose" ? 2 : 1)
                    ? ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(toolCall))
                    : ModelToolProtocol.ParseAssistant("""{"kind":"answer","answer":"bounded Copilot answer"}"""u8);
            return new(ModelTurnOutcome.Succeeded,
                scenario is "foreign-reply" ? request.Provenance with { Turn = new(Guid.NewGuid()) } : request.Provenance, message,
                new(scenario is "undercharged" ? 1 : scenario is "overcharged" ? request.Budget.InputUtf8Bytes + 1 : bytes.Length,
                    ModelToolProtocol.SerializeMessage(message).Length));
        }
        public async ValueTask DisposeAsync()
        {
            if (Close is not null) { await Close(); }
            Disposed = true;
            OnDispose?.Invoke();
        }
    }
}
