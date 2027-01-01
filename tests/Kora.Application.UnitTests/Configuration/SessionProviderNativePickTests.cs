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
    public async Task CapturedUnsetStaysUnsetUntilAnExplicitNativeReset()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var current = f.Profiles.Preferences.Value!;
        f.Snapshot = f.Snapshot with { Baseline = SessionProviderBaseline.Capture(null) };
        var draft = await f.Inspect();

        draft.Availability.Should().Be(ProviderSelectionAvailability.ServiceUnset);
        draft.Effective.Should().BeNull();
        f.Snapshot.Revision.Should().Be(0);
        f.Store.Tasks.Should().BeEmpty();

        var reset = await f.Service.ApplyNativeAsync(draft, SessionProviderOverrides.Inherit, () => f.Eligible, f.Token);
        reset.Baseline.Should().Be(SessionProviderBaseline.Capture(current));
        f.Profiles.Preferences.Value = new(ProviderService.Claude, []);
        (await f.Inspect()).Effective.Should().Be(current.For(ProviderService.Local));
        reset.Revision.Should().Be(1);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task SparseServiceKeepsItsActualCapturedTupleWhileAResetRejectsChangedPreferences()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var local = f.Profiles.Preferences.Value!.For(ProviderService.Local)!;
        var frozen = SessionProviderBaseline.Capture(new(ProviderService.Claude, [local]));
        f.Snapshot = f.Snapshot with { Baseline = frozen, Desired = new(ProviderService.Local, reasoning: local.Reasoning, binding: local) };
        f.Profiles.Preferences.Value = new(ProviderService.Copilot, []);

        var draft = await f.Inspect(RequestOrigin.ActivatedVoice);
        draft.Effective.Should().Be(local);
        var reset = f.Service.Reset(draft);
        f.Profiles.Preferences.Value = new(ProviderService.Local, [local]);
        await f.Service.Invoking(service => service.Confirm(reset, RequestOrigin.ActivatedVoice, () => f.Eligible, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();

        f.Snapshot.Baseline.Should().Be(frozen);
        f.Snapshot.Revision.Should().Be(0);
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

    private static SessionProviderProfile LegacyHeld(SessionProviderProfileConfigurationTests.Fixture f, bool freshPick = true) =>
        f.Snapshot with { Desired = new SessionProviderOverrides(ProviderService.Claude), Held = true, RequiresFreshPick = freshPick };

    [Theory]
    [InlineData(ModelProviderMode.HostedPreferred, ProviderService.Copilot, false, false, SessionHostedProcessingAuthorization.ExistingSessionMode)]
    [InlineData(ModelProviderMode.LocalOnly, ProviderService.Local, false, false, SessionHostedProcessingAuthorization.ExistingSessionMode)]
    [InlineData(ModelProviderMode.LocalOnly, ProviderService.Local, false, true, SessionHostedProcessingAuthorization.ExistingSessionMode)]
    [InlineData(ModelProviderMode.LocalOnly, ProviderService.Copilot, true, false, SessionHostedProcessingAuthorization.AllowEligibleHistory)]
    [InlineData(ModelProviderMode.LocalFirst, ProviderService.Claude, false, true, SessionHostedProcessingAuthorization.AllowEligibleHistory)]
    public async Task AFreshNativePickReplacesAnUnconfirmedLegacyChoiceAndDecidesHistoryFromThePickAlone(ModelProviderMode mode,
        ProviderService service, bool onlineOnly, bool unconfirmedHistory, SessionHostedProcessingAuthorization expected)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = mode;
        f.Snapshot = LegacyHeld(f);
        // An unconfirmed earlier history decision is data only; it never carries into the recovered choice.
        if (unconfirmedHistory) { f.Snapshot = f.Snapshot with { HostedProcessing = SessionHostedProcessingAuthorization.AllowEligibleHistory }; }
        if (onlineOnly) { f.Profiles.Catalogue.Installation = LocalProviderInstallation.Missing; }
        var draft = await f.Inspect();

        draft.Effective.Should().BeNull();
        Kora.Application.Presentation.ChatModelPicker.ChipLabel(draft).Should().Be("Choose a model again");
        Kora.Application.Presentation.ModelSelectionText.ChatModel(draft).Should().Contain("Claude");
        f.Service.Invoking(owner => owner.Reset(draft)).Should().Throw<InvalidOperationException>();
        var desired = f.Service.PlanManualPick(draft, new(service, new("exact-model"))).Desired!;
        f.Service.RecoveryAllowsHistory(draft, desired).Should().Be(expected == SessionHostedProcessingAuthorization.AllowEligibleHistory);
        await f.Service.RecoverNativeAsync(draft, desired, () => f.Eligible, f.Token);

        f.Store.Recoveries.Should().ContainSingle().Which.Should().Match<SessionProviderProfileUpdate>(update =>
            update.HostedProcessing == expected && update.Baseline == null && update.Desired.Service == service);
        f.Snapshot.Held.Should().BeFalse();
        f.Store.Kinds.Should().BeEmpty();
    }

    [Theory]
    [InlineData("runtime-hold")]
    [InlineData("service-only")]
    [InlineData("typed")]
    [InlineData("no-history-review")]
    [InlineData("unknown-mode")]
    [InlineData("history-review-revoked")]
    [InlineData("changed")]
    [InlineData("admission")]
    [InlineData("discarded")]
    [InlineData("inactive")]
    [InlineData("local-missing")]
    [InlineData("unlisted")]
    [InlineData("saved-released")]
    [InlineData("saved-confirmed")]
    [InlineData("saved-session")]
    [InlineData("saved-revision")]
    [InlineData("saved-processing")]
    [InlineData("saved-baseline")]
    [InlineData("saved-choice")]
    public async Task OnlyAnExactCompleteNativePickCanReplaceAnUnconfirmedLegacyChoice(string refusal)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = ModelProviderMode.LocalOnly;
        f.Snapshot = LegacyHeld(f, freshPick: !string.Equals(refusal, "runtime-hold", StringComparison.Ordinal));
        if (string.Equals(refusal, "inactive", StringComparison.Ordinal)) { f.Snapshot = f.Snapshot with { Session = f.Snapshot.Session with { IsActive = false } }; }
        var held = f.Snapshot;
        var draft = await f.Inspect(string.Equals(refusal, "typed", StringComparison.Ordinal) ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        var desired = refusal switch
        {
            "service-only" => new SessionProviderOverrides(ProviderService.Local),
            "local-missing" => f.Service.PlanManualPick(draft, new(ProviderService.Local, new("exact-model"))).Desired!,
            _ => f.Service.PlanManualPick(draft, new(ProviderService.Copilot, new("exact-model"))).Desired!,
        };
        switch (refusal)
        {
            case "no-history-review": f.Modes.AllowHostedProcessingReview = false; break;
            case "unknown-mode": f.Modes.Mode = ModelProviderMode.Unknown; break;
            case "history-review-revoked": f.AfterProfileRead = _ => f.Modes.AllowHostedProcessingReview = false; break;
            case "changed": f.AfterProfileRead = _ => f.Snapshot = f.Snapshot with { Revision = 7 }; break;
            case "admission": f.Eligible = false; break;
            case "discarded": f.Service.Discard(draft); break;
            // The pick was planned from an earlier list; this chat's current draft no longer offers it.
            case "local-missing":
                f.Profiles.Catalogue.Installation = LocalProviderInstallation.Missing;
                draft = await f.Inspect();
                break;
            case "unlisted":
                f.Profiles.Catalogue.Model = "other";
                draft = await f.Inspect();
                break;
        }
        // The saved profile changed between inspection and recovery.
        f.Snapshot = refusal switch
        {
            "saved-released" => f.Snapshot with { Held = false },
            "saved-confirmed" => f.Snapshot with { RequiresFreshPick = false },
            "saved-session" => f.Snapshot with { Session = f.Snapshot.Session with { IsActive = false } },
            "saved-revision" => f.Snapshot with { Revision = 7 },
            "saved-processing" => f.Snapshot with { HostedProcessing = SessionHostedProcessingAuthorization.AllowEligibleHistory },
            "saved-baseline" => f.Snapshot with { Baseline = SessionProviderBaseline.Capture(null) },
            "saved-choice" => f.Snapshot with { Desired = new SessionProviderOverrides(ProviderService.Local) },
            _ => f.Snapshot,
        };
        var saved = f.Snapshot;

        await f.Service.Invoking(owner => owner.RecoverNativeAsync(draft, desired, () => f.Eligible, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();

        f.Store.Recoveries.Should().BeEmpty();
        f.Snapshot.Should().Be(string.Equals(refusal, "changed", StringComparison.Ordinal) ? held with { Revision = 7 } : saved);
        if (string.Equals(refusal, "runtime-hold", StringComparison.Ordinal)) { Kora.Application.Presentation.ChatModelPicker.ChipLabel(draft).Should().Be("Model change held"); }
    }

    [Fact]
    public async Task ASecondRecoveryStartedWhileOneIsApplyingIsRefused()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Snapshot = LegacyHeld(f);
        var draft = await f.Inspect();
        var other = await f.Inspect();
        var desired = f.Service.PlanManualPick(draft, new(ProviderService.Local, new("exact-model"))).Desired!;
        Task? second = null;
        f.AfterProfileRead = _ => second ??= f.Service.RecoverNativeAsync(other, desired, () => f.Eligible, f.Token);

        await f.Service.RecoverNativeAsync(draft, desired, () => f.Eligible, f.Token);

        await second!.Invoking(task => task).Should().ThrowAsync<InvalidOperationException>();
        f.Store.Recoveries.Should().ContainSingle();
    }

    [Fact]
    public async Task AnOnlinePickInAChatWithoutAModePolicyKeepsTheExistingHistoryDecision()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true, modes: false);
        f.Snapshot = LegacyHeld(f);
        var draft = await f.Inspect();
        var desired = f.Service.PlanManualPick(draft, new(ProviderService.Copilot, new("exact-model"))).Desired!;

        f.Service.RecoveryAllowsHistory(draft, desired).Should().BeFalse();
    }

    [Theory]
    [InlineData("unset", "no model")]
    [InlineData("listed", "GitHub Copilot Advertised fake model")]
    [InlineData("unlisted", "GitHub Copilot exact-model")]
    public async Task AnUnconfirmedChoiceIsShownAsDataOnly(string saved, string shown)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var pick = f.Service.PlanManualPick(await f.Inspect(), new(ProviderService.Copilot, new("exact-model"))).Desired!;
        f.Snapshot = f.Snapshot with
        {
            Desired = string.Equals(saved, "unset", StringComparison.Ordinal) ? new SessionProviderOverrides(ProviderService.Unset) : pick,
            Held = true, RequiresFreshPick = true,
        };
        if (string.Equals(saved, "unlisted", StringComparison.Ordinal)) { f.Profiles.Catalogue.Model = "other"; }
        var draft = await f.Inspect();

        Kora.Application.Presentation.ModelSelectionText.ChatModel(draft).Should().Contain("saved choice (" + shown + ").");
    }

    [Fact]
    public async Task AChatNeedingAFreshPickExplainsWhyItsModelCantBeUsed()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Snapshot = LegacyHeld(f);
        var draft = await f.Inspect();

        draft.Status.Should().StartWith("Unavailable: an earlier model change couldn't be confirmed");
        var groups = Kora.Application.Presentation.ChatModelPicker.Build(draft, null, null, new());
        groups.SelectMany(group => group.Defaults).Should().Contain(row =>
            row.Label == "Starting model · unavailable: choose a specific model to replace the unconfirmed choice");
    }
}
