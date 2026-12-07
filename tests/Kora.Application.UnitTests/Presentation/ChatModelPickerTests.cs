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

    private static ProviderCatalogueModel Model(ModelProviderIdentity provider, int index, string label, string? notice = null,
        decimal? cost = null) => new(new("model-" + index), label, new(provider, new(new Guid(index + 1, 0, 0, new byte[8])), new(1)),
        [new(new("high"), "High", false)], [new(new("window"), "200K", false, 200000)],
        TestModelBindings.For("model-" + index), notice, cost);

    private static ProviderCatalogueObservation Observation() => new(LocalProviderInstallation.Missing,
    [
        new(ProviderService.Local, ProviderCatalogueStatus.Unavailable, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []),
        new(ProviderService.Copilot, ProviderCatalogueStatus.Current, new("account"), new(1), Now.AddMinutes(-1), Now.AddMinutes(1),
            [Model(ModelProviderIdentity.Copilot, 1, "GPT Five", "Retiring soon", 0.33m)]),
        new(ProviderService.Claude, ProviderCatalogueStatus.Current, new("account"), new(1), Now.AddMinutes(-1), Now.AddMinutes(1),
            [Model(ModelProviderIdentity.Claude, 1, "Sonnet 5.5", cost: 3m), Model(ModelProviderIdentity.Claude, 2, "Opus 5")]),
        new(ProviderService.Codex, ProviderCatalogueStatus.Unavailable, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []),
    ]);

    private static ProviderProfileTuple Claude(string model) =>
        new(ProviderService.Claude, new("account"), new(1), new(model), new("high"), new("window"));

    private static SessionProviderDraft Draft(SessionProviderOverrides desired, bool held = false, bool onDeviceOnly = false)
    {
        var app = new ProviderProfilePreferences(ProviderService.Claude, [Claude("model-1")]);
        var observation = Observation();
        // Mirrors inspection: an online effective service in an on-device-only chat is unavailable for that reason.
        var availability = onDeviceOnly ? ProviderSelectionAvailability.OnDeviceOnly : desired.Explain(app, observation, Now);
        return new(new(new(new(Guid.NewGuid()), new(1), true), 0, desired, held), app, observation,
            availability == ProviderSelectionAvailability.Available ? desired.ResolveDesired(app) : null,
            RequestOrigin.LocalUi, static () => true, 1, availability, Now, onDeviceOnly);
    }

    [Fact]
    public void AnOnDeviceOnlyChatKeepsOnlineModelsVisibleButDisabledWithTheReason()
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Claude, new("model-2"));
        var draft = Draft(SessionProviderOverrides.Inherit, onDeviceOnly: true);

        var groups = ChatModelPicker.Build(draft, null, pins, new());

        const string Mode = " To use online services, change the AI service mode at the top of Settings, Providers, then start a new session.";
        groups[0].Status.Should().StartWith("On-device (Ollama) isn't available because Ollama isn't installed");
        // A listable service names only the chat's restriction; a service with its own problem names that first, so the
        // advice is neither circular nor hides a missing sign-in.
        groups.Skip(1).Select(group => group.Status).Should().Equal(
            "GitHub Copilot can't be used in this session because it uses on-device models only." + Mode,
            "Claude can't be used in this session because it uses on-device models only." + Mode,
            "Codex isn't available because Codex isn't available to me yet. Choose another service. This session also uses on-device models only." + Mode);
        groups.Select(group => group.Status).Should().NotContain(status => status!.Contains("use on-device for this session", StringComparison.Ordinal));
        groups.Skip(1).SelectMany(group => group.Defaults).Should().OnlyContain(row => !row.Enabled
            && row.Label == "App default · unavailable: this session uses on-device models only"
            && row.AccessibleName == row.Label && !row.CanShowDetails);
        var claude = groups.Single(group => group.Service == ProviderService.Claude);
        claude.Pinned.Should().ContainSingle().Which.Should().Match<ChatModelRow>(row => row.Label == "Opus 5" && !row.Enabled
            && row.CanPin && row.Badges == "Unavailable" && !row.CanShowDetails
            && row.AccessibleName == "Opus 5, Unavailable, this session uses on-device models only");
        claude.Other.Should().ContainSingle().Which.Badges.Should().Be("3× · App default · Unavailable");
        groups.SelectMany(group => group.Rows).Should().OnlyContain(row => !row.IsCurrent);
        ChatModelPicker.ChipLabel(draft).Should().Be("Model unavailable");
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

        (claude.Other[0].CanShowDetails, claude.Other[0].AccessibleName).Should().Be((true, "Sonnet 5.5, 3×, App default, Current"));
        claude.Other[1].AccessibleName.Should().Be("Opus 5");
        claude.Pinned[0].AccessibleName.Should().Be("retired, Unavailable, Claude no longer offers this model.");
        groups.Single(group => group.Service == ProviderService.Copilot).Other[0].AccessibleName.Should().Be("GPT Five, 0.33×, Retiring soon");
        claude.Defaults[0].AccessibleName.Should().Be("App default · Sonnet 5.5");
    }

    [Fact]
    public void GroupsEveryServiceWithAppDefaultsBadgesAndRecoveryForUnlistableServices()
    {
        var groups = ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), null, null, new());

        groups.Select(group => group.Title).Should().Equal("On-device (Ollama) · On this device", "GitHub Copilot · Online",
            "Claude · Online", "Codex · Online");
        groups[0].Status.Should().Be("On-device (Ollama) isn't available because Ollama isn't installed or couldn't be confirmed. "
            + "Open Settings, Readiness and choose Install from the on-device AI model's actions menu when offered. Review and confirm the installation separately.");
        groups[0].Rows.Should().ContainSingle().Which.Should().Match<ChatModelRow>(row =>
            row.Model == null && !row.Enabled && row.Label == "App default · unavailable: Ollama isn't installed or couldn't be confirmed");
        groups[1].Status.Should().BeNull();
        groups[1].Rows[0].Label.Should().Be("App default · unavailable: no default GitHub Copilot model is saved");
        groups[1].Rows[1].Should().Match<ChatModelRow>(row => row.Label == "GPT Five" && row.Notice == "Retiring soon"
            && row.Badges == "0.33×" && !row.IsCurrent && row.Enabled);
        groups[2].Rows.Should().HaveCount(3);
        groups[2].Rows[0].Should().Match<ChatModelRow>(row => row.Label == "App default · Sonnet 5.5" && row.IsCurrent && row.Enabled);
        groups[2].Rows[1].Should().Match<ChatModelRow>(row => row.Badges == "3× · App default · Current" && row.IsCurrent);
        groups[2].Rows[2].Should().Match<ChatModelRow>(row => row.Badges == string.Empty && !row.IsCurrent);
    }

    [Fact]
    public void ExplicitChatChoicesMarkOnlyTheChosenModelAsCurrent()
    {
        var groups = ChatModelPicker.Build(Draft(new(model: new("model-2"), binding: Claude("model-2"))), null, null, new());

        groups[2].Rows[0].IsCurrent.Should().BeFalse();
        groups[2].Rows[1].Badges.Should().Be("3× · App default");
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
    public void PinnedModelsComeFirstInPinOrderAndUnofferedPinsStayVisibleAsUnavailable()
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Claude, new("model-2")).Pin(ProviderService.Claude, new("retired"))
            .Pin(ProviderService.Claude, new("model-1")).Pin(ProviderService.Codex, new("codex-1"));
        var sections = new ModelPickerSections();

        var groups = ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), null, pins, sections);

        var claude = groups.Single(group => group.Service == ProviderService.Claude);
        claude.Defaults.Should().ContainSingle().Which.Label.Should().Be("App default · Sonnet 5.5");
        claude.Pinned.Select(row => row.Label).Should().Equal("Opus 5", "retired", "Sonnet 5.5");
        claude.Pinned.Should().OnlyContain(row => row.IsPinned && row.CanPin);
        claude.Pinned[1].Should().Match<ChatModelRow>(row => row.Model == null && !row.Enabled && row.Badges == "Unavailable"
            && row.Notice == "Claude no longer offers this model." && row.PinTarget == new ProviderChoiceId("retired")
            && row.PinLabel == "Unpin retired");
        claude.Pinned[2].Badges.Should().Be("3× · App default · Current");
        claude.Other.Should().BeEmpty();
        (claude.HasPinned, claude.CollapsibleOther, claude.PlainOther).Should().Be((true, false, true));
        var codex = groups.Single(group => group.Service == ProviderService.Codex);
        codex.Pinned.Should().ContainSingle().Which.Notice.Should().Be("Codex's model list isn't available right now.");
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
