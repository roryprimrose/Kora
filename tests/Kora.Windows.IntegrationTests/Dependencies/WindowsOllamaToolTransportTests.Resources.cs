using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class WindowsOllamaToolTransportTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NativeMetadataProposalRequiresItsCapturedConversationResourceDescriptor(bool included)
    {
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        fixture.Chat = (message, _) => Task.FromResult(Json(message, JsonSerializer.Serialize(new
        {
            model = Model,
            done = true,
            message = new
            {
                role = "assistant",
                content = "",
                tool_calls = new[]
                {
                    new { id = "metadata_1", type = "function",
                        function = new { name = SessionMetadataTool.Id, arguments = new Dictionary<string, string>(StringComparer.Ordinal) } },
                },
            },
        })));
        var limits = new ModelTurnConstraints(3, [included ? SessionMetadataTool.Id : ReadOnlyCapabilityCatalog.Version],
            1, 2, 32768, 4096, 15000);
        var envelope = new ModelContextEnvelope(fixture.RequestIdentity, "Use only admitted fresh resources.",
            "Current session metadata", [], fixture.Time.GetUtcNow(), fixture.Time.GetUtcNow().AddMinutes(1),
            ModelToolMode.InteractiveConversation, limits);
        var request = ModelToolProtocol.CreateRequest(fixture.Provenance, fixture.Profile,
            ModelToolProtocol.ReadContext(envelope.Serialize(), fixture.Provenance), [], 1);

        var reply = await fixture.Transport.CompleteAsync(request, Token);

        reply.Outcome.Should().Be(included ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.Denied);
        if (included)
        {
            var call = reply.Message.Should().BeOfType<ModelAssistantToolCalls>().Which.Calls.Should().ContainSingle().Subject;
            call.CapabilityId.Should().Be(SessionMetadataTool.Id);
            call.InputJson.Should().Be("{}");
        }
        else { reply.Message.Should().BeNull(); }
        fixture.Bodies.Should().ContainSingle();
    }
}
