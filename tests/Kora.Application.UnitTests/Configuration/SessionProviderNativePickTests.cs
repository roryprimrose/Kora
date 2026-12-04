using AwesomeAssertions;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed class SessionProviderNativePickTests
{
    [Fact]
    public async Task ServicePickInheritsThatServicesDefaultsAndAppliesThroughTheAuditedWriter()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect();

        var plan = f.Service.PlanNativePick(draft, new(ProviderService.Local));
        var saved = await f.Service.ApplyNativeAsync(draft, plan.Desired!, () => f.Eligible, f.Token);

        plan.Availability.Should().Be(ProviderSelectionAvailability.Available);
        saved.Revision.Should().Be(1);
        f.Snapshot.Desired.Service.Should().Be(ProviderService.Local);
        f.Snapshot.Desired.Binding.Should().BeNull();
        f.Store.Tasks.Should().OnlyContain(task => task.Request.Origin == RequestOrigin.LocalUi);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ServicePickWithoutAResolvableDefaultIsRefusedWithItsReason()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect();

        var plan = f.Service.PlanNativePick(draft, new(ProviderService.Claude));

        plan.Should().Be(new Kora.Application.Configuration.SessionModelPickPlan(null, ProviderSelectionAvailability.NoSavedChoice));
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData("compatible-model", "managed-effort", "managed-window")]
    [InlineData("incompatible-model", "other-effort", "other-window")]
    public async Task ModelPickKeepsExactSameServiceOptionsOrTheOnlyAdvertisedOption(string model, string reasoning, string context)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        var draft = await f.Inspect();

        var plan = f.Service.PlanNativePick(draft, new(ProviderService.Local, new(model)));
        await f.Service.ApplyNativeAsync(draft, plan.Desired!, () => f.Eligible, f.Token);

        f.Snapshot.Desired.Model.Should().Be(new ProviderChoiceId(model));
        f.Snapshot.Desired.Reasoning.Should().Be(new ProviderChoiceId(reasoning));
        f.Snapshot.Desired.Context.Should().Be(new ProviderChoiceId(context));
        f.Snapshot.Desired.Binding!.Account.Should().Be(new ProviderAccountId("account"));
    }

    [Fact]
    public async Task AModelWithSeveralOptionsAndNothingToKeepNeedsExplicitChoicesNeverTheFirstOne()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        var draft = await f.Inspect();

        var needsDetail = f.Service.PlanNativePick(draft, new(ProviderService.Claude, new("compatible-model")));
        var explicitChoice = f.Service.PlanNativePick(draft,
            new(ProviderService.Claude, new("compatible-model"), new("exact-effort"), new("exact-window")));

        needsDetail.Desired.Should().BeNull();
        needsDetail.Detail!.Id.Should().Be(new ProviderChoiceId("compatible-model"));
        explicitChoice.Desired!.Service.Should().Be(ProviderService.Claude);
        explicitChoice.Desired.Reasoning.Should().Be(new ProviderChoiceId("exact-effort"));
        explicitChoice.Desired.Context.Should().Be(new ProviderChoiceId("exact-window"));
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData("missing-model", null, null, ProviderSelectionAvailability.ModelNotOffered)]
    [InlineData("compatible-model", "removed-effort", "exact-window", ProviderSelectionAvailability.OptionNotOffered)]
    [InlineData("compatible-model", "exact-effort", "removed-window", ProviderSelectionAvailability.OptionNotOffered)]
    public async Task UnadvertisedModelsAndOptionsAreRefusedWithoutSubstitution(string model, string? reasoning, string? context,
        ProviderSelectionAvailability expected)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        var draft = await f.Inspect();

        var plan = f.Service.PlanNativePick(draft, new(ProviderService.Local, new(model),
            reasoning is null ? null : new(reasoning), context is null ? null : new(context)));

        plan.Should().Be(new Kora.Application.Configuration.SessionModelPickPlan(null, expected));
    }

    [Fact]
    public async Task ModelsOfAnUnlistableServiceAreRefusedAndChatsWithoutAnEffectiveChoiceKeepNothing()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture();
        var unlistable = await f.Inspect();
        f.Service.PlanNativePick(unlistable, new(ProviderService.Local, new("exact-model")))
            .Should().Be(new Kora.Application.Configuration.SessionModelPickPlan(null, ProviderSelectionAvailability.ServiceUnavailable));
        f.Service.Discard(unlistable);

        f.Profiles.Catalogue.Status = ProviderCatalogueStatus.Current;
        var noEffective = await f.Inspect();
        f.Service.PlanNativePick(noEffective, new(ProviderService.Local, new("exact-model"))).Desired!.Reasoning
            .Should().Be(new ProviderChoiceId("managed-effort"));
    }

    [Fact]
    public async Task OnlyNativeDraftsApplyDirectly()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect(RequestOrigin.ActivatedVoice);
        var plan = f.Service.PlanNativePick(draft, new(ProviderService.Local));

        await f.Service.Invoking(service => service.ApplyNativeAsync(draft, plan.Desired!, () => f.Eligible, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Snapshot.Revision.Should().Be(0);
    }
}
