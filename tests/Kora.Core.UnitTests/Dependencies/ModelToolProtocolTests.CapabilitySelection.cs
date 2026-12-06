using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Network;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Dependencies;

public sealed partial class ModelToolProtocolTests
{
    [Theory]
    [InlineData("unknown", 1)]
    [InlineData("ask_user", 1)]
    [InlineData("customizations.get", 0)]
    public void Version_two_constraints_reject_unknown_question_or_uncallable_selections(string id, int calls)
    {
        var create = () => new ModelTurnConstraints(2, [id], calls, 1, 16000, 2000, 1000);
        create.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(ModelToolMode.LocalWebPage)]
    [InlineData(ModelToolMode.McpReadOnly)]
    [InlineData(ModelToolMode.HostedClarification)]
    [InlineData(ModelToolMode.ReadOnly)]
    public void Version_two_constraints_cannot_advertise_customizations_in_another_mode(ModelToolMode mode)
    {
        var constraints = new ModelTurnConstraints(2, ["customizations.get"], 1, 2, 16000, 2000, 1000);
        var substitute = () => constraints.GetTools(mode);
        substitute.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Explicit_empty_version_two_selection_preserves_the_tool_free_zero_call_contract()
    {
        var empty = new ModelTurnConstraints(2, [], 0, 1, 16000, 2000, 1000);
        empty.GetTools(ModelToolMode.None).Should().BeEmpty();
        empty.GetTools(ModelToolMode.ReadOnly).Should().BeEmpty();
        var calling = new ModelTurnConstraints(2, [], 1, 2, 16000, 2000, 1000);
        var widening = () => calling.GetTools(ModelToolMode.None);
        widening.Should().Throw<InvalidDataException>();
        var scoped = new ModelTurnConstraints(2, [CustomizationDiscoveryTools.Get], 1, 2, 16000, 2000, 1000);
        scoped.GetTools(ModelToolMode.CustomizationDiscovery).Single().Id.Should().Be(CustomizationDiscoveryTools.Get);
    }

    [Fact]
    public void Version_two_constraints_restrict_the_conversation_screen_tools_but_version_one_cannot_name_them()
    {
        var screen = ScreenTools.Descriptors.Select(tool => tool.Id).ToArray();
        var restricted = new ModelTurnConstraints(2, [.. screen], 1, 2, 16000, 2000, 1000);
        restricted.GetTools(ModelToolMode.InteractiveConversation).Select(tool => tool.Id).Should().Equal(screen);
        restricted.Invoking(value => value.GetTools(ModelToolMode.ReadOnly)).Should().Throw<InvalidDataException>();
        var legacy = () => new ModelTurnConstraints(1, [ScreenTools.Capture], 1, 2, 16000, 2000, 1000);
        legacy.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Version_two_selection_admits_every_distinct_kora_tool_except_the_question_tool()
    {
        var selectable = Kora.Core.Mcp.KoraMcpCatalog.ToolIds
            .Where(id => !string.Equals(id, ModelToolProtocol.AskUserToolName, StringComparison.Ordinal)).ToArray();
        new ModelTurnConstraints(2, [.. selectable], 1, 2, 16000, 2000, 1000).ToolIds.Should().Equal(selectable);
        var oversized = () => new ModelTurnConstraints(2, [.. selectable, selectable[0]], 1, 2, 16000, 2000, 1000);
        oversized.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Conversation_resource_selection_round_trips_only_the_frozen_ordered_subset_and_versions()
    {
        var provenance = Provenance();
        var constraints = new ModelTurnConstraints(3, [SessionMetadataTool.Id, LocalWebPageTool.Descriptor.Id],
            2, 3, 16000, 2000, 1000);
        var envelope = new ModelContextEnvelope(provenance.Request, "policy", "input", [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(1),
            ModelToolMode.InteractiveConversation, constraints);
        var wire = envelope.Serialize();
        using var json = System.Text.Json.JsonDocument.Parse(wire);
        json.RootElement.GetProperty("ContextVersion").GetInt32().Should().Be(3);
        var context = ModelToolProtocol.ReadContext(wire, provenance);
        context.Tools.Should().Equal(SessionMetadataTool.ConversationDescriptor, LocalWebPageTool.Descriptor);
        context.Tools.Should().Equal(envelope.Tools);
        context.Constraints!.ToolIds.Should().Equal(constraints.ToolIds);
        ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation)
            .Should().NotContain(SessionMetadataTool.ConversationDescriptor).And.NotContain(LocalWebPageTool.Descriptor);
        ModelToolProtocol.GetTools(ModelToolMode.SessionMetadata).Should().Equal(SessionMetadataTool.Descriptor);
        envelope.RequireCompleteInputLimit();
        var request = ModelToolProtocol.CreateRequest(provenance, null, context, [], 1, new(16000, 2000));
        request.Budget.InputUtf8Bytes.Should().Be(16000);
        request.Budget.OutputUtf8Bytes.Should().Be(2000);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("question")]
    [InlineData("duplicate")]
    [InlineData("uncallable")]
    [InlineData("too-many")]
    public void Conversation_resource_selection_cannot_add_unadmitted_or_uncallable_tools(string fault)
    {
        var ids = fault switch
        {
            "unknown" => new[] { "process.execute" },
            "question" => [ModelToolProtocol.AskUserToolName],
            "duplicate" => [SessionMetadataTool.Id, SessionMetadataTool.Id],
            "too-many" => Enumerable.Repeat(SessionMetadataTool.Id, 128).ToArray(),
            _ => [SessionMetadataTool.Id],
        };
        var create = () => new ModelTurnConstraints(3, [.. ids], fault is "uncallable" ? 0 : 1,
            1, 16000, 2000, 1000);
        create.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(ModelToolMode.None)]
    [InlineData(ModelToolMode.ReadOnly)]
    [InlineData(ModelToolMode.SessionMetadata)]
    [InlineData(ModelToolMode.LocalWebPage)]
    public void Conversation_resource_selection_cannot_reinterpret_a_legacy_mode(ModelToolMode mode)
    {
        var constraints = new ModelTurnConstraints(3, [SessionMetadataTool.Id], 1, 2, 16000, 2000, 1000);
        constraints.Invoking(value => value.GetTools(mode)).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("version")]
    [InlineData("constraints-version")]
    [InlineData("digest")]
    [InlineData("order")]
    [InlineData("full-descriptors")]
    public void Conversation_resource_wire_cannot_substitute_legacy_authority_or_selected_descriptors(string fault)
    {
        var provenance = Provenance();
        var constraints = new ModelTurnConstraints(3, [SessionMetadataTool.Id, LocalWebPageTool.Descriptor.Id],
            2, 3, 16000, 2000, 1000);
        var envelope = new ModelContextEnvelope(provenance.Request, "policy", "input", [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(1),
            ModelToolMode.InteractiveConversation, constraints);
        var wire = System.Text.Json.Nodes.JsonNode.Parse(envelope.Serialize())!.AsObject();
        switch (fault)
        {
            case "version": wire["ContextVersion"] = 2; break;
            case "constraints-version": wire["Constraints"]!["Version"] = 2; break;
            case "digest": wire["ToolCatalogueDigest"] = new string('0', 64); break;
            case "order":
                wire["Tools"]![0] = LocalWebPageTool.Descriptor.Id;
                wire["Tools"]![1] = SessionMetadataTool.Id;
                break;
            case "full-descriptors":
                wire.Remove("ContextVersion");
                wire.Remove("ToolCatalogueDigest");
                wire["Tools"] = System.Text.Json.JsonSerializer.SerializeToNode(envelope.Tools);
                break;
        }
        var read = () => ModelToolProtocol.ReadContext(System.Text.Encoding.UTF8.GetBytes(wire.ToJsonString()), provenance);
        read.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Conversation_resource_catalogue_and_framing_count_toward_the_exact_complete_envelope_bound()
    {
        var provenance = Provenance();
        var constraints = new ModelTurnConstraints(3, [SessionMetadataTool.Id, LocalWebPageTool.Descriptor.Id],
            2, 3, ModelContextEnvelope.MaximumInputUtf8Bytes, 4096, 1000);
        ModelContextEnvelope Create(string body) => new(provenance.Request, "policy", body, [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(1),
            ModelToolMode.InteractiveConversation, constraints);
        var framing = Create("").Serialize().Length;
        var body = new string('x', ModelContextEnvelope.MaximumInputUtf8Bytes - framing);
        var exact = Create(body);
        exact.Serialize().Length.Should().Be(ModelContextEnvelope.MaximumInputUtf8Bytes);
        exact.RequireCompleteInputLimit();
        ModelToolProtocol.ReadContext(exact.Serialize(), provenance).UserRequest.Should().Be(body);
        var oversized = Create(body + "x");
        oversized.Serialize().Length.Should().Be(ModelContextEnvelope.MaximumInputUtf8Bytes + 1);
        oversized.Invoking(value => value.RequireCompleteInputLimit()).Should().Throw<InvalidDataException>();
        var read = () => ModelToolProtocol.ReadContext(oversized.Serialize(), provenance);
        read.Should().Throw<InvalidDataException>();
    }
}
