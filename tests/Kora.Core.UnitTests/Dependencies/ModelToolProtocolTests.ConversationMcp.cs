using System.Text;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Mcp;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Dependencies;

public sealed partial class ModelToolProtocolTests
{
    [Theory]
    [InlineData(SessionMetadataTool.Id)]
    [InlineData(Kora.Core.Network.WebPageCapability.Id)]
    [InlineData(ConversationMcpTool.Id)]
    public void FreshConversationResourceHistoryRejectsAnUnboundResultBeforeReadingItsBytes(string capability)
    {
        var context = ResourceParserContext(3, capability);
        var call = new ModelToolCall("resource", capability, "{}");
        var result = new ModelToolResultMessage(call.CallId, capability, [.. "{}"u8]);
        Action replay = () => ModelToolProtocol.CreateRequest(context.Provenance, null, context,
            [new ModelAssistantToolCalls([call]), result], 2);
        replay.Should().Throw<InvalidDataException>()
            .WithMessage("Conversation resource history requires its original fresh-result binding.");
    }

    [Theory]
    [InlineData("tool", "search", """{"query":"reference"}""")]
    [InlineData("resource", "data://item", "{}")]
    [InlineData("template", "data://item/{value}", """{"value":"reference"}""")]
    [InlineData("prompt", "review", """{"value":"reference"}""")]
    public void FreshMcpPrimitivesRequireCapturedCatalogueAndKeepExactResultBinding(string kind, string identity, string arguments)
    {
        var context = ResourceParserContext(3, ConversationMcpTool.Id, ReadOnlyCapabilityCatalog.Version);
        var input = JsonSerializer.Serialize(new { kind, identity, arguments });
        var parsed = CapabilityInputPolicy.Read(ConversationMcpTool.Descriptor, input);
        parsed.DenialReason.Should().BeNull();
        parsed.McpOperation!.ToString().Should().Be(nameof(ConversationMcpOperation));
        var text = kind is "tool" ? "inert result" : new McpTextDocument([new("inert reference", null, null, null)]).Json;
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, "fresh",
            Mcp: new(kind is "tool" ? "mcp." + identity : identity, new string('a', 64), DateTimeOffset.UnixEpoch, text, null));
        reply = reply with { ResourceUse = ConversationResourceResultUse.CreateMcp(context.Provenance, new(Guid.NewGuid()),
            parsed.McpOperation, reply) };
        var call = new ModelToolCall("mcp", ConversationMcpTool.Id, input);
        var result = ModelToolProtocol.CreateToolResult(call, reply, context: context);
        result.ResourceUse.Should().BeSameAs(reply.ResourceUse);
        Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(result)).Should().NotContain("ResourceUse");
        ModelToolProtocol.CreateRequest(context.Provenance, null, context,
            [new ModelAssistantToolCalls([call]), result], 2).Messages.Should().HaveCount(2);
        var versionCall = new ModelToolCall("version", ReadOnlyCapabilityCatalog.Version, "{}");
        var version = ModelToolProtocol.CreateToolResult(versionCall,
            new(CapabilityOutcome.Succeeded, "observed", Version: new("1", "test")), context: context);
        ModelToolProtocol.CreateRequest(context.Provenance, null, context,
            [new ModelAssistantToolCalls([call]), result, new ModelAssistantToolCalls([versionCall]), version], 3)
            .Messages.Should().HaveCount(4);
        Action unboundHistory = () => ModelToolProtocol.CreateRequest(context.Provenance, null, context,
            [new ModelAssistantToolCalls([call]), new ModelToolResultMessage(result.CallId, result.CapabilityId, result.Result)], 2);
        unboundHistory.Should().Throw<InvalidDataException>();
        var changed = new ModelToolCall("mcp", ConversationMcpTool.Id,
            JsonSerializer.Serialize(new { kind, identity, arguments = """{"value":"changed"}""" }));
        Action substitutedOperation = () => ModelToolProtocol.CreateToolResult(changed, reply, context: context);
        substitutedOperation.Should().Throw<InvalidDataException>();
        Action substitutedHistory = () => ModelToolProtocol.CreateRequest(context.Provenance, null, context,
            [new ModelAssistantToolCalls([changed]), result], 2);
        substitutedHistory.Should().Throw<InvalidDataException>();
        var wire = JsonSerializer.SerializeToUtf8Bytes(new
        { kind = "toolCalls", calls = new[] { new { callId = "mcp", capabilityId = ConversationMcpTool.Id,
            input = JsonSerializer.Deserialize<JsonElement>(input) } } });
        ModelToolProtocol.ParseAssistant(wire, context: context).Should().BeOfType<ModelAssistantToolCalls>();
        Action omitted = () => ModelToolProtocol.ParseAssistant(wire,
            context: ResourceParserContext(3, ReadOnlyCapabilityCatalog.Version));
        omitted.Should().Throw<InvalidDataException>();
        Action legacy = () => ModelToolProtocol.ParseAssistant(wire);
        legacy.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"kind":"tool","identity":"search"}""")]
    [InlineData("""{"kind":"tool","identity":"search","arguments":"{}","extra":"unreviewed"}""")]
    [InlineData("""{"kind":1,"identity":"search","arguments":"{}"}""")]
    [InlineData("""{"kind":"unknown","identity":"search","arguments":"{}"}""")]
    [InlineData("""{"kind":"tool","identity":"not valid","arguments":"{}"}""")]
    [InlineData("""{"kind":"resource","identity":"relative","arguments":"{}"}""")]
    [InlineData("""{"kind":"resource","identity":"data://item","arguments":"{\"extra\":true}"}""")]
    [InlineData("""{"kind":"prompt","identity":"review","arguments":"[]"}""")]
    [InlineData("""{"kind":"prompt","identity":"review","arguments":"{"}""")]
    [InlineData("""{"kind":"prompt","identity":"review","arguments":"{\"x\":1,\"x\":2}"}""")]
    [InlineData("""{"kind":"prompt","identity":"review","arguments":"{\"x\":\"\\ud800\"}"}""")]
    public void FreshMcpRejectsMalformedOrUnboundedOperationParameters(string input)
    {
        CapabilityInputPolicy.Read(ConversationMcpTool.Descriptor, input).DenialReason.Should().NotBeNull();
    }

    [Theory]
    [InlineData("missing-binding")]
    [InlineData("different-bytes")]
    [InlineData("different-turn")]
    [InlineData("different-identity")]
    [InlineData("extra-shape")]
    [InlineData("bad-revision")]
    [InlineData("bad-hex")]
    [InlineData("bad-time")]
    [InlineData("missing-result")]
    [InlineData("array-structured")]
    [InlineData("legacy-context")]
    [InlineData("no-context")]
    [InlineData("unconstrained-context")]
    [InlineData("bad-input")]
    [InlineData("missing-operation")]
    public void FreshMcpCannotPromoteLegacyResultsOrChangeOperationTurnOrResultBytes(string fault)
    {
        var context = ResourceParserContext(3, ConversationMcpTool.Id);
        const string input = """{"kind":"tool","identity":"search","arguments":"{}"}""";
        var operation = CapabilityInputPolicy.Read(ConversationMcpTool.Descriptor, input).McpOperation!;
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, "fresh",
            Mcp: new("mcp.search", new string('a', 64), DateTimeOffset.UnixEpoch, "inert", """{"value":42}"""));
        reply = reply with { ResourceUse = ConversationResourceResultUse.CreateMcp(context.Provenance, new(Guid.NewGuid()), operation, reply) };
        reply = fault switch
        {
            "missing-binding" => reply with { ResourceUse = null },
            "different-bytes" => reply with { Mcp = reply.Mcp! with { Text = "substituted" } },
            "different-turn" => reply with { ResourceUse = reply.ResourceUse! with { Execution = Provenance() } },
            "different-identity" => reply with { Mcp = reply.Mcp! with { ToolId = "mcp.other" } },
            "extra-shape" => reply with { Version = new("1", "extra") },
            "bad-revision" => reply with { Mcp = reply.Mcp! with { SourceRevision = "bad" } },
            "bad-hex" => reply with { Mcp = reply.Mcp! with { SourceRevision = new string('z', 64) } },
            "bad-time" => reply with { Mcp = reply.Mcp! with { ObservedAt = DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(1)) } },
            "missing-result" => reply with { Mcp = null },
            "array-structured" => reply with { Mcp = reply.Mcp! with { StructuredJson = "[]" } },
            "missing-operation" => reply with { ResourceUse = reply.ResourceUse! with { McpOperation = null } },
            _ => reply,
        };
        if (fault is "legacy-context") { context = ResourceParserContext(2, ReadOnlyCapabilityCatalog.Version); }
        if (fault is "unconstrained-context")
        {
            context = new(context.Provenance, context.SystemPolicy, context.UserRequest, context.Evidence,
                context.ToolMode, context.Wire);
        }
        if (fault is "legacy-context" or "no-context" or "unconstrained-context")
        { reply = reply with { ResourceUse = null }; }
        Action create = () => ModelToolProtocol.CreateToolResult(new("mcp", ConversationMcpTool.Id, fault is "bad-input" ? "{}" : input), reply,
            context: fault is "no-context" ? null : context);
        create.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("""{"identity":"search","identity":"search","arguments":"{}"}""")]
    [InlineData("""{"kind":"tool","kind":"tool","arguments":"{}"}""")]
    [InlineData("""{"kind":"tool","identity":"search","identity":"search"}""")]
    public void FreshMcpPrimitiveReaderRejectsMissingFieldsEvenWhenSuppliedDuplicateElements(string input)
    {
        using var document = JsonDocument.Parse(input);
        Action read = () => ConversationMcpOperation.Read(document.RootElement);
        read.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("capabilities")]
    [InlineData("descriptor")]
    [InlineData("readiness")]
    [InlineData("runtimes")]
    [InlineData("runtime")]
    [InlineData("sessions")]
    [InlineData("customizations")]
    [InlineData("settings")]
    [InlineData("metrics")]
    [InlineData("provider")]
    [InlineData("maintenance")]
    [InlineData("metadata")]
    [InlineData("screen")]
    [InlineData("images")]
    [InlineData("page")]
    [InlineData("null-text")]
    [InlineData("null-revision")]
    [InlineData("oversize")]
    public void FreshMcpRejectsMixedPayloadsMissingTextAndCompleteResultOverflow(string fault)
    {
        var context = ResourceParserContext(3, ConversationMcpTool.Id);
        var capture = Kora.Core.UnitTests.Tools.ScreenToolsTests.CaptureReply();
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, "fresh",
            Mcp: new("mcp.search", new string('a', 64), DateTimeOffset.UnixEpoch, "inert", null));
        reply = fault switch
        {
            "capabilities" => reply with { Capabilities = new([], 0, null) },
            "descriptor" => reply with { Descriptor = ConversationMcpTool.Descriptor },
            "readiness" => reply with { Readiness = new([], 0, null) },
            "runtimes" => reply with { Runtimes = new([], 0, null) },
            "runtime" => reply with { Runtime = new("local", RuntimeLocality.Local, CapabilityAvailability.NotObserved, null, "unobserved", null, false) },
            "sessions" => reply with { Sessions = new([], 0, null) },
            "customizations" => reply with { Customizations = new([], 0, null) },
            "settings" => reply with { Settings = new([], 0, null) },
            "metrics" => reply with { SessionMetrics = new(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 0, 0, 0, 0, 0, []) },
            "provider" => reply with { ProviderSettings = new() },
            "maintenance" => reply with { Maintenance = new("1", default, default, "extra") },
            "metadata" => reply with { SessionMetadata = FreshMetadataReply(context).SessionMetadata },
            "screen" => reply with { Screen = capture.Screen },
            "images" => reply with { Images = capture.Images },
            "page" => reply with { WebPage = new(context.Provenance.Request, new("https://example.com/"), new("https://example.com/"),
                DateTimeOffset.UnixEpoch, "extra", false, "text/plain", false) },
            "null-text" => reply with { Mcp = reply.Mcp! with { Text = null! } },
            "null-revision" => reply with { Mcp = reply.Mcp! with { SourceRevision = null! } },
            "oversize" => reply with { Mcp = reply.Mcp! with { Text = new string('x', ReadOnlyCapabilityCatalog.Limits.MaximumOutputUtf8Bytes + 1) } },
            _ => throw new InvalidOperationException("Unknown mixed-payload case."),
        };
        Action bind = () => ConversationResourceResultUse.CreateMcp(context.Provenance, new(Guid.NewGuid()),
            new(McpCapabilityKind.Tool, "search", "{}"), reply);
        bind.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("null", null)]
    [InlineData("{}", null)]
    [InlineData("""[{"Text":"inert","Extra":"unreviewed"}]""", null)]
    [InlineData("""[{"Text":"inert","Role":"system"}]""", null)]
    [InlineData("""[{"Text":"inert"}]""", "{}")]
    public void FreshMcpTextPrimitivesRequireCompleteSupportedBlocksWithoutStructuredSubstitutions(string text, string? structured)
    {
        var context = ResourceParserContext(3, ConversationMcpTool.Id);
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, "fresh",
            Mcp: new("review", new string('a', 64), DateTimeOffset.UnixEpoch, text, structured));
        Action bind = () => ConversationResourceResultUse.CreateMcp(context.Provenance, new(Guid.NewGuid()),
            new(McpCapabilityKind.Prompt, "review", "{}"), reply);
        bind.Should().Throw<InvalidDataException>();
    }
}
