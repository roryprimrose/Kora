using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Windows.Dependencies;
using Microsoft.Copilot;
using Microsoft.Copilot.Rpc;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class CopilotSdkTurnRuntimeTests
{
    private static Fixture TierFixture(string context)
    {
        var fixture = new Fixture(profile: new(ProviderService.Copilot, new("selected-account"), new(7),
            new("model-1"), new("default"), new(context)));
        var model = fixture.Client.Models[0];
        model.Billing = CopilotAccountBrokerTests.TieredBilling(standard: 6_000, longer: 1_000_000);
        model.Capabilities!.Limits!.MaxOutputTokens = 2_000;
        return fixture;
    }

    [Theory]
    [InlineData("default", 8_192L)]
    [InlineData("long_context", 1_002_000L)]
    public async Task An_advertised_tier_is_requested_exactly_and_confirmed_before_anything_is_sent(string context, long capacity)
    {
        var fixture = TierFixture(context);
        fixture.Client.TokenUsage = new(900, 5, 900);
        using var root = fixture.Root();

        var reply = await fixture.Run(Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        fixture.Client.Configuration!.Inference!.ContextTier.Should().Be(new ContextTier(context));
        fixture.Client.CurrentModelReads.Should().Be(1);
        reply.TokenUsage.Should().Be(new ModelTokenUsage(900, 5, 900, capacity), "the selected tier's window, not the default one");
        fixture.Network.Sends.Should().Be(1);
    }

    [Fact]
    public async Task Models_without_tiers_keep_the_provider_managed_default_and_request_no_tier()
    {
        var fixture = new Fixture();
        using var root = fixture.Root();

        (await fixture.Run(Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);

        fixture.Client.Configuration!.Inference!.ContextTier.Should().BeNull();
        fixture.Client.CurrentModelReads.Should().Be(0);
    }

    [Theory]
    [InlineData("long_context", "untiered")]
    [InlineData("long_context", "tier-removed")]
    [InlineData("extra_long_context", "tiered")]
    [InlineData("long_context", "malformed-tier")]
    public async Task An_unadvertised_tier_never_creates_a_session_or_falls_back(string context, string catalogue)
    {
        var fixture = TierFixture(context);
        var model = fixture.Client.Models[0];
        if (catalogue is "untiered") { model.Billing = null; }
        if (catalogue is "tier-removed") { model.Billing!.TokenPrices!.LongContext = null; }
        if (catalogue is "malformed-tier") { model.Billing!.TokenPrices!.LongContext!.MaxPromptTokens = 1; }
        using var root = fixture.Root();

        (await fixture.Run(Token)).Outcome.Should().Be(ModelTurnOutcome.Unavailable);

        fixture.Client.Configuration.Should().BeNull();
        fixture.Client.Prompt.Should().BeNull();
        fixture.Network.Sends.Should().Be(0);
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("long_context", "model-1", null)]
    [InlineData("long_context", "model-1", "default")]
    [InlineData("long_context", "other-model", "long_context")]
    [InlineData("default", "model-1", "long_context")]
    [InlineData("default", null, "default")]
    public async Task A_runtime_that_does_not_report_the_requested_tier_is_unavailable_before_sending(
        string context, string? reportedModel, string? reportedTier)
    {
        var fixture = TierFixture(context);
        fixture.Client.CurrentModel = _ => new(reportedModel, reportedTier);
        using var root = fixture.Root();

        (await fixture.Run(Token)).Outcome.Should().Be(ModelTurnOutcome.Unavailable);

        fixture.Client.Prompt.Should().BeNull();
        fixture.Network.Sends.Should().Be(0);
        fixture.Client.Stops.Should().Be(1);
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task The_default_tier_admits_a_runtime_reporting_no_active_tier_as_the_same_standard_window()
    {
        var fixture = TierFixture("default");
        fixture.Client.CurrentModel = configuration => new(configuration.Model, null);
        using var root = fixture.Root();

        (await fixture.Run(Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Tool_turns_open_only_after_the_runtime_confirms_the_requested_tier(bool honoured)
    {
        var fixture = TierFixture("long_context");
        if (!honoured) { fixture.Client.CurrentModel = configuration => new(configuration.Model, "default"); }
        using var root = fixture.Root();

        await using var transport = await new ToolScenario(fixture, 1, "json").Open();

        (transport is not null).Should().Be(honoured);
        fixture.Client.Configuration!.Inference!.ContextTier.Should().Be(ContextTier.LongContext);
        fixture.Client.CurrentModelReads.Should().Be(1);
        fixture.Network.Sends.Should().Be(0);
    }
}
