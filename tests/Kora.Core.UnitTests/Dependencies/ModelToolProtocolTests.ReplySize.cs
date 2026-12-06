using System.Text;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Scripts;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Dependencies;

public sealed partial class ModelToolProtocolTests
{
    [Theory]
    [InlineData(ModelReplySize.Small, 4_096, "Small (4 KB)", "small")]
    [InlineData(ModelReplySize.Medium, 8_192, "Medium (8 KB)", "medium")]
    [InlineData(ModelReplySize.Large, 32_768, "Large (32 KB)", "large")]
    [InlineData(ModelReplySize.ExtraLarge, 65_536, "Extra large (64 KB)", "extra-large")]
    public void ReplySizesOwnTheirBytesLabelsAndExactSavedForm(ModelReplySize size, int bytes, string label, string saved)
    {
        ModelReplySizes.OutputUtf8Bytes(size).Should().Be(bytes);
        ModelReplySizes.Label(size).Should().Be(label);
        ModelReplySizes.Format(size).Should().Be(saved);
        ModelReplySizes.Parse(saved).Should().Be(size);
        ModelReplySizes.Effective(size, ModelProviderIdentity.Claude).Should().Be(size);
        ModelReplySizes.Default.Should().Be(ModelReplySize.Medium);
        ModelReplySizes.All.Should().Equal(ModelReplySize.Small, ModelReplySize.Medium, ModelReplySize.Large, ModelReplySize.ExtraLarge);
    }

    [Fact]
    public void OnDeviceExtraLargeWorksLikeLargeAndUnknownSizesFailClosed()
    {
        ModelReplySizes.Effective(ModelReplySize.ExtraLarge, ModelProviderIdentity.Ollama).Should().Be(ModelReplySize.Large);
        ModelReplySizes.Effective(ModelReplySize.Large, ModelProviderIdentity.Ollama).Should().Be(ModelReplySize.Large);
        ModelReplySizes.Effective(ModelReplySize.Small, ModelProviderIdentity.Ollama).Should().Be(ModelReplySize.Small);
        var unknown = (ModelReplySize)99;
        FluentActions.Invoking(() => ModelReplySizes.OutputUtf8Bytes(unknown)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => ModelReplySizes.Label(unknown)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => ModelReplySizes.Format(unknown)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => ModelReplySizes.Effective(unknown, ModelProviderIdentity.Ollama))
            .Should().Throw<ArgumentOutOfRangeException>();
        foreach (var malformed in new[] { "", "Medium", "medium\n", " medium", "xl", "8192" })
        { FluentActions.Invoking(() => ModelReplySizes.Parse(malformed)).Should().Throw<InvalidDataException>(); }
    }

    [Theory]
    [InlineData(4_096)]
    [InlineData(8_192)]
    [InlineData(32_768)]
    [InlineData(65_536)]
    public void ScriptAndResultLimitsFollowTheTurnsCapturedReplySize(int budget)
    {
        var context = ReplySizeContext(budget, ConversationScriptTool.Id);
        var descriptor = context.Tools.Single(tool => string.Equals(tool.Id, ConversationScriptTool.Id, StringComparison.Ordinal));
        descriptor.Limits.Should().Be(new CapabilityLimits(budget / 2, 1, budget / 4));
        CapabilityReplyWire.IsExactDescriptor(ConversationScriptTool.FindExact(ConversationScriptTool.Id, budget)!, descriptor)
            .Should().BeTrue();
        ConversationScriptTool.Describe(descriptor).Should()
            .Contain("up to " + (budget / 2).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " bytes")
            .And.Contain("about " + (budget / 4).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " bytes");

        CapabilityInputPolicy.Read(descriptor, JsonSerializer.Serialize(new { script = new string('x', budget / 2 - 64), purpose = "Why." }))
            .DenialReason.Should().BeNull();
        CapabilityInputPolicy.Read(descriptor, JsonSerializer.Serialize(new { script = new string('x', budget / 2), purpose = "Why." }))
            .DenialReason.Should().Be("input-limit-exceeded");

        var reply = ConversationScriptTool.CreateReply(new(ScriptRunOutcome.Completed, new string('x', budget)), budget);
        reply.Script!.Truncated.Should().BeTrue();
        CapabilityReplyWire.GetSerializedSize(reply).Should().BeInRange(budget / 4 - 1, budget / 4);
        ConversationScriptTool.RequireMatch(reply, budget);
        reply = reply with { ResourceUse = ConversationResourceResultUse.CreateScript(context.Provenance, new(Guid.NewGuid()), reply, budget) };
        var call = new ModelToolCall("script", ConversationScriptTool.Id, ScriptInput);
        ModelToolProtocol.CreateToolResult(call, reply, context: context).Result.Length.Should().Be(CapabilityReplyWire.GetSerializedSize(reply));
    }

