using System.Text;

using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Dependencies;

public sealed partial class ModelToolProtocolTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"id":"10000000-0000-0000-0000-000000000001"}""")]
    [InlineData("""{"name":"Exact subject"}""")]
    public void MetadataParserUsesOnlyTheCapturedResourceCatalogueForConversationSelectors(string input)
    {
        var context = ResourceParserContext(3, SessionMetadataTool.Id);
        var wire = Encoding.UTF8.GetBytes("""{"kind":"toolCalls","calls":[""" + Tool("metadata", SessionMetadataTool.Id, input) + "]}");
        var parsed = (ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(wire, context: context);
        parsed.Calls.Should().ContainSingle().Which.InputJson.Should().Be(input);
        Action omitted = () => ModelToolProtocol.ParseAssistant(wire,
            context: ResourceParserContext(3, ReadOnlyCapabilityCatalog.Version));
        omitted.Should().Throw<InvalidDataException>();
        if (input is "{}" || input.Contains("\"name\"", StringComparison.Ordinal))
        {
            Action legacy = () => ModelToolProtocol.ParseAssistant(wire);
            legacy.Should().Throw<InvalidDataException>();
            Action previousConversation = () => ModelToolProtocol.ParseAssistant(wire,
                context: ResourceParserContext(2, ReadOnlyCapabilityCatalog.Version));
            previousConversation.Should().Throw<InvalidDataException>();
        }
        else
        {
            ((ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(wire)).Calls.Should().ContainSingle();
            var unconstrained = new ModelToolContext(context.Provenance, context.SystemPolicy, context.UserRequest,
                context.Evidence, context.ToolMode, context.Wire);
            ((ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(wire, context: unconstrained)).Calls.Should().ContainSingle();
        }
    }

    [Theory]
    [InlineData("""{"id":"unknown"}""")]
    [InlineData("""{"name":""}""")]
    [InlineData("""{"id":"10000000-0000-0000-0000-000000000001","name":"Exact subject"}""")]
    public void CapturedResourceCatalogueDoesNotRepairInvalidMetadataSelectors(string input)
    {
        var context = ResourceParserContext(3, SessionMetadataTool.Id);
        var wire = Encoding.UTF8.GetBytes("""{"kind":"toolCalls","calls":[""" + Tool("metadata", SessionMetadataTool.Id, input) + "]}");
        Action parse = () => ModelToolProtocol.ParseAssistant(wire, context: context);
        parse.Should().Throw<InvalidDataException>();
    }

    private static ModelToolContext ResourceParserContext(int version, params string[] capabilities)
    {
        var provenance = Provenance();
        var constraints = new ModelTurnConstraints(version, [.. capabilities], capabilities.Length,
            capabilities.Length + 1, 32768, 4096, 15000);
        var envelope = new ModelContextEnvelope(provenance.Request, "Use only admitted fresh resources.", "Original request", [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(15),
            ModelToolMode.InteractiveConversation, constraints);
        return ModelToolProtocol.ReadContext(envelope.Serialize(), provenance);
    }
}
