using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Network;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Conversation;

public sealed class ConversationResourceLineageTests
{
    [Theory]
    [InlineData(ModelProviderIdentity.Ollama, false, RequestOrigin.LocalUi)]
    [InlineData(ModelProviderIdentity.Claude, false, RequestOrigin.ActivatedVoice)]
    [InlineData(ModelProviderIdentity.Claude, true, RequestOrigin.LocalUi)]
    [InlineData(ModelProviderIdentity.Copilot, true, RequestOrigin.LocalUi)]
    public void RetainedResourceAnswerSurvivesRoundTripButOnlyItsUserTextMayEnterLaterHostedHistory(
        ModelProviderIdentity provider, bool metadata, RequestOrigin origin)
    {
        var message = Message(provider, origin);
        var legacy = JsonSerializer.Serialize(message);
        legacy.Should().NotContain("ResourceLineage");
        JsonSerializer.Deserialize<ConversationMessage>(legacy).Should().Be(message);
        var lineage = Lineage(message.Execution!, metadata);
        message = message with { ResourceLineage = lineage };
        message.Validate();
        var copy = JsonSerializer.Deserialize<ConversationMessage>(JsonSerializer.Serialize(message))!;
        copy.Validate();
        copy.Should().Be(message);
        new HashSet<ConversationResourceLineage> { lineage }.Should().Contain(copy.ResourceLineage!);
        var current = new HostRequest(new(Guid.NewGuid()), message.Request.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var history = new HostedConversationHistoryContext(current, "new original question",
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1));
        history.Include(new(copy, ConversationHistoryRole.Assistant)).Should().BeFalse();
        history.Include(new(copy, ConversationHistoryRole.User)).Should().BeTrue();
        var content = history.Context.Evidence.Should().ContainSingle().Subject.Content;
        content.Should().Contain(message.Body).And.NotContain(message.AssistantResponse!.Body)
            .And.NotContain("ResultDigest").And.NotContain("ResourceLineage");
    }

    [Theory]
    [InlineData("version")]
    [InlineData("provenance")]
    [InlineData("request")]
    [InlineData("invocation-root")]
    [InlineData("system")]
    [InlineData("turn")]
    [InlineData("selection")]
    [InlineData("default")]
    [InlineData("empty")]
    [InlineData("count")]
    [InlineData("null-source")]
    [InlineData("capability")]
    [InlineData("digest-null")]
    [InlineData("digest-length")]
    [InlineData("digest-character")]
    [InlineData("digest-uppercase")]
    [InlineData("duplicate-capability")]
    [InlineData("duplicate-invocation")]
    [InlineData("empty-invocation")]
    public void InvalidDerivationCannotBeRetainedAsHostLineage(string fault)
    {
        var provenance = Message(ModelProviderIdentity.Claude).Execution!;
        var lineage = Lineage(provenance, metadata: false);
        var first = lineage.Sources[0];
        var second = Lineage(provenance, metadata: true).Sources[0];
        lineage = fault switch
        {
            "version" => lineage with { Version = 2 },
            "provenance" => lineage with { Provenance = null! },
            "request" => lineage with { Provenance = provenance with { Request = null! } },
            "invocation-root" => lineage with { Provenance = provenance with
            {
                Request = new(provenance.Request.RequestId, provenance.Request.SessionId,
                    provenance.Request.TaskId, provenance.Request.Origin, new(Guid.NewGuid())),
            } },
            "system" => lineage with { Provenance = provenance with { Request = HostRequest.Create(RequestOrigin.HostSystem) } },
            "turn" => lineage with { Provenance = provenance with { Turn = default } },
            "selection" => lineage with { Provenance = provenance with { Selection = null! } },
            "default" => lineage with { Sources = default },
            "empty" => lineage with { Sources = [] },
            "count" => lineage with { Sources = [first, second, first] },
            "null-source" => lineage with { Sources = [null!] },
            "capability" => lineage with { Sources = [first with { CapabilityId = ReadOnlyCapabilityCatalog.Version }] },
            "digest-null" => lineage with { Sources = [first with { ResultDigest = null! }] },
            "digest-length" => lineage with { Sources = [first with { ResultDigest = "ab" }] },
            "digest-character" => lineage with { Sources = [first with { ResultDigest = new string('G', 64) }] },
            "digest-uppercase" => lineage with { Sources = [first with { ResultDigest = new string('A', 64) }] },
            "duplicate-capability" => lineage with { Sources = [first, first with { Invocation = new(Guid.NewGuid()) }] },
            "duplicate-invocation" => lineage with { Sources = [first, second with { Invocation = first.Invocation }] },
            _ => lineage with { Sources = [first with { Invocation = default }] },
        };
        lineage.Invoking(value => value.Validate()).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("foreign-turn")]
    [InlineData("failed")]
    [InlineData("legacy")]
    public void DerivationCannotAttachToAnotherExecutionOrAnUnsuccessfulOriginal(string fault)
    {
        var message = Message(ModelProviderIdentity.Claude);
        var lineage = Lineage(message.Execution!, metadata: true);
        message = fault switch
        {
            "foreign-turn" => message with
            { ResourceLineage = lineage with { Provenance = lineage.Provenance with { Turn = new(Guid.NewGuid()) } } },
            "failed" => message with { Outcome = ModelTurnOutcome.Unknown, AssistantResponse = null, ResourceLineage = lineage },
            _ => new(message.Request, message.Generation, message.Sequence, 2, message.SubmittedAt,
                message.Body, ModelTurnOutcome.Denied, ModelTurnReason.ProviderOutcome) { ResourceLineage = lineage },
        };
        message.Invoking(value => value.Validate()).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ExactMixedDerivationReadbackCannotSubstituteSourcesOrderOrOwningTurn()
    {
        var provenance = Message(ModelProviderIdentity.Claude).Execution!;
        var page = Lineage(provenance, metadata: false).Sources[0];
        var metadata = Lineage(provenance, metadata: true).Sources[0];
        var lineage = new ConversationResourceLineage(1, provenance, [page, metadata]);
        lineage.Validate();
        var copy = JsonSerializer.Deserialize<ConversationResourceLineage>(JsonSerializer.Serialize(lineage))!;
        copy.Validate();
        copy.Should().Be(lineage);
        (lineage with { Version = 2 }).Should().NotBe(lineage);
        (lineage with { Provenance = provenance with { Turn = new(Guid.NewGuid()) } }).Should().NotBe(lineage);
        (lineage with { Sources = [metadata, page] }).Should().NotBe(lineage);
        (lineage with { Sources = [page] }).Should().NotBe(lineage);
        lineage.Equals(null).Should().BeFalse();
    }

    private static ConversationResourceLineage Lineage(ModelTurnProvenance provenance, bool metadata) =>
        new(1, provenance, [new(metadata ? SessionMetadataTool.Id : LocalWebPageTool.Descriptor.Id,
            new(Guid.NewGuid()), string.Concat(Enumerable.Repeat("0123456789abcdef", 4)))]);

    private static ConversationMessage Message(ModelProviderIdentity provider, RequestOrigin origin = RequestOrigin.LocalUi)
    {
        var request = HostRequest.Create(origin);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request,
            ModelProviderSelection.OllamaCandidate with { Provider = provider });
        return new(request, new(1), 1, 3, DateTimeOffset.UnixEpoch, "original user text",
            ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome)
        {
            Version = 2, Execution = provenance, ExecutionMetadataRevision = 0,
            AssistantResponse = new(provenance, "private resource-derived answer"),
        };
    }
}
