using AwesomeAssertions;
using Microsoft.Copilot.Rpc;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Windows.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class CopilotAccountBrokerTests
{
#if DEBUG
    [Fact]
    public void Catalogue_comparison_redacts_unrecognized_metadata_without_changing_eligibility()
    {
        var model = new Model
        {
            Id = "private-identifier", Name = "GPT-6.3 Astra\nprivate",
            Policy = new() { State = new ModelPolicyState("private-state") },
            Capabilities = new() { Limits = new() { MaxContextWindowTokens = 8192 } },
        };
        var fields = CopilotCatalogueModels.ComparisonFields(model);
        fields.Id.Should().BeNull();
        fields.Label.Should().BeNull();
        fields.Policy.Should().Be("Other");
        fields.Context.Should().Be(8192);
        CopilotCatalogueModels.IsEligible(model).Should().BeFalse();
        model.Policy.State = ModelPolicyState.Enabled;
        model.Name = "GPT-6.3 Astra";
        var known = CopilotCatalogueModels.ComparisonFields(model);
        known.Id.Should().BeNull();
        known.Label.Should().Be("GPT-6.3 Astra");
        known.Policy.Should().Be("Enabled");
        CopilotCatalogueModels.IsEligible(model).Should().BeTrue();
        model.Policy = new();
        CopilotCatalogueModels.ComparisonFields(model).Policy.Should().Be("Incomplete");
        CopilotCatalogueModels.IsEligible(model).Should().BeFalse();
        model.Policy = null;
        CopilotCatalogueModels.ComparisonFields(model).Policy.Should().Be("NotSupplied");
        CopilotCatalogueModels.IsEligible(model).Should().BeTrue();
    }
#endif

    internal static ModelBilling TieredBilling(long standard = 272_000, long longer = 1_000_000) => new()
    {
        Multiplier = 1,
        TokenPrices = new()
        {
            MaxPromptTokens = standard, InputPrice = 2.5, OutputPrice = 15,
            LongContext = new() { MaxPromptTokens = longer, InputPrice = 5, OutputPrice = 22.5 },
        },
    };

    [Fact]
    public async Task Tiered_models_publish_exact_context_options_and_an_account_for_each_with_a_display_only_cost_notice()
    {
        var f = new Fixture();
        f.Client.Models[0].Billing = TieredBilling();
        f.Client.Models[0].WarningText = new() { DataRetention = "Prompts may be retained." };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);

        var catalogue = await broker.ObserveAsync(Token);

        var entry = catalogue.Models.Should().ContainSingle().Which;
        entry.Context.Should().Equal(new ProviderProfileOption(new("default"), "272K", false, 272_000, ProviderDefault: true),
            new ProviderProfileOption(new("long_context"), "1M", false, 1_000_000));
        entry.Notice.Should().Be("Prompts may be retained. 1M context costs 2x the 272K input price and 1.5x its output price per token.");
        foreach (var context in new[] { "default", "long_context" })
        {
            (await broker.ResolveAsync(f.Profile(catalogue) with { Context = new(context) }, Token))!.Profile.Context.Value.Should().Be(context);
        }
        (await broker.ResolveAsync(f.Profile(catalogue) with { Context = new("extra_long_context") }, Token))
            .Should().BeNull("unadvertised tiers are never prepared");
    }

    [Theory]
    [InlineData(272_000, 1_000_000, "272K", "1M")]
    [InlineData(128_000, 1_500_000, "128K", "1.5M")]
    [InlineData(500, 999_600, "500 tokens", "1M")]
    [InlineData(272_000, 272_400, "272,000 tokens", "272,400 tokens")]
    public async Task Tier_labels_are_compact_and_never_collide(long standard, long longer, string standardLabel, string longerLabel)
    {
        var f = new Fixture();
        f.Client.Models[0].Billing = TieredBilling(standard, longer);
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);

        var entry = (await broker.ObserveAsync(Token)).Models.Single();

        entry.Context.Select(option => option.Label).Should().Equal(standardLabel, longerLabel);
        entry.Context.Select(option => option.InputTokenLimit).Should().Equal((int)standard, (int)longer);
    }

    [Theory]
    [InlineData(2.0, 4.0, 10.0, 20.0, "1M context costs 2x the 272K price per token.")]
    [InlineData(2.0, 4.0, null, null, "1M context costs 2x the 272K input price per token.")]
    [InlineData(0.0, 4.0, 10.0, 15.0, "1M context costs 1.5x the 272K output price per token.")]
    [InlineData(null, null, null, null, "1M context may cost more than 272K.")]
    [InlineData(1000.0, 1.0, 1.0, 1000.0, "1M context costs under 0.01x the 272K input price and 1000x its output price per token.")]
    public async Task Cost_notice_reports_only_the_published_long_context_ratios(
        double? input, double? longInput, double? output, double? longOutput, string expected)
    {
        var f = new Fixture();
        var billing = TieredBilling();
        (billing.TokenPrices!.InputPrice, billing.TokenPrices.LongContext!.InputPrice) = (input, longInput);
        (billing.TokenPrices.OutputPrice, billing.TokenPrices.LongContext.OutputPrice) = (output, longOutput);
        f.Client.Models[0].Billing = billing;
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);

        (await broker.ObserveAsync(Token)).Models.Single().Notice.Should().Be(expected);
    }

    [Theory]
    [InlineData("long-not-larger")]
    [InlineData("missing-default-budget")]
    [InlineData("missing-long-budget")]
    [InlineData("oversized-budget")]
    [InlineData("negative-price")]
    [InlineData("non-finite-price")]
    [InlineData("ratio-above-bound")]
    public async Task Malformed_tier_metadata_fails_closed_without_saving_or_publishing(string fault)
    {
        var f = new Fixture();
        var billing = TieredBilling();
        var prices = billing.TokenPrices!;
        switch (fault)
        {
            case "long-not-larger": prices.LongContext!.MaxPromptTokens = prices.MaxPromptTokens; break;
            case "missing-default-budget": prices.MaxPromptTokens = null; break;
            case "missing-long-budget": prices.LongContext!.MaxPromptTokens = null; break;
            case "oversized-budget": prices.LongContext!.MaxPromptTokens = (long)int.MaxValue + 1; break;
            case "negative-price": prices.LongContext!.OutputPrice = -1; break;
            case "non-finite-price": prices.InputPrice = double.PositiveInfinity; break;
            default: prices.LongContext!.InputPrice = prices.InputPrice * (ProviderProfileRules.MaximumCostMultiplier + 1); break;
        }
        f.Client.Models[0].Billing = billing;
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);

        await Assert.ThrowsAsync<InvalidDataException>(() => f.SignInAsync(broker));

        f.Saved.Should().BeNull();
        (await broker.ObserveAsync(Token)).Models.Should().BeEmpty();
    }

    [Theory]
    [InlineData("tier-removed", "long_context", false)]
    [InlineData("tier-removed", "default", true)]
    [InlineData("budget-changed", "long_context", true)]
    [InlineData("tiers-added", "default", true)]
    public async Task Tier_changes_after_save_make_the_saved_choice_unavailable_without_substitution(
        string change, string context, bool stillAdvertised)
    {
        var f = new Fixture();
        f.Client.Models[0].Billing = change is "tiers-added" ? null : TieredBilling();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var before = await broker.ObserveAsync(Token);
        var now = f.Time.GetUtcNow();
        var saved = ProviderProfileRules.Bind(f.Profile(before) with { Context = new(context) }, before, now)!;
        f.Client.Models[0].Billing = change switch
        {
            "tier-removed" => new() { Multiplier = 1 },
            "budget-changed" => TieredBilling(longer: 2_000_000),
            _ => TieredBilling(),
        };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);

        await broker.RefreshAsync(() => true, Token);

        var after = await broker.ObserveAsync(Token);
        after.Revision.Should().Be(before.Revision, "the snapshot revision keeps its model-ID-set formula");
        after.Models[0].Binding.Should().NotBe(before.Models[0].Binding);
        ProviderProfileRules.Resolve(saved, after, now).Should().BeNull();
        var repicked = ProviderProfileRules.Bind(saved with { ModelBinding = null, ChosenPresentation = null, CatalogueRevision = after.Revision },
            after, now);
        (repicked is not null).Should().Be(stillAdvertised, "only an option the current catalogue still advertises can be chosen again");
    }

    [Fact]
    public async Task Long_context_price_changes_are_a_non_blocking_notice_not_a_binding_change()
    {
        var f = new Fixture();
        f.Client.Models[0].Billing = TieredBilling();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var before = await broker.ObserveAsync(Token);
        var now = f.Time.GetUtcNow();
        var saved = ProviderProfileRules.Bind(f.Profile(before) with { Context = new("long_context") }, before, now)!;
        var changed = TieredBilling();
        changed.TokenPrices!.LongContext!.InputPrice = 7.5;
        f.Client.Models[0].Billing = changed;
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);

        await broker.RefreshAsync(() => true, Token);

        var after = await broker.ObserveAsync(Token);
        after.Models[0].Binding.Should().Be(before.Models[0].Binding);
        ProviderProfileRules.Resolve(saved, after, now).Should().NotBeNull();
        ProviderProfileRules.PresentationChanged(saved, after, now).Should().BeTrue();
    }
}