    [Fact]
    public void ALargerScriptResultCannotEnterASmallerTurnAndBudgetsOutsideTheSizesAreRefused()
    {
        var large = ConversationScriptTool.CreateReply(new(ScriptRunOutcome.Completed, new string('x', 20_000)), 32_768);
        FluentActions.Invoking(() => ConversationScriptTool.RequireMatch(large, 4_096)).Should().Throw<InvalidDataException>();
        var small = ReplySizeContext(4_096, ConversationScriptTool.Id);
        var bound = large with { ResourceUse = ConversationResourceResultUse.CreateScript(small.Provenance, new(Guid.NewGuid()), large, 32_768) };
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new("script", ConversationScriptTool.Id, ScriptInput), bound,
            context: small)).Should().Throw<InvalidDataException>();
        foreach (var budget in new[] { 4_095, 65_537 })
        {
            FluentActions.Invoking(() => ConversationScriptTool.DescriptorFor(budget)).Should().Throw<InvalidDataException>();
            FluentActions.Invoking(() => ConversationScriptTool.MaximumResultUtf8Bytes(budget)).Should().Throw<InvalidDataException>();
        }
        FluentActions.Invoking(() => ConversationScriptTool.Describe(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TheTurnBudgetAndAnswerBoundComeOnlyFromAConversationsCapturedSize()
    {
        ModelToolProtocol.TurnOutputUtf8Bytes(null).Should().Be(4_096);
        ModelToolProtocol.AnswerOutputUtf8Bytes(null).Should().Be(4_096);
        var legacy = new ModelTurnConstraints(1, [ReadOnlyCapabilityCatalog.Version], 1, 2, 32768, 2_000, 15000);
        ModelToolProtocol.TurnOutputUtf8Bytes(legacy).Should().Be(4_096);
        var smaller = new ModelTurnConstraints(3, [SessionMetadataTool.Id], 1, 2, 32768, 2_000, 15000);
        ModelToolProtocol.TurnOutputUtf8Bytes(smaller).Should().Be(4_096, "a smaller constraint never narrows the shared turn bound");
        ModelToolProtocol.AnswerOutputUtf8Bytes(smaller).Should().Be(4_096);
        var restricted = new ModelTurnConstraints(2, [], 0, 1, 32768, 8_192, 15000);
        ModelToolProtocol.TurnOutputUtf8Bytes(restricted).Should().Be(8_192, "restricting a conversation's tools keeps its size");
        var medium = new ModelTurnConstraints(3, [SessionMetadataTool.Id], 1, 2, 32768, 8_192, 15000);
        ModelToolProtocol.AnswerOutputUtf8Bytes(medium).Should().Be(8_192);
        var extraLarge = new ModelTurnConstraints(3, [SessionMetadataTool.Id], 1, 2, 32768, 65_536, 15000);
        ModelToolProtocol.TurnOutputUtf8Bytes(extraLarge).Should().Be(65_536);
        ModelToolProtocol.AnswerOutputUtf8Bytes(extraLarge).Should().Be(65_536, "an answer can use the whole largest reply size");

        FluentActions.Invoking(() => new ModelTurnConstraints(1, [ReadOnlyCapabilityCatalog.Version], 1, 2, 32768, 8_192, 15000))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new ModelTurnConstraints(3, [SessionMetadataTool.Id], 1, 2, 32768, 65_537, 15000))
            .Should().Throw<InvalidDataException>();
        new ModelToolBudget(1, 65_536).OutputUtf8Bytes.Should().Be(65_536);
        FluentActions.Invoking(() => new ModelToolBudget(1, 65_537)).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(4_096, 4_000, true)]
    [InlineData(4_096, 4_200, false)]
    [InlineData(8_192, 8_100, true)]
    [InlineData(8_192, 8_300, false)]
    [InlineData(65_536, 16_400, true)]
    [InlineData(65_536, 65_400, true)]
    [InlineData(65_536, 65_500, false)]
    public void FinalAnswersAreBoundedByTheTurnsAnswerShare(int budget, int length, bool admitted)
    {
        var context = ReplySizeContext(budget, SessionMetadataTool.Id);
        var wire = JsonSerializer.SerializeToUtf8Bytes(new { kind = "answer", answer = new string('a', length) });
        var parse = () => ModelToolProtocol.ParseAssistant(wire, context: context);
        if (admitted) { parse.Should().NotThrow(); }
        else { parse.Should().Throw<InvalidDataException>(); }
        Encoding.UTF8.GetString(context.Wire.AsSpan()).Should()
            .Contain("\"MaximumOutputUtf8Bytes\":" + ModelToolProtocol.AnswerOutputUtf8Bytes(context.Constraints));
    }

    [Fact]
    public void ALargerScriptCallParsesOnlyInATurnWhoseSizeAdmitsIt()
    {
        var input = JsonSerializer.Serialize(new { script = new string('x', 12_000), purpose = "Why." });
        var wire = JsonSerializer.SerializeToUtf8Bytes(new
        {
            kind = "toolCalls",
            calls = new[] { new { callId = "script", capabilityId = ConversationScriptTool.Id,
                input = JsonSerializer.Deserialize<JsonElement>(input) } },
        });
        ModelToolProtocol.ParseAssistant(wire, context: ReplySizeContext(32_768, ConversationScriptTool.Id))
            .Should().BeOfType<ModelAssistantToolCalls>();
        FluentActions.Invoking(() => ModelToolProtocol.ParseAssistant(wire, context: ReplySizeContext(8_192, ConversationScriptTool.Id)))
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ARestrictedConversationKeepsItsSizeThroughTheContextReaderAndRejectsAChangedBound()
    {
        var provenance = Provenance();
        var restricted = new ModelTurnConstraints(2, [], 0, 1, 32768, 8_192, 15000);
        var envelope = new ModelContextEnvelope(provenance.Request, "policy", "request", [], DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddSeconds(15), ModelToolMode.None, restricted);
        var wire = envelope.Serialize();
        Encoding.UTF8.GetString(wire).Should().Contain("\"MaximumOutputUtf8Bytes\":8192");
        ModelToolProtocol.ReadContext(wire, provenance).Constraints!.OutputUtf8Bytes.Should().Be(8_192);
        var changed = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(wire).Replace(
            "\"MaximumOutputUtf8Bytes\":8192", "\"MaximumOutputUtf8Bytes\":4096", StringComparison.Ordinal));
        FluentActions.Invoking(() => ModelToolProtocol.ReadContext(changed, provenance)).Should().Throw<InvalidDataException>();
        var history = new HostedConversationHistoryContext(provenance.Request, "request", DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.InteractiveConversation,
            new ModelTurnConstraints(3, [SessionMetadataTool.Id], 1, 2, 32768, 32_768, 15000));
        HostedConversationHistoryContext.NativeInput(history.Context).Should().Contain("\"MaximumOutputUtf8Bytes\":32768");
    }

    [Theory]
    [InlineData(4_096, 1_089_536, 65_536, 32_768)]
    [InlineData(8_192, 1_261_568, 83_968, 35_840)]
    [InlineData(32_768, 2_637_824, 194_560, 54_272)]
    [InlineData(65_536, 4_702_208, 342_016, 78_848)]
    public void ConversationInputBudgetsGrowWithTheScriptAndResultALargerSizeAdmits(int budget, int claude, int local, int localRequest)
    {
        var constraints = new ModelTurnConstraints(3, [SessionMetadataTool.Id], 1, 2, 32768, budget, 15000);
        ModelToolProtocol.InputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Claude, constraints).Should().Be(claude);
        ModelToolProtocol.ClaudeConversationInputUtf8BytesFor(budget).Should().Be(claude);
        ModelToolProtocol.InputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Ollama, constraints).Should().Be(local);
        ModelToolProtocol.RequestInputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Ollama, constraints)
            .Should().Be(localRequest);
        ModelToolProtocol.RequestInputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Claude, constraints)
            .Should().Be(claude);
        ModelToolProtocol.MaximumClaudeConversationInputUtf8Bytes.Should().Be(4_702_208);
        new ModelToolBudget(ModelToolProtocol.MaximumClaudeConversationInputUtf8Bytes, 1).InputUtf8Bytes.Should().Be(4_702_208);
    }

    [Theory]
    [InlineData(4_096, 118_784)]
    [InlineData(8_192, 147_456)]
    [InlineData(32_768, 368_640)]
    [InlineData(65_536, 696_320)]
    public void TheLargestClaudeConversationRequestGrowsWithTheReplySize(int budget, int bytes)
    {
        // One first round, six earlier calls and results at this size, and the turn's own written output.
        ModelToolProtocol.ClaudeConversationRequestInputUtf8BytesFor(budget).Should().Be(bytes);
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, false)]
    [InlineData(true, true, true, true)]
    public void HostedPolicyDescribesOnlyTheResourceToolsThisTurnOffers(bool metadata, bool page, bool mcp, bool script)
    {
        var tools = ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation).Select(tool => tool.Id);
        if (metadata) { tools = tools.Append(SessionMetadataTool.Id); }
        if (page) { tools = tools.Append(Kora.Core.Network.LocalWebPageTool.Descriptor.Id); }
        if (mcp) { tools = tools.Append(Kora.Core.Mcp.ConversationMcpTool.Id); }
        if (script) { tools = tools.Append(ConversationScriptTool.Id); }
        var constraints = new ModelTurnConstraints(3, [.. tools], ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
            ModelToolProtocol.MaximumInputUtf8Bytes, 8_192, 15000);
        var history = new HostedConversationHistoryContext(Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.LocalUi),
            "Tidy my notes.", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1),
            ModelToolMode.InteractiveConversation, constraints);
        var policy = history.Context.SystemPolicy;
        policy.Should().StartWith(HostedConversationHistoryContext.ToolPolicy);
        policy.Contains(SessionMetadataTool.ConversationPolicy, StringComparison.Ordinal).Should().Be(metadata);
        policy.Contains(Kora.Core.Network.LocalWebPageTool.ConversationPolicy, StringComparison.Ordinal).Should().Be(page);
        policy.Contains(Kora.Core.Mcp.ConversationMcpTool.Policy, StringComparison.Ordinal).Should().Be(mcp);
        policy.Contains(ConversationScriptTool.Policy, StringComparison.Ordinal).Should().Be(script);
        if (metadata && !page && !mcp && !script) { policy.Should().Be(HostedConversationHistoryContext.ResourceToolPolicy); }
        HostedConversationHistoryContext.Supports(history.Context).Should().BeTrue();
    }
    private static ModelToolContext ReplySizeContext(int budget, params string[] capabilities)
    {
        var provenance = Provenance();
        var constraints = new ModelTurnConstraints(3, [.. capabilities], capabilities.Length,
            capabilities.Length + 1, 32768, budget, 15000);
        var envelope = new ModelContextEnvelope(provenance.Request, "Use only admitted fresh resources.", "Original request", [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(15),
            ModelToolMode.InteractiveConversation, constraints);
        return ModelToolProtocol.ReadContext(envelope.Serialize(), provenance);
    }
}
