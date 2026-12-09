using AwesomeAssertions;
using Kora.Application.Catalogues;
using Kora.Application.Dependencies;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData("current")]
    [InlineData("held")]
    [InlineData("inactive")]
    [InlineData("foreign-session")]
    [InlineData("generation")]
    [InlineData("session-revision")]
    [InlineData("app-revision")]
    [InlineData("changed-inherited-model")]
    [InlineData("catalogue")]
    [InlineData("no-profile")]
    public async Task NaturalLanguageProductionLocalUsesCurrentSessionProfileAndRevalidatesBeforeConfirmation(string change)
    {
        using var f = new Fixture(RequestOrigin.ActivatedVoice);
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate,
            new("{\"match\":\"clear\",\"action\":\"presentation.find\",\"alias\":\"find next match\",\"confidence\":1}", null));
        var host = change is "no-profile" ? f.PolicyHost : f.ConfiguredProfiles();
        using var root = f.Root();
        var mapper = new NaturalLanguageActionMapper(f, new(f), f, f, f.Time, host, host, f, f.ProfileConfiguration);
        var result = await mapper.MapAsync("original private utterance", new(new(f.Session, null), () => true), () => true, Token);
        result.Kind.Should().Be(NaturalLanguageActionMapper.Outcome.Clear);
        f.Adapter.Calls.Should().Be(1);
        f.Adapter.Wire.Should().NotBeNull();
        var envelope = ModelToolProtocol.ReadContext(f.Adapter.Wire!, f.Adapter.Provenance!);
        envelope.ToolMode.Should().Be(ModelToolMode.None);
        envelope.UserRequest.Should().Be("original private utterance");
        f.Adapter.Provenance!.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        host.IsQuiescent.Should().BeTrue();
        if (change is "held") { f.SessionProfileHeld = true; }
        if (change is "inactive") { f.Session = f.Session with { IsActive = false }; }
        if (change is "foreign-session") { f.ProfileRead = () => new(new(new(Guid.NewGuid()), new(1), true), 0, SessionProviderOverrides.Inherit, false); }
        if (change is "generation") { f.Session = f.Session with { Generation = new(2) }; }
        if (change is "session-revision") { f.SessionProfileRevision++; }
        if (change is "app-revision") { f.ProfileConfiguration.HoldUnavailable(); }
        if (change is "changed-inherited-model") { f.ProfilePreferences.Value = new(ProviderService.Unset, []); }
        if (change is "catalogue") { f.ProfileCatalogue.Status = ProviderCatalogueStatus.Unavailable; }
        (await result.ModelCurrent(() => true, Token)).Should().Be(change is "current");
        f.Audits.Where(item => string.Equals(item.ActionId, "voice.interpretation", StringComparison.Ordinal))
            .Should().OnlyContain(item => item.Initiator == Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NaturalLanguageProductionHostedKeepsExistingTransmissionAdmissionAndToolsOff(bool copilot)
    {
        using var f = new Fixture(RequestOrigin.ActivatedVoice);
        var claude = new ClaudeRuntime();
        var github = new HostedRuntime
        {
            Reply = new(ModelTurnOutcome.Succeeded, "{\"match\":\"none\",\"action\":null,\"alias\":null,\"confidence\":1}"),
        };
        var host = copilot ? f.CopilotProfiles(github, new(f, f.Time)) : f.ClaudeProfiles(claude, new(f, f.Time));
        using var root = f.Root();
        var mapper = new NaturalLanguageActionMapper(f, new(f), f, f, f.Time, host, host, f, f.ProfileConfiguration);
        var result = await mapper.MapAsync("private hosted utterance", new(new(f.Session, null), () => true), () => true, Token);
        result.Kind.Should().Be(copilot ? NaturalLanguageActionMapper.Outcome.None : NaturalLanguageActionMapper.Outcome.Ambiguous);
        f.Adapter.Calls.Should().Be(0, "there is no local or substitute-provider fallback");
        if (copilot)
        {
            github.ToolMode.Should().Be(ModelToolMode.None);
            github.Sends.Should().ContainSingle().Which.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        }
        else
        {
            claude.Context!.ToolMode.Should().Be(ModelToolMode.None);
            claude.Context.UserRequest.Should().Be("private hosted utterance");
            claude.Sends.Should().ContainSingle().Which.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        }
        (await result.ModelCurrent(() => true, Token)).Should().BeTrue();
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NaturalLanguageProductionUnavailableDoesNotChooseAnotherProvider(bool localFirst)
    {
        using var f = new Fixture(RequestOrigin.ActivatedVoice);
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        f.ProviderPreferences.Mode = localFirst ? ModelProviderMode.LocalFirst : ModelProviderMode.LocalOnly;
        var host = f.ConfiguredProfiles(production: true);
        using var root = f.Root();
        var mapper = new NaturalLanguageActionMapper(f, new(f), f, f, f.Time, host, host, f, f.ProfileConfiguration);
        var result = await mapper.MapAsync("private", new(new(f.Session, null), () => true), () => true, Token);
        result.Kind.Should().Be(NaturalLanguageActionMapper.Outcome.Unavailable);
        (await result.ModelCurrent(() => true, Token)).Should().BeFalse();
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task NaturalLanguageProductionSourceIsCurrentAfterRouteResolution()
    {
        using var f = new Fixture(RequestOrigin.ActivatedVoice);
        f.ProviderPreferences.Mode = ModelProviderMode.HostedPreferred;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var host = f.ConfiguredProfiles();
        using var root = f.Root();
        var current = true;
        f.AfterProfileRead = () => current = false;
        await Assert.ThrowsAsync<OperationCanceledException>(() => NaturalLanguageActionMapper.RunCurrentAsync(
            host, host, f, f.ProfileConfiguration, f.Context(toolMode: ModelToolMode.None), () => current, Token));
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task NaturalLanguageProductionAwaitsPhysicalJoinEvenWhenExecutionThrows()
    {
        using var f = new Fixture(RequestOrigin.ActivatedVoice);
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var host = f.ConfiguredProfiles();
        using var root = f.Root();
        var execution = new InterpretationFailedExecution();
        await Assert.ThrowsAsync<IOException>(() => NaturalLanguageActionMapper.RunCurrentAsync(host, execution,
            f, f.ProfileConfiguration, f.Context(toolMode: ModelToolMode.None), () => true, Token));
        execution.Joined.Should().BeTrue();
        execution.JoinToken.CanBeCanceled.Should().BeFalse();
    }

    private sealed class InterpretationFailedExecution : IModelTurnExecution
    {
        internal bool Joined { get; private set; }
        internal CancellationToken JoinToken { get; private set; }
        public Task<ModelTurnResult> RunAsync(ModelTurn turn, Func<bool> admitted, CancellationToken token,
            Func<CancellationToken, Task>? validateSource = null) => throw new IOException("Synthetic execution failure");
        public Task WaitForQuiescenceAsync(CancellationToken token)
        {
            Joined = true;
            JoinToken = token;
            return Task.CompletedTask;
        }
    }
}
