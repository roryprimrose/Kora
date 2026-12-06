using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class WindowsOllamaToolTransportTests
{
    [Theory]
    [InlineData(4_096, 6_000, false)]
    [InlineData(8_192, 6_000, true)]
    [InlineData(8_192, 12_000, false)]
    [InlineData(32_768, 12_000, true)]
    public async Task TheOnDeviceOutputLimitFollowsTheTurnsCapturedReplySize(int budget, int length, bool admitted)
    {
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        var answer = new string('a', length);
        fixture.Chat = (message, _) => Task.FromResult(Json(message, JsonSerializer.Serialize(new
        {
            model = Model,
            done = true,
            message = new { role = "assistant", content = answer },
        })));
        var limits = new ModelTurnConstraints(3, [SessionMetadataTool.Id], 1, 2, 32768, budget, 15000);
        var envelope = new ModelContextEnvelope(fixture.RequestIdentity, "Answer briefly.", "Describe this session",
            [], fixture.Time.GetUtcNow(), fixture.Time.GetUtcNow().AddMinutes(1), ModelToolMode.InteractiveConversation, limits);
        var request = ModelToolProtocol.CreateRequest(fixture.Provenance, fixture.Profile,
            ModelToolProtocol.ReadContext(envelope.Serialize(), fixture.Provenance), [], 1);
        request.Budget.OutputUtf8Bytes.Should().Be(budget);

        var reply = await fixture.Transport.CompleteAsync(request, Token);

        reply.Outcome.Should().Be(admitted ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.Denied);
        if (admitted) { reply.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be(answer); }
        else { reply.Message.Should().BeNull(); }
        fixture.Bodies.Should().ContainSingle();
    }
}
