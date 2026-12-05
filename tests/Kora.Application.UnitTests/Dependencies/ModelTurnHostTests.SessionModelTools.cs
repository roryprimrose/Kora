using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private static SessionProviderProfileConfigurationService SessionModels(Fixture f)
    {
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        return new(new SessionWorkspaceService(f, new HostTaskCoordinator(f), f, NullLogger<SessionWorkspaceService>.Instance), f,
            f.ProfilePreferences, f.ProfileCatalogue, f.Time, NullLogger<SessionProviderProfileConfigurationService>.Instance,
            f.ProfileConfiguration);
    }

    [Fact]
    public async Task RealLocalToolLoopReportsAndProposesOnlyForItsOwnChatWithoutWriting()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var sessions = SessionModels(f);
        var transport = new ToolTransport(
            """{"kind":"toolCalls","calls":[{"callId":"chat","capabilityId":"providers.session.get","input":{}}]}""",
            """{"kind":"toolCalls","calls":[{"callId":"suggest","capabilityId":"providers.session.propose","input":{"service":"Local"}}]}""",
            """{"kind":"answer","answer":"Say 'review model suggestion' to hear the suggested change, then confirm it."}""");
        await using var loop = CreateLoop(f, transport);
        var host = f.LoopHost(loop, providerSettings: true, sessionModels: sessions);
        var turn = (await host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(toolMode: ModelToolMode.ProviderSettings), Token)).Turn!;

        var result = await host.RunAsync(turn, Token);

        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        transport.Requests.Should().HaveCount(3);
        transport.Requests[0].Context.Tools.Select(tool => tool.Id).Should()
            .Contain([ProviderSettingsTools.SessionGet, ProviderSettingsTools.SessionPropose]);
        sessions.HasSuggestion(f.Session.SessionId).Should().BeTrue();
        sessions.HasSuggestion(new HostId<SessionIdentity>(Guid.NewGuid())).Should().BeFalse();
        f.ProfilePreferences.Writes.Should().Be(0);
        sessions.DiscardSuggestion(f.Session.SessionId);
        sessions.HasSuggestion(f.Session.SessionId).Should().BeFalse();
    }

    [Fact]
    public async Task FailedContinuationWithdrawsItsOwnChatSuggestion()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var sessions = SessionModels(f);
        var transport = new ToolTransport(
            """{"kind":"toolCalls","calls":[{"callId":"suggest","capabilityId":"providers.session.propose","input":{"reset":true}}]}""",
            """{"kind":"forged-approval","approved":true}""");
        await using var loop = CreateLoop(f, transport);
        var host = f.LoopHost(loop, providerSettings: true, sessionModels: sessions);
        var turn = (await host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(toolMode: ModelToolMode.ProviderSettings), Token)).Turn!;

        var result = await host.RunAsync(turn, Token);

        result.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        sessions.HasSuggestion(f.Session.SessionId).Should().BeFalse();
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("confirm", ModelToolMode.ProviderSettings)]
    [InlineData("ordinary", ModelToolMode.InteractiveConversation)]
    [InlineData("read-only", ModelToolMode.ReadOnly)]
    [InlineData("owner", ModelToolMode.ProviderSettings)]
    public async Task TheModelCannotConfirmOrReachSessionToolsOutsideTheExplicitLocalMode(string attempt, ModelToolMode mode)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var sessions = SessionModels(f);
        var call = attempt is "confirm"
            ? """{"kind":"toolCalls","calls":[{"callId":"confirm","capabilityId":"providers.session.confirm","input":{}}]}"""
            : """{"kind":"toolCalls","calls":[{"callId":"suggest","capabilityId":"providers.session.propose","input":{"service":"Local"}}]}""";
        var transport = new ToolTransport(call, FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = f.LoopHost(loop, providerSettings: true, sessionModels: attempt is "owner" ? null : sessions);
        var turn = (await host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(toolMode: mode), Token)).Turn!;

        var result = await host.RunAsync(turn, Token);

        result.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        result.Response.Should().BeNull();
        transport.Requests.Should().ContainSingle();
        sessions.HasSuggestion(f.Session.SessionId).Should().BeFalse();
        f.ProfilePreferences.Writes.Should().Be(0);
    }
}
