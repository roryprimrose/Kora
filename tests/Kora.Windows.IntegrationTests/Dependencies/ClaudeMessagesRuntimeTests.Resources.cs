using System.Text.Json;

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
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    public async Task NativeResourceProposalRequiresItsCapturedConversationDescriptor(bool included, bool page, bool mcp = false)
    {
        var fixture = new ClaudeAccountBrokerTests.Fixture();
        await using var broker = fixture.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Windows, HostOperation.Request);
        await broker.SignInAsync(ClaudeAccountBrokerTests.Fixture.Credential, () => true, Token);
        var catalogue = await broker.ObserveAsync(Token);
        var profile = fixture.Profile(catalogue);
        var capability = mcp ? Kora.Core.Mcp.ConversationMcpTool.Id
            : page ? Kora.Core.Network.WebPageCapability.Id : SessionMetadataTool.Id;
        var input = mcp ? """{"kind":"tool","identity":"search","arguments":"{}"}"""
            : page ? """{"address":"https://example.com/"}""" : "{}";
        var limits = new ModelTurnConstraints(3, [included ? capability : ReadOnlyCapabilityCatalog.Version],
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
                    $$$"""{"type":"tool_use","id":"resource_1","name":"{{{ClaudeToolMessages.Name(capability)}}}","input":{{{input}}}}"""));
        await using var runtime = new ClaudeMessagesRuntime(broker, fixture.Time,
            NullLogger<ClaudeMessagesRuntime>.Instance, fixture.CreateHttp);
        await using var transport = (await runtime.OpenToolTurnAsync(provenance, profile, envelope,
            (_, _) => ValueTask.FromResult(true), _ => ValueTask.FromResult(true), Token))!;

        var reply = await transport.CompleteAsync(ChatRequest(provenance, profile, context, [], 1), Token);

        reply.Outcome.Should().Be(included ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.Unknown);
        if (included)
        {
            var call = reply.Message.Should().BeOfType<ModelAssistantToolCalls>().Which.Calls.Should().ContainSingle().Subject;
            call.CapabilityId.Should().Be(capability);
            call.InputJson.Should().Be(input);
        }
        else { reply.Message.Should().BeNull(); }
        fixture.Requests.Count(item => item.Method is "POST").Should().Be(2);
    }

    [Theory]
    [InlineData(ModelReplySize.Small)]
    [InlineData(ModelReplySize.Medium)]
    [InlineData(ModelReplySize.ExtraLarge)]
    public async Task ModelScriptDeclarationDescribesTheRestrictedSessionAndItsResultContinuesAsAnAdmittedHostedSend(
        ModelReplySize size)
    {
        var fixture = new ClaudeAccountBrokerTests.Fixture
        {
            ModelsJson = ClaudeAccountBrokerTests.Fixture.Page([ClaudeAccountBrokerTests.Fixture.Model(maxTokens: 128_000)]),
        };
        await using var broker = fixture.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Windows, HostOperation.Request);
        await broker.SignInAsync(ClaudeAccountBrokerTests.Fixture.Credential, () => true, Token);
        var catalogue = await broker.ObserveAsync(Token);
        var profile = fixture.Profile(catalogue);
        var budget = ModelReplySizes.OutputUtf8Bytes(size);
        const string input = """{"script":"Get-ChildItem C:\\Data","purpose":"List the Data folder."}""";
        var limits = new ModelTurnConstraints(3, [Kora.Core.Scripts.ConversationScriptTool.Id], 1, 2, 32768, budget, 15000);
        var envelope = new ModelContextEnvelope(root.Request, "Use only the reviewed script.", "List my Data folder.", [],
            fixture.Time.GetUtcNow(), fixture.Time.GetUtcNow().AddMinutes(1), ModelToolMode.InteractiveConversation, limits);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), root.Request, catalogue.Models[0].Selection);
        var context = ModelToolProtocol.ReadContext(envelope.Serialize(), provenance);
        var name = ClaudeToolMessages.Name(Kora.Core.Scripts.ConversationScriptTool.Id);
        fixture.Respond = message => ClaudeAccountBrokerTests.Fixture.Json(
            message.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal)
                ? """{"input_tokens":25}"""
                : fixture.Requests.Count(item => item.Method is "POST") < 3
                    ? HostedClaudeSessionRequestTests.Proposal($$$"""{"type":"tool_use","id":"script_1","name":"{{{name}}}","input":{{{input}}}}""")
                    : Answer);
        var admitted = new List<ClaudeTransmission>();
        await using var runtime = new ClaudeMessagesRuntime(broker, fixture.Time,
            NullLogger<ClaudeMessagesRuntime>.Instance, fixture.CreateHttp);
        await using var transport = (await runtime.OpenToolTurnAsync(provenance, profile, envelope,
            (transmission, _) => { admitted.Add(transmission); return ValueTask.FromResult(true); },
            _ => ValueTask.FromResult(true), Token))!;

        var first = await transport.CompleteAsync(ChatRequest(provenance, profile, context, [], 1), Token);
        var call = first.Message.Should().BeOfType<ModelAssistantToolCalls>().Which.Calls.Should().ContainSingle().Subject;
        call.CapabilityId.Should().Be(Kora.Core.Scripts.ConversationScriptTool.Id);
        var declaration = System.Text.Encoding.UTF8.GetString(fixture.Requests.First(item => item.Method is "POST").Body);
        declaration.Should().Contain(name).And.Contain("ConstrainedLanguage").And.Contain("Start-KoraProgram")
            .And.Contain("up to " + (budget / 2).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " bytes")
            .And.Contain("\"maxLength\":" + (budget / 2).ToString(System.Globalization.CultureInfo.InvariantCulture));
        // max_tokens follows the turn's reply size, within the model's own 128,000-token limit.
        fixture.Requests.Where(item => item.Method is "POST" && item.Uri.EndsWith("/v1/messages", StringComparison.Ordinal))
            .Select(item => JsonDocument.Parse(item.Body).RootElement.GetProperty("max_tokens").GetInt32())
            .Should().AllSatisfy(tokens => tokens.Should().Be(budget));
        var reply = Kora.Core.Scripts.ConversationScriptTool.CreateReply(
            new(Kora.Core.Scripts.ScriptRunOutcome.Completed, "notes.txt"), budget);
        reply = reply with { ResourceUse = ConversationResourceResultUse.CreateScript(provenance, new(Guid.NewGuid()), reply, budget) };
        var result = ModelToolProtocol.CreateToolResult(call, reply, context: context);
        var second = await transport.CompleteAsync(ChatRequest(provenance, profile, context, [first.Message!, result], 2), Token);

        second.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        second.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be("genuine exact answer");
        admitted.Should().HaveCount(4, "each round's Count Tokens and Messages POSTs are admitted separately");
        foreach (var post in admitted)
        {
            using var wire = JsonDocument.Parse(post.Body.ToArray());
            AssertSystemInstruction(wire.RootElement, context.SystemPolicy);
        }
        System.Text.Encoding.UTF8.GetString(fixture.Requests.Last(item => item.Method is "POST").Body)
            .Should().Contain("notes.txt").And.Contain("The script ran.");
    }
}
