using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Testing;

namespace Kora.Application.UnitTests.Presentation;

public sealed class ChatModelPickerTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    [Fact]
    public void SearchingForCodexKeepsCopilotModelsButNeverSurfacesTheRetiredProviderOrItsPins()
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Codex, new("codex-1"));
        var observation = new ProviderCatalogueObservation(LocalProviderInstallation.Missing,
            Observation().Catalogues.Select(item => item.Service == ProviderService.Copilot
                ? new ProviderCapabilityCatalogue(item.Service, item.Status, item.Account, item.Revision, item.ObservedAt,
                    item.ValidUntil, [Model(ModelProviderIdentity.Copilot, 1, "GPT Codex")])
                : item).ToArray());
        var app = new ProviderProfilePreferences(ProviderService.Codex, []);
        var draft = new SessionProviderDraft(new(new(new(Guid.NewGuid()), new(1), true), 0, SessionProviderOverrides.Inherit, false),
            app, observation, null, RequestOrigin.LocalUi, static () => true, 1, ProviderSelectionAvailability.ServiceUnavailable, Now);
        var chat = ChatModelPicker.Build(draft, "codex", pins, new());
        var settings = ChatModelPicker.SettingsGroups(new(app, observation, Now), "codex", pins, new(), null, new(true, true));
        foreach (var groups in new[] { chat, settings })
        {
            var row = groups.Should().ContainSingle().Which.Rows.Should().ContainSingle().Which;
            row.Service.Should().Be(ProviderService.Copilot);
            row.Label.Should().Be("GPT Codex");
            row.Enabled.Should().BeTrue();
            row.IsCurrent.Should().BeFalse();
        }
        app.Service.Should().Be(ProviderService.Codex);
    }

    [Theory]
    [InlineData(LocalProviderInstallation.Installed, ProviderCatalogueStatus.Unavailable, "couldn't verify the running app")]
    [InlineData(LocalProviderInstallation.Unknown, ProviderCatalogueStatus.Unavailable, "couldn't verify the Ollama installation")]
    [InlineData(LocalProviderInstallation.Installed, ProviderCatalogueStatus.Current, "Ollama reported no available models")]
    public void OllamaInstallationDoesNotAuthorizeModelsOrImplyAnEmptyVerifiedList(
        LocalProviderInstallation installation, ProviderCatalogueStatus status, string detail)
    {
        var baseline = Observation();
        var observation = new ProviderCatalogueObservation(installation, baseline.Catalogues.Select(item =>
            item.Service == ProviderService.Local ? new ProviderCapabilityCatalogue(item.Service, status,
                status == ProviderCatalogueStatus.Current ? new("account") : null, new(1), Now, Now.AddMinutes(1), []) : item).ToArray());
        var group = ChatModelPicker.SettingsGroups(new(new(ProviderService.Unset, []), observation, Now),
            null, PinnedModels.Empty, new(), null, new(true, false)).Single(item => item.Service == ProviderService.Local);
        group.Rows.Should().BeEmpty();
        group.Status.Should().Contain(detail).And.Contain("Readiness").And.NotContain("install one");
    }

    [Theory]
    [InlineData("private", "Private access isn't available")]
    [InlineData("failure", "Synthetic bounded metadata recovery")]
    [InlineData("current-failure", "Synthetic bounded metadata recovery")]
    [InlineData("not-loaded", "Checking this service")]
    [InlineData("settings", "Model settings aren't confirmed")]
    [InlineData("local-off", "On-device models are turned off")]
    [InlineData("local-missing", "Ollama isn't installed")]
    public void SettingsGroupsPreserveTheSpecificAdmissionOrRefreshRecoveryForEachUnavailableService(string boundary, string expected)
    {
        var baseline = Observation();
        var current = boundary is "current-failure" or "local-missing";
        var observation = new ProviderCatalogueObservation(boundary is "local-missing"
            ? LocalProviderInstallation.Missing : baseline.Installation,
            baseline.Catalogues.Select(item => current ? item : new ProviderCapabilityCatalogue(item.Service,
                ProviderCatalogueStatus.Unavailable, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), [])).ToArray());
        var refresh = new ProviderCatalogueRefreshState(1, observation,
            observation.Catalogues.Select(item => new ProviderCatalogueServiceState(item.Service,
                boundary is "private" ? ProviderCatalogueRefreshPhase.WaitingForAdmission
                    : boundary is "not-loaded" ? ProviderCatalogueRefreshPhase.NotLoaded : ProviderCatalogueRefreshPhase.Failed,
                null, boundary is "failure" or "current-failure" ? expected : null)).ToArray());
        var groups = ChatModelPicker.SettingsGroups(new(new(ProviderService.Unset, []), observation, Now),
            null, PinnedModels.Empty, new(), refresh, boundary is "settings" ? null : new(boundary is not "local-off", true));
        groups.Single(group => group.Service == (boundary is "local-off" or "local-missing"
            ? ProviderService.Local : ProviderService.Claude)).Status.Should().Contain(expected);
    }

    [Fact]
    public void SettingsGlobalPinsCarryTheirOwnServiceAndSnapshotEvenWhenModelIdsAndLabelsMatch()
    {
        var observation = Observation();
        var snapshot = new ProviderSelectionSnapshot(new(ProviderService.Unset, []), observation, Now);
        var pins = PinnedModels.Empty.Pin(ProviderService.Copilot, new("model-1")).Pin(ProviderService.Claude, new("model-1"));

        var groups = ChatModelPicker.SettingsGroups(snapshot, null, pins, new(), null, new(true, true));

        groups[0].Title.Should().Be("Pinned");
        groups[0].Rows.Select(row => row.Service).Should().Equal(ProviderService.Copilot, ProviderService.Claude);
        groups[0].Rows.Should().OnlyContain(row => row.Enabled && ReferenceEquals(row.SettingsSnapshot, snapshot));
        groups[0].Rows.Select(row => row.PinLabel).Should().Equal("Unpin GPT Five on GitHub Copilot", "Unpin Sonnet 5.5 on Claude");
        groups.Skip(1).SelectMany(group => group.Rows).Should().NotContain(row => row.Model!.Id.Value == "model-1");
        groups.Should().HaveCount(4);
        var scoped = ChatModelPicker.SettingsGroups(snapshot, null, pins, new(), null, new(true, true), ProviderService.Copilot);
        scoped.SelectMany(group => group.Rows).Should().ContainSingle().Which.Service.Should().Be(ProviderService.Copilot);
        var chat = ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), null, pins, new());
        chat.Single(group => group.Service == ProviderService.Claude).Other.Should().ContainSingle().Which.Enabled.Should().BeTrue();
        chat.Single(group => group.Service == ProviderService.Copilot).Pinned.Should().ContainSingle().Which.Enabled.Should().BeTrue();
        chat.Should().OnlyContain(group => group.IsPlainGroup && !group.IsServiceSection);
        chat
            .SelectMany(group => group.Rows).Should().OnlyContain(row => row.SettingsSnapshot == null, "Settings provenance supplies no chat processing authority");
    }

    [Fact]
    public void SettingsRefreshKeepsUnchangedRowsWhileMovingInsertingAndRemovingExactModels()
    {
        var snapshot = new ProviderSelectionSnapshot(new(ProviderService.Unset, []), Observation(), Now);
        var sections = new ModelPickerSections();
        var group = ChatModelPicker.SettingsGroups(snapshot, null, PinnedModels.Empty, sections, null, new(true, true))
            .Single(item => item.Service == ProviderService.Claude);
        var first = group.Other[0];
        var second = group.Other[1];
        group.UpdateSettings(new(ProviderService.Claude, "Claude", "Checking", [], [], [second, first], false, sections, settings: true));
        group.Other[0].Should().BeSameAs(second);
        group.Other[1].Should().BeSameAs(first);
        var inserted = first with { Model = Model(ModelProviderIdentity.Claude, 3, "New model"), Label = "New model" };
        group.UpdateSettings(new(ProviderService.Claude, "Claude", null, [], [], [inserted, first], false, sections, settings: true));
        group.Other.Select(row => row.Label).Should().Equal("New model", first.Label);
        group.Other[1].Should().BeSameAs(first);
        group.Rows.Should().NotContain(second);
        snapshot.App.Service.Should().Be(ProviderService.Unset);
    }

    [Theory]
    [InlineData("label")]
    [InlineData("app")]
    [InlineData("catalogue")]
    [InlineData("account")]
    public void SettingsRefreshReplacesChangedDisplayProvenanceRatherThanKeepingAStaleRow(string change)
    {
        var observation = Observation();
        var snapshot = new ProviderSelectionSnapshot(new(ProviderService.Unset, []), observation, Now);
        var sections = new ModelPickerSections();
        var group = ChatModelPicker.SettingsGroups(snapshot, null, PinnedModels.Empty, sections, null, new(true, true))
            .Single(item => item.Service == ProviderService.Claude);
        var original = group.Other[0];
        var changedObservation = change is "account" ? new ProviderCatalogueObservation(observation.Installation,
            observation.Catalogues.Select(catalogue => catalogue.Service != ProviderService.Claude ? catalogue
                : new ProviderCapabilityCatalogue(catalogue.Service, catalogue.Status, new("different-account"),
                    catalogue.Revision, catalogue.ObservedAt, catalogue.ValidUntil, catalogue.Models)).ToArray()) : observation;
        var nextSnapshot = new ProviderSelectionSnapshot(
            change is "app" ? new(ProviderService.Claude, [Claude("model-1")]) : snapshot.App,
            change is "catalogue" ? Observation() : changedObservation, Now);
        var changed = original with
        { SettingsSnapshot = nextSnapshot, Label = change is "label" ? "Changed label" : original.Label };

        group.UpdateSettings(new(ProviderService.Claude, "Claude", null, [], [], [changed], false, sections, settings: true));

        group.Other.Should().ContainSingle().Which.Should().BeSameAs(changed);
        group.Other[0].Should().NotBeSameAs(original);
    }

    [Fact]
    public void UnavailablePinUpdatesDoNotCarryAStaleSnapshotOrEnableTheMissingModel()
    {
        var row = new ChatModelRow(ProviderService.Local, null, "missing-model", null, "Unavailable", false, false,
            IsPinned: true, PinnedId: new("missing-model"));
        var sections = new ModelPickerSections();
        var group = new ChatModelGroup(ProviderService.Local, "Local", null, [], [], [row], false, sections, settings: true);
        group.UpdateSettings(new(ProviderService.Local, "Local", null, [], [], [row with { }], false, sections, settings: true));
        group.Other[0].Should().BeSameAs(row);
        var snapshot = new ProviderSelectionSnapshot(new(ProviderService.Unset, []), Observation(), Now);
        var withSnapshot = row with { SettingsSnapshot = snapshot };
        group.UpdateSettings(new(ProviderService.Local, "Local", null, [], [], [withSnapshot], false, sections, settings: true));
        group.Other[0].Should().BeSameAs(withSnapshot);
        group.UpdateSettings(new(ProviderService.Local, "Local", null, [], [], [row], false, sections, settings: true));
        group.Other[0].Should().BeSameAs(row);
        group.Other[0].Enabled.Should().BeFalse();
    }

    [Fact]
    public void SettingsSearchDoesNotOverwriteTheUsersCollapsedSection()
    {
        var sections = new ModelPickerSections();
        var group = new ChatModelGroup(ProviderService.Claude, "Claude", null, [], [], [], false, sections, settings: true);
        group.IsServiceSection.Should().BeTrue();
        group.IsPlainGroup.Should().BeFalse();
        group.ServiceExpanded = false;
        group.UpdateSettings(new(ProviderService.Claude, "Claude", null, [], [], [], true, sections, settings: true));
        group.ServiceExpanded.Should().BeTrue();
        group.ServiceExpanded = true;
        group.UpdateSettings(new(ProviderService.Claude, "Claude", null, [], [], [], false, sections, settings: true));
        group.ServiceExpanded.Should().BeFalse();
        new ChatModelGroup(ProviderService.Unset, "Pinned", null, [], [], [], false, sections, settings: true)
            .IsPlainGroup.Should().BeTrue();
    }

    [Theory]
    [InlineData(false, true, ProviderService.Claude)]
    [InlineData(true, false, ProviderService.Claude)]
    [InlineData(true, true, ProviderService.Copilot)]
    public void SettingsRefreshCannotRetargetAnotherSurfaceOrService(bool currentSettings, bool nextSettings, ProviderService nextService)
    {
        var current = new ChatModelGroup(ProviderService.Claude, "Claude", null, [], [], [], false, new(), settings: currentSettings);
        var next = new ChatModelGroup(nextService, "Other", null, [], [], [], false, new(), settings: nextSettings);
        current.Invoking(group => group.UpdateSettings(next)).Should().Throw<InvalidOperationException>();
        current.Rows.Should().BeEmpty();
    }

    [Theory]
    [InlineData("auth", "Sign in under Models")]
    [InlineData("checking", "Checking this service")]
    [InlineData("off", "Online models are turned off. Turn on Allow online models under Models > All chats.")]
    [InlineData("expired", "out of date")]
    public void SettingsUnavailableServicesKeepPinnedRowsDisabledAndExplainTheirActualState(string condition, string expected)
    {
        var baseline = Observation();
        var status = string.Equals(condition, "auth", StringComparison.Ordinal) ? ProviderCatalogueStatus.AuthenticationRequired : ProviderCatalogueStatus.Unavailable;
        var claude = string.Equals(condition, "expired", StringComparison.Ordinal)
            ? new ProviderCapabilityCatalogue(ProviderService.Claude, ProviderCatalogueStatus.Current, new("account"), new(1),
                Now.AddMinutes(-1), Now, baseline.For(ProviderService.Claude).Models)
            : new ProviderCapabilityCatalogue(ProviderService.Claude, status, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []);
        var observation = new ProviderCatalogueObservation(baseline.Installation,
            baseline.Catalogues.Select(item => item.Service == ProviderService.Claude ? claude : item).ToArray());
        var snapshot = new ProviderSelectionSnapshot(new(ProviderService.Claude, []), observation, Now);
        var refresh = new ProviderCatalogueRefreshState(1, observation,
            baseline.Catalogues.Select(item => new ProviderCatalogueServiceState(item.Service,
                string.Equals(condition, "checking", StringComparison.Ordinal) ? ProviderCatalogueRefreshPhase.Refreshing : ProviderCatalogueRefreshPhase.Unavailable, null, null)).ToArray());
        var groups = ChatModelPicker.SettingsGroups(snapshot, null, PinnedModels.Empty.Pin(ProviderService.Claude, new("model-1")),
            new(), refresh, new(true, !string.Equals(condition, "off", StringComparison.Ordinal)));
        var pinned = groups[0].Rows.Single();
        pinned.Enabled.Should().BeFalse();
        pinned.AccessibleName.Should().Contain(expected);
        groups.Single(group => group.Service == ProviderService.Claude).Status.Should().Contain(expected);
        groups.Single(group => group.Service == ProviderService.Claude).Other.Should().BeEmpty();
        snapshot.App.Service.Should().Be(ProviderService.Claude);
    }

    private static ProviderCatalogueModel Model(ModelProviderIdentity provider, int index, string label, string? notice = null,
        decimal? cost = null, DateTimeOffset? releasedAt = null, bool deprecated = false) =>
        new(new("model-" + index), label, new(provider, new(new Guid(index + 1, 0, 0, new byte[8])), new(1)),
        [new(new("high"), "High", false)], [new(new("window"), "200K", false, 200000)],
        TestModelBindings.For("model-" + index), notice, cost) { ReleasedAt = releasedAt, IsDeprecated = deprecated };

    private static ProviderCatalogueObservation Observation() => new(LocalProviderInstallation.Missing,
    [
        new(ProviderService.Local, ProviderCatalogueStatus.Unavailable, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []),
        new(ProviderService.Copilot, ProviderCatalogueStatus.Current, new("account"), new(1), Now.AddMinutes(-1), Now.AddMinutes(1),
            [Model(ModelProviderIdentity.Copilot, 1, "GPT Five", "Retiring soon", 0.33m)]),
        new(ProviderService.Claude, ProviderCatalogueStatus.Current, new("account"), new(1), Now.AddMinutes(-1), Now.AddMinutes(1),
            [Model(ModelProviderIdentity.Claude, 1, "Sonnet 5.5", cost: 3m, releasedAt: Now.AddYears(55)),
                Model(ModelProviderIdentity.Claude, 2, "Opus 5", releasedAt: Now.AddYears(54))]),
        new(ProviderService.Codex, ProviderCatalogueStatus.Unavailable, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []),
    ]);

    private static ProviderProfileTuple Claude(string model) =>
        new(ProviderService.Claude, new("account"), new(1), new(model), new("high"), new("window"));

    private static SessionProviderDraft Draft(SessionProviderOverrides desired, bool held = false, bool onDeviceOnly = false,
        bool canReviewHosted = false, ProviderCatalogueObservation? observed = null)
    {
        var app = new ProviderProfilePreferences(ProviderService.Claude, [Claude("model-1")]);
        var observation = observed ?? Observation();
        // Mirrors inspection: an online effective service in an on-device-only chat is unavailable for that reason.
        var availability = onDeviceOnly ? ProviderSelectionAvailability.OnDeviceOnly : desired.Explain(app, observation, Now);
        return new(new(new(new(Guid.NewGuid()), new(1), true), 0, desired, held), app, observation,
            availability == ProviderSelectionAvailability.Available ? desired.ResolveDesired(app) : null,
            RequestOrigin.LocalUi, static () => true, 1, availability, Now, onDeviceOnly,
            onDeviceOnly ? ModelProviderMode.LocalOnly : ModelProviderMode.HostedPreferred, canReviewHosted);
    }

    [Fact]
    public void ASeededOnDeviceChatOffersAnExplicitOnlineReviewWithoutClaimingItAlreadyChangedProcessing()
    {
        var draft = Draft(SessionProviderOverrides.Inherit, onDeviceOnly: true, canReviewHosted: true);
        var rows = ChatModelPicker.Build(draft, null, PinnedModels.Empty, new())
            .Single(group => group.Service == ProviderService.Claude).Rows.Where(row => row.Model is not null).ToArray();
        rows.Should().NotBeEmpty().And.OnlyContain(row => row.Enabled);
        draft.Saved.HostedProcessing.Should().Be(Kora.Core.Storage.SessionHostedProcessingAuthorization.ExistingSessionMode);
        draft.OnDeviceOnly.Should().BeTrue();
    }

    [Theory]
    [InlineData(ProviderService.Claude, ProviderCatalogueStatus.Unavailable, "Kora couldn't load the model list. Check Settings > Models > Claude.")]
    [InlineData(ProviderService.Copilot, ProviderCatalogueStatus.Unavailable, "Kora couldn't load the model list. Check Settings > Models > GitHub Copilot.")]
    [InlineData(ProviderService.Claude, ProviderCatalogueStatus.AuthenticationRequired, "Sign in under Settings > Models > Claude to see models.")]
    public void AnOnlineServiceWithoutASavedModelOrModelListSaysWhereToFixItWithoutAnAccountAction(
        ProviderService service, ProviderCatalogueStatus status, string expected)
    {
        var original = Observation();
        var observation = new ProviderCatalogueObservation(original.Installation, original.Catalogues.Select(item =>
            item.Service != service ? item
                : new ProviderCapabilityCatalogue(service, status, null, item.Revision, item.ObservedAt, item.ValidUntil, [])).ToArray());
        var app = new ProviderProfilePreferences(ProviderService.Local, []);
        var draft = new SessionProviderDraft(new(new(new(Guid.NewGuid()), new(1), true), 0, SessionProviderOverrides.Inherit, false),
            app, observation, null, RequestOrigin.LocalUi, static () => true, 1,
            SessionProviderOverrides.Inherit.Explain(app, observation, Now), Now);

        var group = ChatModelPicker.Build(draft, null, null, new()).Single(item => item.Service == service);

        group.Status.Should().Be(expected);
        group.RecoveryLabel.Should().BeNull();
        var appDefault = group.Defaults.Should().ContainSingle().Which;
        appDefault.Label.Should().Be("Starting model · unavailable: no model was saved for this provider");
        appDefault.Enabled.Should().BeFalse();
        group.Rows.Should().OnlyContain(row => row.Model == null);
    }

    [Fact]
    public void ACurrentEmptyCatalogueExplainsMissingModelsWithoutInventingAnAccountFailure()
    {
        var original = Observation();
        var empty = new ProviderCatalogueObservation(original.Installation, original.Catalogues.Select(catalogue =>
            catalogue.Service == ProviderService.Claude
                ? new ProviderCapabilityCatalogue(catalogue.Service, catalogue.Status, catalogue.Account, catalogue.Revision,
                    catalogue.ObservedAt, catalogue.ValidUntil, []) : catalogue).ToArray());
        var group = ChatModelPicker.SettingsGroups(new(new(ProviderService.Unset, []), empty, Now),
            null, PinnedModels.Empty, new(), null, new(true, true)).Single(item => item.Service == ProviderService.Claude);
        group.Rows.Should().BeEmpty();
        group.Status.Should().Contain("No models are offered").And.NotContain("Sign in");
    }

    [Fact]
    public void AnOnDeviceOnlyChatKeepsOnlineModelsVisibleButDisabledWithTheReason()
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Claude, new("model-2"));
        var draft = Draft(SessionProviderOverrides.Inherit, onDeviceOnly: true);

        var groups = ChatModelPicker.Build(draft, null, pins, new());

        const string Mode = " Choose an online model in this chat's model picker. Independent host restrictions still apply.";
        groups[0].Status.Should().StartWith("On-device (Ollama) isn't available because Ollama isn't installed");
        // A listable service names only the chat's restriction; a service with its own problem names that first, so the
        // advice is neither circular nor hides a missing sign-in.
        groups.Skip(1).Select(group => group.Status).Should().Equal(
            "GitHub Copilot can't be used in this session because it uses on-device models only." + Mode,
            "Claude can't be used in this session because it uses on-device models only." + Mode);
        groups.Select(group => group.Status).Should().NotContain(status => status!.Contains("use on-device for this session", StringComparison.Ordinal));
        groups.Skip(1).SelectMany(group => group.Defaults).Should().OnlyContain(row => !row.Enabled
            && row.Label == "Starting model · unavailable: this session uses on-device models only"
            && row.AccessibleName == row.Label && !row.CanShowDetails);
        var claude = groups.Single(group => group.Service == ProviderService.Claude);
        claude.Pinned.Should().ContainSingle().Which.Should().Match<ChatModelRow>(row => row.Label == "Opus 5" && !row.Enabled
            && row.CanPin && row.Badges == "Unavailable" && !row.CanShowDetails
            && row.AccessibleName == "Opus 5, Unavailable, this session uses on-device models only");
        claude.Other.Should().ContainSingle().Which.Badges.Should().Be("3× · Starting model · Unavailable");
        groups.SelectMany(group => group.Rows).Should().OnlyContain(row => !row.IsCurrent);
        ChatModelPicker.ChipLabel(draft).Should().Be("Model unavailable");
    }

    private static ChatModelGroup HostedGroup(HostedModelAccount account, ProviderCatalogueRefreshPhase phase,
        ProviderService service = ProviderService.Claude, ProviderCatalogueStatus status = ProviderCatalogueStatus.Unavailable,
        bool restricted = false, bool empty = false, bool cached = true)
    {
        var original = Observation();
        var observation = new ProviderCatalogueObservation(original.Installation, original.Catalogues.Select(item =>
            item.Service != service || status == ProviderCatalogueStatus.Current && !empty ? item
                : new ProviderCapabilityCatalogue(service, status, status == ProviderCatalogueStatus.Current ? item.Account : null,
                    item.Revision, item.ObservedAt, item.ValidUntil, [])).ToArray());
        var refresh = cached ? new ProviderCatalogueRefreshState(1, observation, observation.Catalogues.Select(item =>
            new ProviderCatalogueServiceState(item.Service, phase, null,
                phase == ProviderCatalogueRefreshPhase.Failed ? "Refresh failed." : null)).ToArray()) : null;
        var pins = PinnedModels.Empty.Pin(service, new("retired"));
        var draft = Draft(SessionProviderOverrides.Inherit, onDeviceOnly: restricted, observed: observation);
        return ChatModelPicker.Build(draft, null, pins, new(), refresh, _ => account).Single(group => group.Service == service);
    }

    [Fact]
    public void AccountEvidenceSurvivesUnavailableMetadataWithoutRepeatingTheFailureAsADefault()
    {
        var copilot = HostedGroup(HostedModelAccount.SignedOut, ProviderCatalogueRefreshPhase.Unavailable, ProviderService.Copilot);
        copilot.Status.Should().Be("You're not signed in.");
        copilot.RecoveryName.Should().Be("Sign in with GitHub");
        copilot.Defaults.Should().BeEmpty();
        copilot.Rows.Should().ContainSingle().Which.Should().Match<ChatModelRow>(row => row.IsPinned && !row.Enabled && row.CanPin);

        var claude = HostedGroup(HostedModelAccount.SignedOut, ProviderCatalogueRefreshPhase.Unavailable,
            status: ProviderCatalogueStatus.AuthenticationRequired);
        claude.Defaults.Should().BeEmpty();
        claude.RecoveryLabel.Should().Be("Sign in to Claude");
        var rejected = HostedGroup(HostedModelAccount.SignInAgain, ProviderCatalogueRefreshPhase.Failed);
        rejected.Status.Should().Be("Kora can't use the saved sign-in.");
        rejected.RecoveryName.Should().Be("Sign in again · Claude");
        var blocked = HostedGroup(HostedModelAccount.SignedOut, ProviderCatalogueRefreshPhase.Unavailable, restricted: true);
        blocked.Status.Should().StartWith("You're not signed in. This session also uses on-device models only.");
        blocked.RecoveryLabel.Should().BeNull();
    }

    [Fact]
    public void UnknownAndFailedChecksNeitherAssumeExpiryNorAskForCredentials()
    {
        var pending = HostedGroup(HostedModelAccount.Unknown, ProviderCatalogueRefreshPhase.NotLoaded);
        pending.Status.Should().Contain("hasn't checked");
        pending.RecoveryName.Should().Be("Check availability · Claude");
        var unknown = HostedGroup(HostedModelAccount.Unknown, ProviderCatalogueRefreshPhase.Unavailable);
        unknown.Status.Should().Be("Kora couldn't confirm which models are available.");
        unknown.RecoveryLabel.Should().Be("Check availability");
        var outage = HostedGroup(HostedModelAccount.SignedIn, ProviderCatalogueRefreshPhase.Unavailable);
        outage.Status.Should().StartWith("You're signed in");
        outage.RecoveryLabel.Should().Be("Check availability");
        var failed = HostedGroup(HostedModelAccount.SignedIn, ProviderCatalogueRefreshPhase.Failed);
        failed.Status.Should().Contain("couldn't refresh");
        failed.RecoveryLabel.Should().Be("Check availability");
        var retained = HostedGroup(HostedModelAccount.SignedIn, ProviderCatalogueRefreshPhase.Failed, status: ProviderCatalogueStatus.Current);
        retained.Status.Should().Contain("last checked list");
        retained.Defaults.Should().ContainSingle().Which.Enabled.Should().BeTrue();
        retained.RecoveryLabel.Should().Be("Check availability");
        var empty = HostedGroup(HostedModelAccount.SignedIn, ProviderCatalogueRefreshPhase.Current,
            status: ProviderCatalogueStatus.Current, empty: true);
        empty.Status.Should().Contain("offered no models");
        empty.Defaults.Should().BeEmpty();
        HostedGroup(HostedModelAccount.Unknown, ProviderCatalogueRefreshPhase.Unavailable,
            status: ProviderCatalogueStatus.AuthenticationRequired, cached: false).Status.Should().Contain("Settings > Models > Claude");
    }

    [Fact]
    public void SetupPrivacyAndLoadingHoldsGiveSpecificGuidanceWithoutAccountActions()
    {
        foreach (var (account, phase, reason) in new[]
        {
            (HostedModelAccount.Unknown, ProviderCatalogueRefreshPhase.Refreshing, "checking the model list"),
            (HostedModelAccount.SignedOut, ProviderCatalogueRefreshPhase.WaitingForAdmission, "private access"),
            (HostedModelAccount.Unavailable, ProviderCatalogueRefreshPhase.Unavailable, "can't access this account"),
            (HostedModelAccount.CliRequired, ProviderCatalogueRefreshPhase.Unavailable, "verified GitHub Copilot CLI"),
            (HostedModelAccount.SigningIn, ProviderCatalogueRefreshPhase.Unavailable, "sign-in is in progress"),
            (HostedModelAccount.SettingsUnknown, ProviderCatalogueRefreshPhase.WaitingForAdmission, "couldn't confirm"),
            (HostedModelAccount.OnlineDisabled, ProviderCatalogueRefreshPhase.WaitingForAdmission, "Online models are off. Turn on Allow online models in Settings > Models > All chats."),
        })
        {
            var group = HostedGroup(account, phase, ProviderService.Copilot);
            group.Status.Should().Contain(reason);
            group.RecoveryName.Should().BeNull();
            group.Defaults.Should().BeEmpty();
        }
        ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), null, null, new(), account: _ => HostedModelAccount.SignedOut)
            .Should().NotContain(group => group.Service == ProviderService.Codex);
    }

    [Fact]
    public void UndatedChoicesUseDisplayNamesThenExactIdsWithoutMovingTheSelectionOrReorderingTheCatalogue()
    {
        var selected = Model(ModelProviderIdentity.Copilot, 1, "Zulu");
        var second = Model(ModelProviderIdentity.Copilot, 3, "Alpha");
        var first = Model(ModelProviderIdentity.Copilot, 2, "alpha");
        ProviderCatalogueModel[] models = [selected, second, first];

        var group = ChatModelPicker.ServiceGroup(ProviderService.Copilot, models, null, selected.Id, null, null, new());

        group.Other.Select(row => row.Model).Should().Equal(first, second, selected);
        group.Other.Single(row => row.IsCurrent).Model.Should().BeSameAs(selected);
        models.Should().Equal(selected, second, first);
    }

    [Fact]
    public void PickerOrdersKnownReleasesNewestFirstWithinLifecycleThenUndatedChoicesByName()
    {
        var release = DateTimeOffset.UnixEpoch.AddYears(55);
        var group = ChatModelPicker.ServiceGroup(ProviderService.Claude,
        [
            Model(ModelProviderIdentity.Claude, 1, "Retiring", releasedAt: release.AddDays(1), deprecated: true),
            Model(ModelProviderIdentity.Claude, 2, "Beta"),
            Model(ModelProviderIdentity.Claude, 3, "Earlier", releasedAt: release.AddDays(-1)),
            Model(ModelProviderIdentity.Claude, 4, "Zulu", releasedAt: release),
            Model(ModelProviderIdentity.Claude, 5, "Alpha"),
            Model(ModelProviderIdentity.Claude, 6, "Latest", releasedAt: release),
        ], null, null, null, null, new());

        group.Other.Select(row => row.Label).Should().Equal("Latest", "Zulu", "Earlier", "Alpha", "Beta", "Retiring");
    }

    [Fact]
    public void ProviderDeprecationNoticesShowAPlainRetirementDateToSightedAndScreenReaderUsers()
    {
        var model = Model(ModelProviderIdentity.Copilot, 1, "MAI Flash", "MAI Flash has a planned deprecation date of 2026-12-18.");

        var row = ChatModelPicker.ServiceGroup(ProviderService.Copilot, [model], null, null, null, null, new()).Other.Single();

        var expected = "Retiring on " + LocalTimeDisplay.FormatDate(new(2026, 12, 18), System.Globalization.CultureInfo.CurrentCulture) + ".";
        (row.Notice, row.AccessibleName).Should().Be((expected, "MAI Flash, " + expected));
    }

    [Fact]
    public void ChoosableRowsOfferDetailsAndScreenReadersHearTheirBadgesAndNotice()
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Claude, new("retired"));
        var groups = ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), null, pins, new());
        var claude = groups.Single(group => group.Service == ProviderService.Claude);

        (claude.Other[0].CanShowDetails, claude.Other[0].AccessibleName).Should().Be((true, "Sonnet 5.5, 3×, Starting model, Current"));
        claude.Other[1].AccessibleName.Should().Be("Opus 5");
        claude.Pinned[0].AccessibleName.Should().Be("retired, Unavailable, Claude no longer offers this model.");
        groups.Single(group => group.Service == ProviderService.Copilot).Other[0].AccessibleName.Should().Be("GPT Five, 0.33×, Retiring soon");
        claude.Defaults[0].AccessibleName.Should().Be("Starting model · Sonnet 5.5");
    }

    [Fact]
    public void GroupsEveryServiceWithAppDefaultsBadgesAndRecoveryForUnlistableServices()
    {
        var groups = ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), null, null, new());

        groups.Select(group => group.Title).Should().Equal("On-device (Ollama)", "GitHub Copilot · Online",
            "Claude · Online");
        groups[0].Status.Should().Be("On-device (Ollama) isn't available because Ollama isn't installed or couldn't be confirmed. "
            + "Open Settings, Readiness and choose Install from the on-device AI model's actions menu when offered. Review and confirm the installation separately.");
        groups[0].Rows.Should().ContainSingle().Which.Should().Match<ChatModelRow>(row =>
            row.Model == null && !row.Enabled && row.Label == "Starting model · unavailable: Ollama isn't installed or couldn't be confirmed");
        groups[1].Status.Should().BeNull();
        groups[1].Rows[0].Label.Should().Be("Starting model · unavailable: no model was saved for this provider");
        groups[1].Rows[1].Should().Match<ChatModelRow>(row => row.Label == "GPT Five" && row.Notice == "Retiring soon"
            && row.Badges == "0.33×" && !row.IsCurrent && row.Enabled);
        groups[2].Rows.Should().HaveCount(3);
        groups[2].Rows[0].Should().Match<ChatModelRow>(row => row.Label == "Starting model · Sonnet 5.5" && row.IsCurrent && row.Enabled);
        groups[2].Rows[1].Should().Match<ChatModelRow>(row => row.Badges == "3× · Starting model · Current" && row.IsCurrent);
        groups[2].Rows[2].Should().Match<ChatModelRow>(row => row.Badges == string.Empty && !row.IsCurrent);
    }

    [Fact]
    public void ExplicitChatChoicesMarkOnlyTheChosenModelAsCurrent()
    {
        var groups = ChatModelPicker.Build(Draft(new(model: new("model-2"), binding: Claude("model-2"))), null, null, new());

        groups[2].Rows[0].IsCurrent.Should().BeFalse();
        groups[2].Rows[1].Badges.Should().Be("3× · Starting model");
        groups[2].Rows[2].Badges.Should().Be("Current");
    }

    [Theory]
    [InlineData("opus", 1)]
    [InlineData("MODEL-1", 2)]
    [InlineData("gemini", 0)]
    public void SearchMatchesLabelsAndIdsAndOmitsDefaultRowsAndEmptyGroups(string query, int groupCount)
    {
        var groups = ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), " " + query + " ", null, new());

        groups.Should().HaveCount(groupCount);
        groups.SelectMany(group => group.Rows).Should().OnlyContain(row => row.Model != null);
    }

    [Fact]
    public void ChipLabelNamesServiceModelAndEffortOrTheUnavailableState()
    {
        ChatModelPicker.ChipLabel(null).Should().Be("Model");
        ChatModelPicker.ChipLabel(Draft(SessionProviderOverrides.Inherit)).Should().Be("Claude · Sonnet 5.5 · High");
        ChatModelPicker.ChipLabel(Draft(new(ProviderService.Local))).Should().Be("Model unavailable");
        ChatModelPicker.ChipLabel(Draft(SessionProviderOverrides.Inherit, held: true)).Should().Be("Model change held");
    }

    [Fact]
    public void MissingChoiceDoesNotClaimThatCurrentModelsAreUnavailable()
    {
        foreach (var service in new[] { ProviderService.Copilot, ProviderService.Unset })
        {
            var draft = Draft(new(service));

            ChatModelPicker.ChipLabel(draft).Should().Be("Choose a model");
            ModelSelectionText.ChatModel(draft).Should().Be("No model is selected for this session. "
                + "Choose one from the model picker. Choosing a model doesn't send a message.");
            ChatModelPicker.Build(draft, null, null, new()).SelectMany(group => group.Rows)
                .Should().Contain(row => row.Model != null && row.Enabled);
        }
    }

    [Fact]
    public void OnDeviceChipUsesTheShortServiceName()
    {
        var local = new ProviderProfileTuple(ProviderService.Local, new("account"), new(1), new("model-1"), new("high"), new("window"));
        var app = new ProviderProfilePreferences(ProviderService.Local, [local]);
        var observation = new ProviderCatalogueObservation(LocalProviderInstallation.Installed,
        [
            new(ProviderService.Local, ProviderCatalogueStatus.Current, new("account"), new(1), Now.AddMinutes(-1), Now.AddMinutes(1),
                [Model(ModelProviderIdentity.Ollama, 1, "Qwen")]),
            .. Observation().Catalogues.Where(catalogue => catalogue.Service != ProviderService.Local),
        ]);
        var draft = new SessionProviderDraft(new(new(new(Guid.NewGuid()), new(1), true), 0, SessionProviderOverrides.Inherit, false),
            app, observation, local, RequestOrigin.LocalUi, static () => true, 1, ProviderSelectionAvailability.Available, Now);

        ChatModelPicker.ChipLabel(draft).Should().Be("On-device · Qwen · High");
    }

    [Fact]
    public void ASavedOnDeviceStartingModelSaysWhyItCannotStartWhenOllamaIsMissing()
    {
        var local = new ProviderProfileTuple(ProviderService.Local, new("account"), new(1), new("model-1"), new("high"), new("window"));
        var app = new ProviderProfilePreferences(ProviderService.Local, [local]);
        var observation = Observation();
        var draft = new SessionProviderDraft(new(new(new(Guid.NewGuid()), new(1), true), 0, SessionProviderOverrides.Inherit, false),
            app, observation, null, RequestOrigin.LocalUi, static () => true, 1,
            SessionProviderOverrides.Inherit.Explain(app, observation, Now), Now);

        var group = ChatModelPicker.Build(draft, null, null, new()).Single(item => item.Service == ProviderService.Local);

        group.Defaults.Should().ContainSingle().Which.Should().Match<ChatModelRow>(row => !row.Enabled
            && row.Label == "Starting model · unavailable: Ollama isn't installed or couldn't be confirmed");
    }

    [Fact]
    public void OnDeviceMissingDefaultKeepsProviderIdentityAndUnavailableStateWithoutRepeatingThem()
    {
        var observation = new ProviderCatalogueObservation(LocalProviderInstallation.Installed,
        [
            new(ProviderService.Local, ProviderCatalogueStatus.Current, new("account"), new(1), Now.AddMinutes(-1), Now.AddMinutes(1),
                [Model(ModelProviderIdentity.Ollama, 1, "Qwen")]),
            .. Observation().Catalogues.Where(catalogue => catalogue.Service != ProviderService.Local),
        ]);
        var draft = new SessionProviderDraft(new(new(new(Guid.NewGuid()), new(1), true), 0, SessionProviderOverrides.Inherit, false),
            new(ProviderService.Local, []), observation, null, RequestOrigin.LocalUi, static () => true,
            1, ProviderSelectionAvailability.NoSavedChoice, Now);

        var local = ChatModelPicker.Build(draft, null, null, new()).Single(group => group.Service == ProviderService.Local);

        local.Title.Should().Be("On-device (Ollama)");
        local.Status.Should().BeNull();
        var appDefault = local.Defaults.Should().ContainSingle().Which;
        appDefault.Label.Should().Be("Starting model · unavailable: no model was saved for this provider");
        appDefault.AccessibleName.Should().Be(appDefault.Label);
        appDefault.Enabled.Should().BeFalse();
        local.Other.Should().ContainSingle().Which.Should().Match<ChatModelRow>(row => row.Label == "Qwen" && row.Enabled);
    }

    [Theory]
    [InlineData("off", "Off", "Thinking off")]
    [InlineData("default", "Model default", "Thinking: model default")]
    public void OnDeviceThinkingNamesTheSettingAndExplainsTheAppBoundedConversationSize(string id, string label, string chip)
    {
        var tuple = new ProviderProfileTuple(ProviderService.Local, new("account"), new(1),
            new("model-1"), new(id), new("bounded"));
        var model = new ProviderCatalogueModel(tuple.Model, "Qwen", ModelProviderSelection.OllamaCandidate,
            [new(tuple.Reasoning, label, false)], [new(tuple.Context, "Host bounded", true)],
            TestModelBindings.For(tuple.Model.Value));
        var observation = new ProviderCatalogueObservation(LocalProviderInstallation.Installed,
        [
            new(ProviderService.Local, ProviderCatalogueStatus.Current, tuple.Account, new(1),
                Now.AddMinutes(-1), Now.AddMinutes(1), [model]),
            .. Observation().Catalogues.Where(catalogue => catalogue.Service != ProviderService.Local),
        ]);
        var desired = new SessionProviderOverrides(ProviderService.Local, tuple.Model, tuple.Reasoning, tuple.Context, tuple);
        var draft = new SessionProviderDraft(new(new(new(Guid.NewGuid()), new(1), true), 1, desired, false),
            new(ProviderService.Local, []), observation, tuple, RequestOrigin.LocalUi, static () => true,
            1, ProviderSelectionAvailability.Available, Now);

        ChatModelPicker.ChipLabel(draft).Should().Be("On-device · Qwen · " + chip);
        ModelSelectionText.ChatModel(draft).Should().Be("This session uses On-device (Ollama) Qwen "
            + "with thinking level " + label + " and conversation size limited by the app, set for this session.");
    }

    [Fact]
    public void PinnedModelsComeFirstInPinOrderAndUnofferedPinsStayVisibleAsUnavailable()
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Claude, new("model-2")).Pin(ProviderService.Claude, new("retired"))
            .Pin(ProviderService.Claude, new("model-1")).Pin(ProviderService.Codex, new("codex-1"));
        var sections = new ModelPickerSections();

        var groups = ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), null, pins, sections);

        var claude = groups.Single(group => group.Service == ProviderService.Claude);
        claude.Defaults.Should().ContainSingle().Which.Label.Should().Be("Starting model · Sonnet 5.5");
        claude.Pinned.Select(row => row.Label).Should().Equal("Opus 5", "retired", "Sonnet 5.5");
        claude.Pinned.Should().OnlyContain(row => row.IsPinned && row.CanPin);
        claude.Pinned[1].Should().Match<ChatModelRow>(row => row.Model == null && !row.Enabled && row.Badges == "Unavailable"
            && row.Notice == "Claude no longer offers this model." && row.PinTarget == new ProviderChoiceId("retired")
            && row.PinLabel == "Unpin retired");
        claude.Pinned[2].Badges.Should().Be("3× · Starting model · Current");
        claude.Other.Should().BeEmpty();
        (claude.HasPinned, claude.CollapsibleOther, claude.PlainOther).Should().Be((true, false, true));
        groups.Should().NotContain(group => group.Service == ProviderService.Codex);
        pins.For(ProviderService.Codex).Should().ContainSingle("hiding a retired service doesn't delete saved pins");
        var copilot = groups.Single(group => group.Service == ProviderService.Copilot);
        copilot.Other.Should().ContainSingle().Which.Should().Match<ChatModelRow>(row => !row.IsPinned && row.CanPin
            && row.PinLabel == "Pin GPT Five" && row.PinTarget == new ProviderChoiceId("model-1"));
        copilot.HasPinned.Should().BeFalse();
        copilot.OtherTitle.Should().Be("Other models (1)");
    }

    [Fact]
    public void OtherSectionCollapsesBesidePinsAndKeepsItsOpenStateAcrossRebuilds()
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Claude, new("model-2"));
        var sections = new ModelPickerSections();
        var draft = Draft(SessionProviderOverrides.Inherit);

        var claude = ChatModelPicker.Build(draft, null, pins, sections).Single(group => group.Service == ProviderService.Claude);
        (claude.CollapsibleOther, claude.PlainOther, claude.OtherExpanded, claude.OtherTitle).Should().Be((true, false, false, "Other models (1)"));
        claude.OtherExpanded = true;
        ChatModelPicker.Build(draft, null, pins, sections).Single(group => group.Service == ProviderService.Claude).OtherExpanded.Should().BeTrue();
        claude.OtherExpanded = false;
        ChatModelPicker.Build(draft, null, pins, sections).Single(group => group.Service == ProviderService.Claude).OtherExpanded.Should().BeFalse();

        var searched = ChatModelPicker.Build(draft, "o", pins, sections).Single(group => group.Service == ProviderService.Claude);
        (searched.CollapsibleOther, searched.PlainOther).Should().Be((false, true));
        searched.Rows.Select(row => row.Label).Should().Equal("Opus 5", "Sonnet 5.5");
    }

    [Theory]
    [InlineData("retired", 1)]
    [InlineData("opus", 1)]
    [InlineData("nothing", 0)]
    public void SearchFiltersPinnedRowsIncludingUnofferedPinsByTheirIds(string query, int pinned)
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Claude, new("model-2")).Pin(ProviderService.Claude, new("retired"));

        var claude = ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), query, pins, new())
            .SingleOrDefault(group => group.Service == ProviderService.Claude);

        (claude?.Pinned.Count ?? 0).Should().Be(pinned);
    }

    [Fact]
    public void SettingsServiceGroupMarksTheSavedDefaultAndDraftSelectionWithoutDefaultRows()
    {
        var models = Observation().For(ProviderService.Claude).Models;
        var pins = PinnedModels.Empty.Pin(ProviderService.Claude, new("model-2"));

        var group = ChatModelPicker.ServiceGroup(ProviderService.Claude, models, new("model-1"), new("model-2"), null, pins, new());

        group.Title.Should().Be("Claude");
        group.Status.Should().BeNull();
        group.Defaults.Should().BeEmpty();
        group.Pinned.Should().ContainSingle().Which.Should().Match<ChatModelRow>(row => row.Badges == "Selected" && row.IsCurrent);
        group.Other.Should().ContainSingle().Which.Badges.Should().Be("3× · Saved default");
        var empty = ChatModelPicker.ServiceGroup(ProviderService.Claude, [], null, null, " ", pins, new());
        empty.Pinned.Should().ContainSingle().Which.Notice.Should().Be("Claude's model list isn't available right now.");
        ChatModelPicker.ServiceGroup(ProviderService.Claude, models, null, null, null, null, new()).Rows
            .Should().OnlyContain(row => !row.CanPin && !row.IsPinned);
    }
}
