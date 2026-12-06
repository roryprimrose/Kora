using AwesomeAssertions;

using Kora.Core.Conversation;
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
    [InlineData(ModelReplySize.Small, 200_000, 118_784, true)]
    [InlineData(ModelReplySize.Small, 200_000, 118_785, false)]
    [InlineData(ModelReplySize.Medium, 200_000, 147_456, true)]
    [InlineData(ModelReplySize.Medium, 200_000, 147_457, false)]
    [InlineData(ModelReplySize.ExtraLarge, 200_000, 200_000, true)]
    [InlineData(ModelReplySize.ExtraLarge, 200_000, 200_001, false)]
    [InlineData(ModelReplySize.Large, 100_000, 100_001, false)]
    public async Task ConversationInputCeilingFollowsTheReplySizeWithinTheModelsAdvertisedWindow(
        ModelReplySize size, int window, int counted, bool admitted)
    {
        var f = new ClaudeAccountBrokerTests.Fixture
        {
            ModelsJson = ClaudeAccountBrokerTests.Fixture.Page([ClaudeAccountBrokerTests.Fixture.Model(maxInputTokens: window)]),
        };
        await using var broker = f.Create();
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Windows, HostOperation.Request);
        await broker.SignInAsync(ClaudeAccountBrokerTests.Fixture.Credential, () => true, Token);
        var catalogue = await broker.ObserveAsync(Token);
        // The saved profile's identity keeps the 8,192-token context choice, so it still matches after the update.
        catalogue.Models[0].Context.Single().Id.Value.Should().Be("8192");
        var unchanged = new ClaudeAccountBrokerTests.Fixture();
        await using (var other = unchanged.Create())
        {
            await other.SignInAsync(ClaudeAccountBrokerTests.Fixture.Credential, () => true, Token);
            (await other.ObserveAsync(Token)).Revision.Should().Be(catalogue.Revision);
        }
        var profile = f.Profile(catalogue);
        var constraints = new ModelTurnConstraints(3, [SessionMetadataTool.Id], 1, 2, 32768,
            ModelReplySizes.OutputUtf8Bytes(size), 15000);
        var context = new HostedConversationHistoryContext(request, "Summarize this session", f.Time.GetUtcNow(),
            f.Time.GetUtcNow().AddMinutes(1), ModelToolMode.InteractiveConversation, constraints).Context;
        f.Respond = post => ClaudeAccountBrokerTests.Fixture.Json(
            post.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal)
                ? "{\"input_tokens\":" + counted.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}" : Answer);
        await using var runtime = new ClaudeMessagesRuntime(broker, f.Time, NullLogger<ClaudeMessagesRuntime>.Instance, f.CreateHttp);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, catalogue.Models[0].Selection);
        await using var transport = (await runtime.OpenToolTurnAsync(provenance, profile, context,
            (_, _) => ValueTask.FromResult(true), _ => ValueTask.FromResult(true), Token))!;

        var reply = await transport.CompleteAsync(ChatRequest(provenance, profile,
            ModelToolProtocol.ReadContext(context.Serialize(), provenance), [], 1), Token);

        reply.Outcome.Should().Be(admitted ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.DeniedEgress);
        f.Requests.Count(post => post.Method is "POST").Should().Be(admitted ? 2 : 1,
            "a request over the ceiling stops after counting and is never sent");
    }

    [Fact]
    public async Task OtherClaudeTurnsKeepTheProfilesInputCeiling()
    {
        var f = new ClaudeAccountBrokerTests.Fixture
        {
            ModelsJson = ClaudeAccountBrokerTests.Fixture.Page([ClaudeAccountBrokerTests.Fixture.Model(maxInputTokens: 200_000)]),
        };
        await using var broker = f.Create();
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Windows, HostOperation.Request);
        await broker.SignInAsync(ClaudeAccountBrokerTests.Fixture.Credential, () => true, Token);
        var catalogue = await broker.ObserveAsync(Token);
        var profile = f.Profile(catalogue);
        var context = new ModelContextEnvelope(request, "Use only the reviewed observation.", "Which version?", [],
            f.Time.GetUtcNow(), f.Time.GetUtcNow().AddMinutes(1), ModelToolMode.ReadOnly,
            ClaudeObservationTools.Constrain([ReadOnlyCapabilityCatalog.Version]));
        f.Respond = post => ClaudeAccountBrokerTests.Fixture.Json(
            post.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal) ? "{\"input_tokens\":8193}" : Answer);
        await using var runtime = new ClaudeMessagesRuntime(broker, f.Time, NullLogger<ClaudeMessagesRuntime>.Instance, f.CreateHttp);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, catalogue.Models[0].Selection);
        await using var transport = (await runtime.OpenToolTurnAsync(provenance, profile, context,
            (_, _) => ValueTask.FromResult(true), _ => ValueTask.FromResult(true), Token))!;

        var reply = await transport.CompleteAsync(ChatRequest(provenance, profile,
            ModelToolProtocol.ReadContext(context.Serialize(), provenance), [], 1), Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.DeniedEgress);
        f.Requests.Count(post => post.Method is "POST").Should().Be(1);
    }
}
