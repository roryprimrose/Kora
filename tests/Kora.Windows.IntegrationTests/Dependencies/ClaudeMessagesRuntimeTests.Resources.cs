using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Tools;
using Kora.Windows.Dependencies;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class ClaudeMessagesRuntimeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NativeMetadataProposalRequiresItsCapturedConversationResourceDescriptor(bool included)
    {
        var fixture = new ClaudeAccountBrokerTests.Fixture();
        await using var broker = fixture.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Windows, HostOperation.Request);
        await broker.SignInAsync(ClaudeAccountBrokerTests.Fixture.Credential, () => true, Token);
        var catalogue = await broker.ObserveAsync(Token);
        var profile = fixture.Profile(catalogue);
        var limits = new ModelTurnConstraints(3, [included ? SessionMetadataTool.Id : ReadOnlyCapabilityCatalog.Version],
            1, 2, 32768, 4096, 15000);
        var envelope = new ModelContextEnvelope(root.Request, "Use only admitted fresh resources.",
            "Current session metadata", [], fixture.Time.GetUtcNow(), fixture.Time.GetUtcNow().AddMinutes(1),
            ModelToolMode.InteractiveConversation, limits);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), root.Request, catalogue.Models[0].Selection);
        var context = ModelToolProtocol.ReadContext(envelope.Serialize(), provenance);
        fixture.Respond = message => ClaudeAccountBrokerTests.Fixture.Json(
            message.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal)
                ? """{"input_tokens":25}"""
                : HostedClaudeSessionRequestTests.Proposal(
                    $$$"""{"type":"tool_use","id":"metadata_1","name":"{{{ClaudeToolMessages.Name(SessionMetadataTool.Id)}}}","input":{}}"""));
        await using var runtime = new ClaudeMessagesRuntime(broker, fixture.Time,
            NullLogger<ClaudeMessagesRuntime>.Instance, fixture.CreateHttp);
        await using var transport = (await runtime.OpenToolTurnAsync(provenance, profile, envelope,
            (_, _) => ValueTask.FromResult(true), _ => ValueTask.FromResult(true), Token))!;

        var reply = await transport.CompleteAsync(ChatRequest(provenance, profile, context, [], 1), Token);

        reply.Outcome.Should().Be(included ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.Unknown);
        if (included)
        {
            var call = reply.Message.Should().BeOfType<ModelAssistantToolCalls>().Which.Calls.Should().ContainSingle().Subject;
            call.CapabilityId.Should().Be(SessionMetadataTool.Id);
            call.InputJson.Should().Be("{}");
        }
        else { reply.Message.Should().BeNull(); }
        fixture.Requests.Count(item => item.Method is "POST").Should().Be(2);
    }
}
