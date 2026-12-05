using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Kora.Tools.Providers;

namespace Kora.Tools.UnitTests.Providers;

public sealed class ProviderSessionActionTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly ProviderProfileTuple Claude =
        new(ProviderService.Claude, new("account"), new(2), new("sonnet"), new("high"), new("window"));

    private static ProviderCatalogueObservation Observe() => new(LocalProviderInstallation.Installed,
        Enum.GetValues<ProviderService>().Where(service => service != ProviderService.Unset).Select(service =>
            new ProviderCapabilityCatalogue(service, service == ProviderService.Claude ? ProviderCatalogueStatus.Current : ProviderCatalogueStatus.Unavailable,
                service == ProviderService.Claude ? Claude.Account : null, Claude.CatalogueRevision, Now.AddMinutes(-1), Now.AddMinutes(10),
                service == ProviderService.Claude
                    ? [new ProviderCatalogueModel(Claude.Model, "Sonnet 5.5", new(ModelProviderIdentity.Claude, new(Guid.NewGuid()), Claude.CatalogueRevision),
                        [new(new("low"), "Low", false), new(Claude.Reasoning, "High", false)], [new(Claude.Context, "200K", false, 200_000)],
                        ProviderModelBinding.Compute(ProviderService.Claude, Claude.Account, Claude.Model, [], [], []))]
                    : [])).ToArray());

    [Fact]
    public void ObservationReportsSavedEffectiveAppAndLabelsForTheChatOnly()
    {
        var app = new ProviderProfilePreferences(ProviderService.Claude, [Claude]);
        var result = new ProviderSessionGet().Execute(SessionProviderOverrides.Inherit, app, Observe(),
            ProviderSelectionAvailability.Available, Claude);

        result.Should().Be(new SessionModelObservation(SessionProviderOverrides.Inherit, ProviderService.Claude, Claude,
            new("Sonnet 5.5", "High", "200K"), Claude, ProviderSelectionAvailability.Available));
        var unset = new ProviderSessionGet().Execute(SessionProviderOverrides.Inherit, new(ProviderService.Unset, []), Observe(),
            ProviderSelectionAvailability.ServiceUnset, null);
        (unset.EffectiveService, unset.AppTuple, unset.Labels).Should().Be((ProviderService.Unset, (ProviderProfileTuple?)null, (SessionModelLabels?)null));
        FluentActions.Invoking(() => new ProviderSessionGet().Execute(SessionProviderOverrides.Inherit, app, Observe(),
            ProviderSelectionAvailability.SignInRequired, Claude)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ProposalReproducesThePlanOrRefusesAStaleBinding()
    {
        var app = new ProviderProfilePreferences(ProviderService.Claude, []);
        var bound = ProviderProfileRules.Bind(Claude, Observe().For(ProviderService.Claude), Now)!;
        var planned = new SessionProviderOverrides(ProviderService.Claude, Claude.Model, Claude.Reasoning, Claude.Context, bound);
        var input = new SessionModelProposalInput(ProviderService.Claude, Claude.Model, null, null, Claude.Account, Claude.CatalogueRevision);
        var id = Guid.NewGuid();

        var proposal = new ProviderSessionPropose().Execute(input, planned, app, Observe(), Now, id, Now.AddMinutes(5));

        proposal.Should().Be(new SessionModelProposal(id, planned, bound, new("Sonnet 5.5", "High", "200K"),
            ProviderSelectionAvailability.Available, Now.AddMinutes(5)));
        var reset = new ProviderSessionPropose().Execute(new(null), SessionProviderOverrides.Inherit, app, Observe(), Now, id, Now);
        (reset.Effective, reset.Availability).Should().Be(((ProviderProfileTuple?)null, ProviderSelectionAvailability.NoSavedChoice));
        // A revision other than the observed catalogue's is stale even though the model binding is unchanged.
        FluentActions.Invoking(() => new ProviderSessionPropose().Execute(input with { Binding = new(1) }, planned, app, Observe(), Now, id, Now))
            .Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => new ProviderSessionPropose().Execute(input with { Binding = null }, planned, app, Observe(), Now, id, Now))
            .Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => new ProviderSessionPropose().Execute(input with { Account = new("other") }, planned, app, Observe(), Now, id, Now))
            .Should().Throw<InvalidOperationException>();
    }
}
