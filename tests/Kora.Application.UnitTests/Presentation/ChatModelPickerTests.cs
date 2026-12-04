using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Presentation;

public sealed class ChatModelPickerTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    private static ProviderCatalogueModel Model(ModelProviderIdentity provider, int index, string label, string? notice = null,
        decimal? cost = null) => new(new("model-" + index), label, new(provider, new(new Guid(index + 1, 0, 0, new byte[8])), new(1)),
        [new(new("high"), "High", false)], [new(new("window"), "200K", false, 200000)], notice, cost);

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

    private static SessionProviderDraft Draft(SessionProviderOverrides desired, bool held = false)
    {
        var app = new ProviderProfilePreferences(ProviderService.Claude, [Claude("model-1")]);
        var observation = Observation();
        var availability = desired.Explain(app, observation, Now);
        return new(new(new(new(Guid.NewGuid()), new(1), true), 0, desired, held), app, observation,
            availability == ProviderSelectionAvailability.Available ? desired.ResolveDesired(app) : null,
            RequestOrigin.LocalUi, static () => true, 1, availability, Now);
    }

    [Fact]
    public void GroupsEveryServiceWithAppDefaultsBadgesAndRecoveryForUnlistableServices()
    {
        var groups = ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), null);

        groups.Select(group => group.Title).Should().Equal("On-device (Ollama) · On this device", "GitHub Copilot · Online",
            "Claude · Online", "Codex · Online");
        groups[0].Status.Should().Be("On-device (Ollama) isn't available because Ollama isn't installed or couldn't be confirmed. "
            + "Install Ollama, then review on-device setup in Settings, Providers.");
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
        var groups = ChatModelPicker.Build(Draft(new(model: new("model-2"), binding: Claude("model-2"))), null);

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
        var groups = ChatModelPicker.Build(Draft(SessionProviderOverrides.Inherit), " " + query + " ");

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
}
