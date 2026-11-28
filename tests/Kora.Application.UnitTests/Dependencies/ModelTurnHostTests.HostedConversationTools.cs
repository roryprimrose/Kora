using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Mcp;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData("reset")]
    [InlineData("regression")]
    [InlineData("lower")]
    public async Task Copilot_conversation_stream_admits_explicit_segment_resets_and_rejects_regressions(string sequence)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var runtime = new SegmentedCopilotStream
        {
            Updates = sequence switch
            {
                "reset" => [(0, "Let me check"), (0, "Let me check your screen"), (1, "Two"), (1, "Two monitors are connected.")],
                "regression" => [(0, "Let me check"), (0, "Different text")],
                _ => [(1, "Two"), (0, "Two monitors")],
            },
            Answer = "Two monitors are connected.",
        };
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var host = f.CopilotProfiles(runtime, reviews);
        var context = f.Context(toolMode: ModelToolMode.InteractiveConversation);
        var turn = (await host.AdmitCopilotAsync(reviews.PrepareTurn(context, Profile(ProviderService.Copilot)), Token)).Turn!;
        var published = new List<(int Segment, string Answer)>();
        turn.ConversationTarget = new(f.Session, null);
        turn.PublishAnswer = (update, _) =>
        {
            published.Add((update.Segment, update.Answer));
            return ValueTask.CompletedTask;
        };
        runtime.Streams.Should().Be(0);
        if (sequence is "reset")
        {
            var result = await host.RunAsync(turn, Token);
            runtime.Streams.Should().Be(1, "hosted Copilot keeps streaming through its conversation tool loop");
            result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            result.Response!.Answer.Should().Be("Two monitors are connected.");
            published.Should().Equal(runtime.Updates);
            runtime.PublishFailure.Should().BeNull();
            return;
        }
        await host.Invoking(value => value.RunAsync(turn, Token)).Should().ThrowAsync<InvalidDataException>()
            .WithMessage("Exact provisional answer admission changed.");
        runtime.PublishFailure.Should().BeOfType<InvalidDataException>();
        published.Should().Equal(runtime.Updates[0]);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Copilot_adapter_registers_its_runtime_vision_only_for_the_running_turn(bool stream, bool supported)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var runtime = new SegmentedCopilotStream { Answer = "answer", Vision = supported };
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var host = f.CopilotProfiles(runtime, reviews);
        var context = f.Context(toolMode: ModelToolMode.InteractiveConversation);
        var turn = (await host.AdmitCopilotAsync(reviews.PrepareTurn(context, Profile(ProviderService.Copilot)), Token)).Turn!;
        if (stream)
        {
            turn.ConversationTarget = new(f.Session, null);
            turn.PublishAnswer = (_, _) => ValueTask.CompletedTask;
        }
        (await host.RunAsync(turn, Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        runtime.Streams.Should().Be(stream ? 1 : 0);
        runtime.VisionDuringRun.Should().Be(supported);
        runtime.VisionQueries.Should().ContainSingle().Which.Should().Be((turn.Provenance, turn.Profile));
        (await ModelTurnVision.SupportsAsync(turn.Provenance, turn.Profile, Token)).Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Claude_settings_turn_registers_its_tool_transport_vision_through_the_bounded_loop(bool supported)
    {
        using var f = new Fixture();
        var runtime = new VisionClaudeRuntime(supported);
        var host = f.ClaudeProfiles(runtime, new(f, f.Time));
        await using var service = f.ConversationService(host, execution: host);
        var receipt = await service.SubmitAsync(new(f.Session, null), "what is on my screen", () => true, Token);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse!.Body.Should().Be("genuine Claude answer");
        runtime.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
        runtime.VisionDuringRun.Should().Be(supported);
        (await ModelTurnVision.SupportsAsync(runtime.Provenance!, Profile(ProviderService.Claude), Token)).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Settings_routed_hosted_turns_advertise_the_conversation_tools_restricted_by_the_user_selection(bool claude)
    {
        using var f = new Fixture();
        var copilot = new HostedRuntime();
        var anthropic = new ClaudeRuntime();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var host = claude ? f.ClaudeProfiles(anthropic, reviews) : f.CopilotProfiles(copilot, reviews);
        var controls = ScreenCapabilities(f);
        using (f.Root()) { controls.SetToolEnabled(KoraMcpCatalog.ServerId, ScreenTools.Processes, false); }
        var configuration = new McpServerConfigurationService(new ToolSelectionPaths(),
            new LocalArtifactDirectoryPreferences(new Tools.KoraMcpServerTests.MemoryStore()), capabilities: controls);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, host, f.CancelAudit, mcpConfiguration: configuration);
        var receipt = await service.SubmitAsync(new(f.Session, null), "list my processes", () => true, Token);
        // The fake clock rejects any other timer: check-ins leave no fixed deadline, so a restriction cannot impose the 15-second local one.
        f.Time.ExpectedDeadline.Should().Be(HostedTurnAuthorization.MaximumDuration);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var expected = ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation)
            .Where(tool => !string.Equals(tool.Id, ScreenTools.Processes, StringComparison.Ordinal))
            .Select(tool => tool.Id).ToArray();
        expected.Should().Contain(ScreenTools.Capture).And.Contain(SettingsNavigationTool.Id);
        if (claude)
        {
            anthropic.Context!.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
            anthropic.Context.Constraints!.Version.Should().Be(2);
            anthropic.Context.Tools.Select(tool => tool.Id).Should().Equal(expected);
            return;
        }
        copilot.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
        using var wire = JsonDocument.Parse(copilot.ContextBytes!);
        wire.RootElement.GetProperty("Tools").EnumerateArray().Select(tool => tool.GetString())
            .Should().Equal(expected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Claude_conversation_tool_loop_admits_its_larger_cumulative_input_budget_exactly(bool withinBudget)
    {
        using var f = new Fixture();
        var charge = withinBudget ? 60_000 : ModelToolProtocol.ClaudeConversationInputUtf8Bytes;
        var runtime = new ChargedClaudeRuntime(charge);
        var host = f.ClaudeProfiles(runtime, new(f, f.Time));
        await using var service = f.ConversationService(host, execution: host);
        var receipt = await service.SubmitAsync(new(f.Session, null), "what version is this", () => true, Token);
        runtime.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
        if (withinBudget)
        {
            receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            receipt.Message.AssistantResponse!.Body.Should().Be("The observed version is 1.0.");
            runtime.Budgets.Should().Equal(ModelToolProtocol.ClaudeConversationInputUtf8Bytes,
                ModelToolProtocol.ClaudeConversationInputUtf8Bytes - charge);
            (charge * 2).Should().BeGreaterThan(ModelToolProtocol.MaximumInputUtf8Bytes,
                "two hosted Claude rounds exceed the shared 32 KiB cumulative bound");
            return;
        }
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Denied);
        receipt.Message.Reason.Should().Be(ModelTurnReason.ToolLoopBudgetExceeded);
        receipt.Message.AssistantResponse.Should().BeNull();
        runtime.Budgets.Should().Equal(ModelToolProtocol.ClaudeConversationInputUtf8Bytes);
    }

    private sealed class ChargedClaudeRuntime(int chargedPerRound) : IClaudeToolTurnRuntime, IClaudeHistoryInputPreparation
    {
        public bool IsQuiescent => true;
        internal int ChargedPerRound => chargedPerRound;
        internal ModelToolMode? ToolMode { get; private set; }
        internal List<int> Budgets { get; } = [];

        public Task<int> MeasureHistoryInputAsync(ModelProviderSelection selection, ProviderProfileTuple profile,
            ModelContextEnvelope context, CancellationToken token) => Task.FromResult(context.Serialize().Length * 2);

        public Task<ClaudeTurnReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ModelContextEnvelope context, Func<ClaudeTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token) =>
            throw new InvalidOperationException("Settings-routed Claude turns use the conversation tool loop.");

        public Task<IModelToolTransport?> OpenToolTurnAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ModelContextEnvelope context, Func<ClaudeTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token)
        {
            ToolMode = context.ToolMode;
            return Task.FromResult<IModelToolTransport?>(new Transport(this, profile, admit));
        }

        // Charges each round like the physical Messages and count_tokens bodies of a large history turn.
        private sealed class Transport(ChargedClaudeRuntime owner, ProviderProfileTuple profile,
            Func<ClaudeTransmission, CancellationToken, ValueTask<bool>> admit) : IModelToolTransport
        {
            public async Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
            {
                owner.Budgets.Add(request.Budget.InputUtf8Bytes);
                if (!await admit(new(request.Provenance, profile, new("https://api.anthropic.com/v1/messages"),
                    new byte[] { 123, 125 }, []), cancellationToken))
                { return new(ModelTurnOutcome.DeniedEgress, request.Provenance); }
                var reply = ToolTransport.Reply(request, owner.Budgets.Count == 1 ? VersionCall : FinalAnswer);
                return reply with { Usage = new(owner.ChargedPerRound, reply.Usage!.OutputUtf8Bytes) };
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class ToolSelectionPaths : IApplicationDataPaths
    {
        public string LocalRoot { get; } = Path.GetFullPath(Path.Combine("artifacts", "kora-hosted-tool-selection-not-created"));
        public string RoamingRoot => LocalRoot;
    }

    private sealed class SegmentedCopilotStream : ICopilotAnswerTurnRuntime, IModelVisionCapability
    {
        public bool IsQuiescent => true;
        internal (int Segment, string Answer)[] Updates { get; init; } = [];
        internal string Answer { get; init; } = string.Empty;
        internal bool Vision { get; init; } = true;
        internal int Streams { get; private set; }
        internal bool? VisionDuringRun { get; private set; }
        internal Exception? PublishFailure { get; private set; }
        internal List<(ModelTurnProvenance, ProviderProfileTuple?)> VisionQueries { get; } = [];

        public ValueTask<bool> SupportsVisionAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            CancellationToken token)
        {
            VisionQueries.Add((provenance, profile));
            return ValueTask.FromResult(Vision);
        }

        public async Task<CopilotTurnReply> RunWithAnswerAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admitTransmission,
            Func<ModelAnswerUpdate, CancellationToken, ValueTask> publish, CancellationToken cancellationToken)
        {
            Streams++;
            if (!await Admit(provenance, profile, admitTransmission, cancellationToken)) { return new(ModelTurnOutcome.DeniedEgress); }
            foreach (var (segment, answer) in Updates)
            {
                try { await publish(new(provenance, answer) { Segment = segment }, cancellationToken); }
                catch (InvalidDataException exception)
                {
                    PublishFailure = exception;
                    throw;
                }
            }
            return new(ModelTurnOutcome.Succeeded, Answer);
        }

        public async Task<CopilotTurnReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admitTransmission, CancellationToken cancellationToken) =>
            await Admit(provenance, profile, admitTransmission, cancellationToken)
                ? new(ModelTurnOutcome.Succeeded, Answer) : new(ModelTurnOutcome.DeniedEgress);

        private async ValueTask<bool> Admit(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admitTransmission, CancellationToken token)
        {
            VisionDuringRun = await ModelTurnVision.SupportsAsync(provenance, profile, token);
            return await admitTransmission(new(provenance, profile, new("https://api.githubcopilot.com/chat/completions"),
                Encoding.UTF8.GetBytes("{\"model\":\"exact-model\",\"messages\":[\"original\"]}")), token);
        }
    }

    private sealed class VisionClaudeRuntime(bool supported) : IClaudeToolTurnRuntime, IClaudeHistoryInputPreparation
    {
        public bool IsQuiescent => true;
        internal bool Supported => supported;
        internal ModelToolMode? ToolMode { get; private set; }
        internal ModelTurnProvenance? Provenance { get; private set; }
        internal bool? VisionDuringRun { get; private set; }

        public Task<int> MeasureHistoryInputAsync(ModelProviderSelection selection, ProviderProfileTuple profile,
            ModelContextEnvelope context, CancellationToken token) => Task.FromResult(context.Serialize().Length);

        public Task<ClaudeTurnReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ModelContextEnvelope context, Func<ClaudeTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token) =>
            throw new InvalidOperationException("Settings-routed Claude turns use the conversation tool loop.");

        public Task<IModelToolTransport?> OpenToolTurnAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ModelContextEnvelope context, Func<ClaudeTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token)
        {
            ToolMode = context.ToolMode;
            Provenance = provenance;
            return Task.FromResult<IModelToolTransport?>(new Transport(this, profile, admit));
        }

        private sealed class Transport(VisionClaudeRuntime owner, ProviderProfileTuple profile,
            Func<ClaudeTransmission, CancellationToken, ValueTask<bool>> admit) : IModelToolTransport, IModelVisionCapability
        {
            public ValueTask<bool> SupportsVisionAsync(ModelTurnProvenance provenance, ProviderProfileTuple? selected,
                CancellationToken token) => ValueTask.FromResult(owner.Supported && selected == profile);

            public async Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
            {
                owner.VisionDuringRun = await ModelTurnVision.SupportsAsync(request.Provenance, profile, cancellationToken);
                if (!await admit(new(request.Provenance, profile, new("https://api.anthropic.com/v1/messages"),
                    new byte[] { 123, 125 }, []), cancellationToken))
                { return new(ModelTurnOutcome.DeniedEgress, request.Provenance); }
                return ToolTransport.Reply(request, """{"kind":"answer","answer":"genuine Claude answer"}""");
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
