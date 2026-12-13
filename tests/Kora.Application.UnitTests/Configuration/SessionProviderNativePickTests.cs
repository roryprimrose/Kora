using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed class SessionProviderNativePickTests
{
    [Fact]
    public async Task MalformedUnissuedPolicyCannotBeTreatedAsAnInitialModelSelection()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var original = await f.Inspect();
        var malformed = new SessionProviderDraft(original.Saved with { Desired = null! },
            original.App, original.Observation, null, RequestOrigin.LocalUi, static () => true,
            original.AppRevision, ProviderSelectionAvailability.NoSavedChoice, original.ObservedAt);
        f.Service.PlanInitialPick(malformed, new(true, true)).Should().BeNull();
        f.Store.Tasks.Should().BeEmpty();
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HostedProcessingCannotUseAForeignDraftOrADraftWithoutIndependentReviewPermission(bool foreign)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = ModelProviderMode.LocalOnly;
        var original = await f.Inspect();
        var desired = f.Service.PlanManualPick(original, new(ProviderService.Copilot, new("exact-model"))).Desired!;
        await using var noModes = new SessionProviderProfileConfigurationTests.Fixture(modes: false);
        if (foreign)
        {
            noModes.Service.Invoking(owner => owner.ReviewPick(original, desired)).Should().Throw<InvalidOperationException>();
            noModes.Store.Tasks.Should().BeEmpty();
        }
        else
        {
            f.Modes.AllowHostedProcessingReview = false;
            var restricted = await f.Inspect();
            f.Service.Invoking(owner => owner.ReviewPick(restricted, desired)).Should().Throw<InvalidOperationException>();
        }
        f.Store.Tasks.Should().BeEmpty();
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InitialChoiceDoesNotReplaceABrokenSavedChoiceOrRacePastCatalogueExpiry(bool expire)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;
        var saved = f.Profiles.Preferences.Value!.For(ProviderService.Local)!;
        f.Profiles.Preferences.Value = new(ProviderService.Unset, expire ? [] : [saved with { Account = new("older-account") }]);
        var draft = await f.Inspect();
        if (expire) { f.Profiles.Time.AfterRead = () => f.Profiles.Time.Now = f.Profiles.Catalogue.Expiry; }
        f.Service.PlanInitialPick(draft, new(true, true)).Should().BeNull();
        f.Snapshot.Revision.Should().Be(0);
        f.Store.Tasks.Should().BeEmpty();
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(ModelProviderMode.LocalOnly)]
    [InlineData(ModelProviderMode.LocalFirst)]
    public async Task ManualOnlinePickRequiresAReferenceOwnedReviewThenCommitsBothChoices(ModelProviderMode mode)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = mode;
        var draft = await f.Inspect();
        var plan = f.Service.PlanManualPick(draft, new(ProviderService.Copilot, new("exact-model")));
        var proposal = f.Service.ReviewPick(draft, plan.Desired!);

        proposal.AuthorizesHostedProcessing.Should().BeTrue();
        f.Snapshot.Revision.Should().Be(0);
        await f.Service.Confirm(proposal, RequestOrigin.LocalUi, () => f.Eligible, f.Token);

        f.Snapshot.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.AllowEligibleHistory);
        f.Snapshot.Desired.Service.Should().Be(ProviderService.Copilot);
        f.Snapshot.Revision.Should().Be(1);
        (await f.Inspect()).OnDeviceOnly.Should().BeFalse();
        f.Profiles.Preferences.Writes.Should().Be(0);
        await f.Service.Invoking(owner => owner.Confirm(proposal, RequestOrigin.LocalUi, () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("privacy")]
    [InlineData("account")]
    [InlineData("model")]
    [InlineData("expiry")]
    [InlineData("mode")]
    public async Task RetiredOrChangedProcessingReviewCannotWrite(string change)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = ModelProviderMode.LocalOnly;
        var draft = await f.Inspect();
        var desired = f.Service.PlanManualPick(draft, new(ProviderService.Copilot, new("exact-model"))).Desired!;
        var proposal = f.Service.ReviewPick(draft, desired);
        switch (change)
        {
            case "cancel": f.Service.Retire(proposal); break;
            case "privacy": f.Eligible = false; break;
            case "account": f.Profiles.Catalogue.Account = "other"; break;
            case "model": f.Profiles.Catalogue.BindingVariant = "changed"; break;
            case "expiry": f.Profiles.Time.Now = f.Profiles.Time.Now.AddHours(1); break;
            case "mode": f.Modes.Mode = ModelProviderMode.Unknown; break;
        }

        await f.Service.Invoking(owner => owner.Confirm(proposal, RequestOrigin.LocalUi, () => f.Eligible, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Snapshot.Revision.Should().Be(0);
        f.Snapshot.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.ExistingSessionMode);
    }

    [Fact]
    public async Task LocalResetAndSparseCopyPreserveOnlyTheDestinationsProcessingDecision()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.SourceSnapshot = f.SourceSnapshot with { HostedProcessing = SessionHostedProcessingAuthorization.AllowEligibleHistory };
        await f.Service.Confirm(await f.Copy(), RequestOrigin.LocalUi, () => f.Eligible, f.Token);
        f.Snapshot.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.ExistingSessionMode);
        f.Snapshot = f.Snapshot with { HostedProcessing = SessionHostedProcessingAuthorization.AllowEligibleHistory };
        var draft = await f.Inspect();
        await f.Service.ApplyNativeAsync(draft, f.Service.PlanManualPick(draft, new(ProviderService.Local)).Desired!, () => true, f.Token);
        var reset = await f.Inspect();
        await f.Service.Confirm(f.Service.Reset(reset), RequestOrigin.LocalUi, () => true, f.Token);
        f.Snapshot.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.AllowEligibleHistory);
    }

    [Fact]
    public async Task MissingInitialModelIsChosenThroughTheSessionWriterWithoutChangingAppDefaults()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Preferences.Value = new(ProviderService.Local, []);
        f.Profiles.Catalogue.FieldCatalogue = true;
        var draft = await f.Inspect();

        var desired = f.Service.PlanInitialPick(draft, new(true, false));
        await f.Service.ApplyNativeAsync(draft, desired!, () => f.Eligible, f.Token);

        f.Snapshot.Desired.Model.Should().Be(new ProviderChoiceId("compatible-model"));
        f.Snapshot.Desired.Reasoning.Should().Be(new ProviderChoiceId("exact-effort"));
        f.Snapshot.Desired.Context.Should().Be(new ProviderChoiceId("exact-window"));
        f.Snapshot.Revision.Should().Be(1);
        f.Profiles.Preferences.Writes.Should().Be(0);
        f.Service.PlanInitialPick(await f.Inspect(), new(true, false)).Should().BeNull();
    }

    [Theory]
    [InlineData(ModelProviderMode.LocalOnly, ProviderService.Local)]
    [InlineData(ModelProviderMode.HostedPreferred, ProviderService.Claude)]
    public async Task InitialChoicePrefersAnAllowedSavedDefaultBeforeAnUnchosenModel(
        ModelProviderMode mode, ProviderService expected)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var saved = f.Profiles.Preferences.Value!.For(ProviderService.Local)! with { Service = ProviderService.Claude };
        f.Profiles.Preferences.Value = new(ProviderService.Unset, [saved]);
        f.Modes.Mode = mode;

        var desired = f.Service.PlanInitialPick(await f.Inspect(), new(true, true));

        desired!.Service.Should().Be(expected);
        f.Snapshot.Revision.Should().Be(0);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("explicit")]
    [InlineData("binding")]
    [InlineData("held")]
    [InlineData("saved")]
    [InlineData("unavailable")]
    [InlineData("disabled")]
    [InlineData("on-device-only")]
    public async Task InitialChoiceDoesNotReplaceExistingPolicyOrSelectAnIneligibleModel(string state)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var bound = f.Profiles.Preferences.Value!.For(ProviderService.Local)!;
        if (state is not "saved") { f.Profiles.Preferences.Value = new(ProviderService.Unset, []); }
        if (state is "explicit") { f.Snapshot = f.Snapshot with { Desired = new(ProviderService.Local) }; }
        if (state is "binding") { f.Snapshot = f.Snapshot with { Desired = new(model: bound.Model, binding: bound) }; }
        if (state is "held") { f.Snapshot = f.Snapshot with { Held = true }; }
        if (state is "unavailable") { f.Profiles.Catalogue.Status = ProviderCatalogueStatus.Unavailable; }
        if (state is "on-device-only") { f.Modes.Mode = ModelProviderMode.LocalOnly; }
        var execution = new Kora.Core.Configuration.ModelExecutionSettings(
            state is not ("disabled" or "on-device-only"), state is not "disabled");

        f.Service.PlanInitialPick(await f.Inspect(), execution).Should().BeNull();
        f.Snapshot.Revision.Should().Be(0);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ServicePickInheritsThatServicesDefaultsAndAppliesThroughTheAuditedWriter()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect();

        var plan = f.Service.PlanPick(draft, new(ProviderService.Local));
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

        var plan = f.Service.PlanPick(draft, new(ProviderService.Claude));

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

        var plan = f.Service.PlanPick(draft, new(ProviderService.Local, new(model)));
        await f.Service.ApplyNativeAsync(draft, plan.Desired!, () => f.Eligible, f.Token);

        f.Snapshot.Desired.Model.Should().Be(new ProviderChoiceId(model));
        f.Snapshot.Desired.Reasoning.Should().Be(new ProviderChoiceId(reasoning));
        f.Snapshot.Desired.Context.Should().Be(new ProviderChoiceId(context));
        f.Snapshot.Desired.Binding!.Account.Should().Be(new ProviderAccountId("account"));
    }

    [Fact]
    public async Task AModelPickFillsInTheServiceDefaultAndKeepsTheChatsStillOfferedOption()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.Models = selection =>
        [
            new(new("exact-model"), "Current model", selection,
                [new(new("managed-effort"), "Provider default (Medium)", false, ProviderDefault: true), new(new("high"), "High", false)],
                [new(new("managed-window"), "272K", false, 272_000, ProviderDefault: true), new(new("long"), "1M", false, 1_000_000)],
                Kora.Testing.TestModelBindings.For("exact-model")),
            new(new("other-model"), "Other model", selection with { Model = new(Guid.Parse("44444444-4444-4444-4444-444444444444")) },
                [new(new("default"), "Provider default (High)", false, ProviderDefault: true), new(new("managed-effort"), "Medium", false)],
                [new(new("default"), "200K", false, 200_000, ProviderDefault: true), new(new("long"), "1M", false, 1_000_000)],
                Kora.Testing.TestModelBindings.For("other-model")),
        ];
        var draft = await f.Inspect();

        var plan = f.Service.PlanPick(draft, new(ProviderService.Local, new("other-model")));
        await f.Service.ApplyNativeAsync(draft, plan.Desired!, () => f.Eligible, f.Token);

        f.Snapshot.Desired.Model.Should().Be(new ProviderChoiceId("other-model"));
        f.Snapshot.Desired.Reasoning.Should().Be(new ProviderChoiceId("managed-effort"), "the chat's option is kept while still offered");
        f.Snapshot.Desired.Context.Should().Be(new ProviderChoiceId("default"), "an unoffered option takes the service's default");
    }

    [Fact]
    public async Task AModelWithSeveralOptionsAndNothingToKeepNeedsExplicitChoicesNeverTheFirstOne()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        var draft = await f.Inspect();

        var needsDetail = f.Service.PlanPick(draft, new(ProviderService.Claude, new("compatible-model")));
        var explicitChoice = f.Service.PlanPick(draft,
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

        var plan = f.Service.PlanPick(draft, new(ProviderService.Local, new(model),
            reasoning is null ? null : new(reasoning), context is null ? null : new(context)));

        plan.Should().Be(new Kora.Application.Configuration.SessionModelPickPlan(null, expected));
    }

    [Fact]
    public async Task ModelsOfAnUnlistableServiceAreRefusedAndChatsWithoutAnEffectiveChoiceKeepNothing()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture();
        var unlistable = await f.Inspect();
        f.Service.PlanPick(unlistable, new(ProviderService.Local, new("exact-model")))
            .Should().Be(new Kora.Application.Configuration.SessionModelPickPlan(null, ProviderSelectionAvailability.ServiceUnavailable));
        f.Service.Discard(unlistable);

        f.Profiles.Catalogue.Status = ProviderCatalogueStatus.Current;
        var noEffective = await f.Inspect();
        f.Service.PlanPick(noEffective, new(ProviderService.Local, new("exact-model"))).Desired!.Reasoning
            .Should().Be(new ProviderChoiceId("managed-effort"));
    }

    [Fact]
    public async Task OnlyNativeDraftsApplyDirectly()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect(RequestOrigin.ActivatedVoice);
        var plan = f.Service.PlanPick(draft, new(ProviderService.Local));

        await f.Service.Invoking(service => service.ApplyNativeAsync(draft, plan.Desired!, () => f.Eligible, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData(ModelProviderMode.LocalOnly, true)]
    [InlineData(ModelProviderMode.Unknown, true)]
    [InlineData(ModelProviderMode.LocalFirst, false)]
    [InlineData(ModelProviderMode.HostedPreferred, false)]
    public async Task OnlyLocalOnlyOrUnconfirmedModesRestrictAChatToOnDeviceModels(ModelProviderMode mode, bool restricted)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = mode;

        f.Service.OnDeviceOnly(f.Session.SessionId).Should().Be(restricted);
        (await f.Inspect()).OnDeviceOnly.Should().Be(restricted);
    }

    [Fact]
    public async Task AHostWithoutAModeSourcePresentsNoRestriction()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true, modes: false);

        f.Service.OnDeviceOnly(f.Session.SessionId).Should().BeFalse();
    }

    [Fact]
    public async Task AnOnlineEffectiveChoiceInAnOnDeviceOnlyChatIsUnavailableForThatReasonFirst()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = ModelProviderMode.LocalOnly;
        f.Snapshot = f.Snapshot with { Desired = new SessionProviderOverrides(ProviderService.Copilot) };

        var draft = await f.Inspect();

        draft.Availability.Should().Be(ProviderSelectionAvailability.OnDeviceOnly);
        draft.Effective.Should().BeNull();
    }

    [Fact]
    public async Task OnlinePicksAreRefusedInAnOnDeviceOnlyChatWhileOnDevicePicksStillApply()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = ModelProviderMode.LocalOnly;
        var draft = await f.Inspect();

        f.Service.PlanPick(draft, new(ProviderService.Copilot, new("exact-model")))
            .Should().Be(new SessionModelPickPlan(null, ProviderSelectionAvailability.OnDeviceOnly));
        f.Service.PlanPick(draft, new(ProviderService.Claude))
            .Should().Be(new SessionModelPickPlan(null, ProviderSelectionAvailability.OnDeviceOnly));
        await f.Service.ApplyNativeAsync(draft, f.Service.PlanPick(draft, new(ProviderService.Local)).Desired!, () => f.Eligible, f.Token);

        f.Snapshot.Desired.Service.Should().Be(ProviderService.Local);
    }

    [Fact]
    public async Task AnOnlinePickPlannedBeforeTheChatBecameOnDeviceOnlyIsNotApplied()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect();
        var plan = f.Service.PlanPick(draft, new(ProviderService.Copilot, new("exact-model")));
        f.Modes.Mode = ModelProviderMode.LocalOnly;

        await f.Service.Invoking(service => service.ApplyNativeAsync(draft, plan.Desired!, () => f.Eligible, f.Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("This session uses on-device models only*");

        f.Snapshot.Revision.Should().Be(0);
        // The refused draft was released rather than left holding preview capacity.
        for (var index = 0; index < 64; index++) { f.Service.Discard(await f.Inspect()); }
    }

    [Fact]
    public async Task AModeChangeDuringTheCommitStopsAnOnlinePick()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect();
        var plan = f.Service.PlanPick(draft, new(ProviderService.Copilot, new("exact-model")));
        var observed = f.Modes.Calls;
        f.Modes.OnObserve = () => { if (f.Modes.Calls > observed) { f.Modes.Mode = ModelProviderMode.LocalOnly; } };

        await f.Service.Invoking(service => service.ApplyNativeAsync(draft, plan.Desired!, () => f.Eligible, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();

        f.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task ANativePickWhoseAdmissionClosesBeforeTheCommitIsNotApplied()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect();
        var plan = f.Service.PlanPick(draft, new(ProviderService.Copilot, new("exact-model")));
        f.Profiles.Catalogue.AfterObservation = () => f.Eligible = false;

        await f.Service.Invoking(service => service.ApplyNativeAsync(draft, plan.Desired!, () => f.Eligible, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();

        f.Snapshot.Revision.Should().Be(0);
    }
}
