using System.Security.Cryptography;
using System.Text;

using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Dependencies;

public sealed partial class ModelToolProtocolTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FreshPageProposalRequiresItsCapturedDescriptor(bool included)
    {
        var context = ResourceParserContext(3, included ? Kora.Core.Network.WebPageCapability.Id : ReadOnlyCapabilityCatalog.Version);
        Func<ModelAssistantMessage> parse = () => ModelToolProtocol.ParseAssistant(
            """{"kind":"toolCalls","calls":[{"callId":"page","capabilityId":"network.get_web_page","input":{"address":"https://example.com/"}}]}"""u8,
            context: context);
        if (included) { parse().Should().BeOfType<ModelAssistantToolCalls>(); }
        else { parse.Should().Throw<InvalidDataException>(); }
    }

    [Fact]
    public void LegacyPageResultRetainsLocalOnlyShapeUnderItsUnconstrainedContext()
    {
        var provenance = Provenance();
        var envelope = new ModelContextEnvelope(provenance.Request, "Legacy local page.", "Read page.", [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(15), ModelToolMode.LocalWebPage);
        var context = ModelToolProtocol.ReadContext(envelope.Serialize(), provenance);
        var address = new Uri("https://example.com/");
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, "retrieved", WebPage:
            new(provenance.Request, address, address, DateTimeOffset.UnixEpoch, "legacy inert text", false, "text/plain"));
        var call = new ModelToolCall("page", Kora.Core.Network.WebPageCapability.Id, """{"address":"https://example.com/"}""");
        var result = ModelToolProtocol.CreateToolResult(call, reply, context: context);
        result.ResourceUse.Should().BeNull();
        ModelToolProtocol.CreateRequest(provenance, null, context, [new ModelAssistantToolCalls([call]), result], 2)
            .Messages.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("id")]
    [InlineData("name")]
    public void FreshMetadataResultsKeepHostBindingAcrossContinuationWithoutSerializingIt(string selector)
    {
        var context = ResourceParserContext(3, SessionMetadataTool.Id);
        var reply = FreshMetadataReply(context);
        var input = selector switch
        {
            "id" => "{\"id\":\"" + reply.SessionMetadata!.SessionId + "\"}",
            "name" => """{"name":"Exact subject"}""",
            _ => "{}",
        };
        var call = new ModelToolCall("metadata", SessionMetadataTool.Id, input);
        var result = ModelToolProtocol.CreateToolResult(call, reply, context: context);
        result.ResourceUse.Should().BeSameAs(reply.ResourceUse);
        result.Result.Should().Equal(CapabilityReplyWire.Serialize(reply with { ResourceUse = null }));
        Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(result)).Should().NotContain("ResourceUse");
        ModelToolProtocol.CreateRequest(context.Provenance, null, context,
            [new ModelAssistantToolCalls([call]), result], 2).Messages.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("changed-result")]
    [InlineData("other-turn")]
    [InlineData("wrong-capability")]
    [InlineData("wrong-source")]
    [InlineData("missing-metadata")]
    [InlineData("wrong-current")]
    [InlineData("wrong-id")]
    [InlineData("wrong-name")]
    [InlineData("omitted")]
    [InlineData("old-context")]
    [InlineData("invalid-selector")]
    [InlineData("no-context")]
    [InlineData("unconstrained-context")]
    public void FreshMetadataCannotBeReboundToAnotherResultSelectorTurnOrCatalogue(string change)
    {
        var context = ResourceParserContext(3, SessionMetadataTool.Id);
        var reply = FreshMetadataReply(context);
        var input = "{}";
        var capability = SessionMetadataTool.Id;
        if (change is "missing") { reply = reply with { ResourceUse = null }; }
        if (change is "changed-result") { reply = reply with { SessionMetadata = reply.SessionMetadata! with { Active = false } }; }
        if (change is "other-turn") { reply = reply with { ResourceUse = reply.ResourceUse! with { Execution = Provenance() } }; }
        if (change is "wrong-capability") { capability = ReadOnlyCapabilityCatalog.Version; }
        if (change is "wrong-source") { reply = reply with { ResourceUse = reply.ResourceUse! with
            { Source = reply.ResourceUse.Source with { CapabilityId = Kora.Core.Network.LocalWebPageTool.Descriptor.Id } } }; }
        if (change is "missing-metadata") { reply = reply with { SessionMetadata = null }; }
        if (change is "wrong-current")
        {
            reply = reply with { SessionMetadata = reply.SessionMetadata! with { SessionId = Guid.NewGuid().ToString("D") } };
            reply = reply with { ResourceUse = ConversationResourceResultUse.Create(context.Provenance, new(Guid.NewGuid()), reply) };
        }
        if (change is "wrong-id") { input = "{\"id\":\"" + Guid.NewGuid().ToString("D") + "\"}"; }
        if (change is "wrong-name") { input = """{"name":"Other subject"}"""; }
        if (change is "omitted") { context = ResourceParserContext(3, ReadOnlyCapabilityCatalog.Version); }
        if (change is "old-context") { context = ResourceParserContext(2, ReadOnlyCapabilityCatalog.Version); }
        if (change is "invalid-selector") { input = """{"unknown":true}"""; }
        if (change is "unconstrained-context")
        {
            context = new(context.Provenance, context.SystemPolicy, context.UserRequest, [], context.ToolMode, context.Wire);
        }
        Action create = () => ModelToolProtocol.CreateToolResult(new("metadata", capability, input), reply,
            context: change is "no-context" ? null : context);
        create.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("version")]
    [InlineData("mode")]
    [InlineData("capability")]
    [InlineData("catalogue")]
    public void FreshMetadataBindingRejectsAnUnadvertisedOrForeignContinuationEvenWithExactBytes(string fault)
    {
        var context = ResourceParserContext(3, SessionMetadataTool.Id);
        var reply = FreshMetadataReply(context);
        var constraints = fault is "catalogue"
            ? new ModelTurnConstraints(3, [ReadOnlyCapabilityCatalog.Version], 1, 2, 32768, 4096, 15000)
            : fault is "version" ? null : context.Constraints;
        var altered = new ModelToolContext(context.Provenance, context.SystemPolicy, context.UserRequest, [],
            fault is "mode" ? ModelToolMode.ReadOnly : context.ToolMode, context.Wire, constraints);
        Action validate = () => reply.ResourceUse!.Validate(altered,
            fault is "capability" ? ReadOnlyCapabilityCatalog.Version : SessionMetadataTool.Id, CapabilityReplyWire.Serialize(reply));
        validate.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("substituted")]
    [InlineData("malformed")]
    [InlineData("null")]
    public void FreshMetadataHistoryRefusesMissingBindingsSubstitutionAndMalformedHostBytes(string change)
    {
        var context = ResourceParserContext(3, SessionMetadataTool.Id);
        var reply = FreshMetadataReply(context);
        var call = new ModelToolCall("metadata", SessionMetadataTool.Id, "{}");
        var wire = change is "malformed" ? "{"u8.ToArray()
            : change is "null" ? "null"u8.ToArray() : CapabilityReplyWire.Serialize(reply);
        var use = reply.ResourceUse!;
        if (change is "malformed" or "null")
        { use = use with { Source = use.Source with { ResultDigest = Convert.ToHexStringLower(SHA256.HashData(wire)) } }; }
        if (change is "substituted") { wire = CapabilityReplyWire.Serialize(reply with
            { SessionMetadata = reply.SessionMetadata! with { Active = false } }); }
        var result = new ModelToolResultMessage("metadata", SessionMetadataTool.Id, [.. wire],
            resourceUse: change is "missing" ? null : use);
        Action create = () => ModelToolProtocol.CreateRequest(context.Provenance, null, context,
            [new ModelAssistantToolCalls([call]), result], 2);
        create.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void FreshMetadataBindingRequiresAClosedSuccessfulSnapshot()
    {
        var context = ResourceParserContext(3, SessionMetadataTool.Id);
        var reply = FreshMetadataReply(context);
        Action absent = () => ConversationResourceResultUse.Create(context.Provenance, new(Guid.NewGuid()),
            new(CapabilityOutcome.Succeeded, "not-metadata"));
        absent.Should().Throw<InvalidDataException>();
        Action extra = () => ConversationResourceResultUse.Create(context.Provenance, new(Guid.NewGuid()),
            reply with { Version = new("1", "extra") });
        extra.Should().Throw<InvalidDataException>();
        SessionMetadataTool.Matches(reply with
        { Images = [Kora.Core.UnitTests.Tools.ScreenToolsTests.CaptureReply().Images[0]] }, reply.SessionMetadata!.SessionId)
            .Should().BeFalse();
        SessionMetadataTool.Matches(reply with
        { Screen = Kora.Core.UnitTests.Tools.ScreenToolsTests.CaptureReply().Screen }, reply.SessionMetadata.SessionId)
            .Should().BeFalse();
        var tool = new Kora.Core.Mcp.McpModelTool("mcp.search",
            """{"type":"object","properties":{},"required":[],"additionalProperties":false}""");
        Action external = () => ModelToolProtocol.CreateToolResult(new("metadata", SessionMetadataTool.Id, "{}"), reply, tool, context);
        external.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void FreshMetadataHistoryCanContinueWithAnotherAdmittedObservationWithoutLosingItsBinding()
    {
        var context = ResourceParserContext(3, SessionMetadataTool.Id, ReadOnlyCapabilityCatalog.Version);
        var reply = FreshMetadataReply(context);
        var call = new ModelToolCall("metadata", SessionMetadataTool.Id, "{}");
        var result = ModelToolProtocol.CreateToolResult(call, reply, context: context);
        var versionCall = new ModelToolCall("version", ReadOnlyCapabilityCatalog.Version, "{}");
        var version = ModelToolProtocol.CreateToolResult(versionCall,
            new(CapabilityOutcome.Succeeded, "observed", Version: new("1", "recorded")), context: context);
        var continued = ModelToolProtocol.CreateRequest(context.Provenance, null, context,
            [new ModelAssistantToolCalls([call]), result, new ModelAssistantToolCalls([versionCall]), version], 3);
        continued.Messages.OfType<ModelToolResultMessage>().First().ResourceUse.Should().BeSameAs(reply.ResourceUse);
    }

    private static CapabilityReply FreshMetadataReply(ModelToolContext context)
    {
        var snapshot = SessionMetadataSnapshot.From(new(new(new(context.Provenance.Request.SessionId, new(1), true), null),
            SessionWorkOverviewAvailability.ReadUnavailable, null)) with { Name = "Exact subject" };
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, SessionMetadataTool.ResultReason, SessionMetadata: snapshot);
        return reply with { ResourceUse = ConversationResourceResultUse.Create(context.Provenance, new(Guid.NewGuid()), reply) };
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("legacy-local")]
    [InlineData("missing-binding")]
    [InlineData("other-request")]
    [InlineData("other-destination")]
    [InlineData("changed-text")]
    [InlineData("other-turn")]
    [InlineData("omitted")]
    [InlineData("old-context")]
    [InlineData("bad-input")]
    public void FreshPageResultsStayBoundToExactBytesAddressRequestAndCapturedCatalogue(string fault)
    {
        var context = ResourceParserContext(3, Kora.Core.Network.WebPageCapability.Id);
        var address = new Uri("https://example.com/");
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, "retrieved", WebPage:
            new(context.Provenance.Request, address, address, DateTimeOffset.UnixEpoch, "inert page", false, "text/plain", false));
        reply = reply with { ResourceUse = ConversationResourceResultUse.Create(context.Provenance, new(Guid.NewGuid()), reply) };
        if (fault is "legacy-local") { reply = reply with { WebPage = reply.WebPage! with { LocalOnly = true } }; }
        if (fault is "missing-binding") { reply = reply with { ResourceUse = null }; }
        if (fault is "other-request") { reply = reply with { WebPage = reply.WebPage! with { Request = Provenance().Request } }; }
        if (fault is "other-destination") { reply = reply with { WebPage = reply.WebPage! with { FinalAddress = new("https://other.example/") } }; }
        if (fault is "changed-text") { reply = reply with { WebPage = reply.WebPage! with { Text = "substituted" } }; }
        if (fault is "other-turn") { reply = reply with { ResourceUse = reply.ResourceUse! with { Execution = Provenance() } }; }
        if (fault is "omitted") { context = ResourceParserContext(3, ReadOnlyCapabilityCatalog.Version); }
        if (fault is "old-context") { context = ResourceParserContext(2, ReadOnlyCapabilityCatalog.Version); }
        var call = new ModelToolCall("page", Kora.Core.Network.WebPageCapability.Id, """{"address":"https://example.com/"}""");
        if (fault is "bad-input") { call = new("page", Kora.Core.Network.WebPageCapability.Id, """{"unknown":true}"""); }
        if (fault is "valid")
        {
            var result = ModelToolProtocol.CreateToolResult(call, reply, context: context);
            result.ResourceUse.Should().BeSameAs(reply.ResourceUse);
            Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(result)).Should().NotContain("ResourceUse");
            ModelToolProtocol.CreateRequest(context.Provenance, null, context,
                [new ModelAssistantToolCalls([call]), result], 2).Messages.Should().HaveCount(2);
        }
        else
        {
            Action create = () => ModelToolProtocol.CreateToolResult(call, reply, context: context);
            create.Should().Throw<InvalidDataException>();
        }
    }

    [Theory]
    [InlineData("local")]
    [InlineData("request")]
    [InlineData("shape")]
    [InlineData("screen")]
    [InlineData("images")]
    public void FreshPageBindingNeverPromotesAnOldLocalPageOrMixedResult(string fault)
    {
        var context = ResourceParserContext(3, Kora.Core.Network.WebPageCapability.Id);
        var address = new Uri("https://example.com/");
        var page = new Kora.Core.Network.LocalWebPageResult(
            fault is "request" ? Provenance().Request : context.Provenance.Request,
            address, address, DateTimeOffset.UnixEpoch, "inert", false, "text/plain", fault is "local");
        var capture = Kora.Core.UnitTests.Tools.ScreenToolsTests.CaptureReply();
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, "retrieved", WebPage: page,
            Version: fault is "shape" ? new("1", "extra") : null,
            Screen: fault is "screen" ? capture.Screen : null)
        { Images = fault is "images" ? capture.Images : [] };
        Action create = () => ConversationResourceResultUse.Create(context.Provenance, new(Guid.NewGuid()), reply);
        create.Should().Throw<InvalidDataException>();
    }
}
