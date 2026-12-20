using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Testing;

namespace Kora.Application.UnitTests.Presentation;

public sealed class ModelSelectionTextTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    private static ProviderCatalogueModel Model(ModelProviderIdentity provider, int index, string? label = null) =>
        new(new("model-" + index), label ?? "Model " + index, new(provider, new(new Guid(index + 1, 0, 0, new byte[8])), new(1)),
            [new(new("effort"), "Effort", false)], [new(new("window"), "Window", false, 4096)],
            TestModelBindings.For("model-" + index));

    private static ProviderCapabilityCatalogue Current(ProviderService service, ModelProviderIdentity provider, int count) =>
        new(service, ProviderCatalogueStatus.Current, new("account"), new(1), Now.AddMinutes(-1), Now.AddMinutes(1),
            Enumerable.Range(1, count).Select(index => Model(provider, index)).ToArray());

    private static ProviderCatalogueObservation Observation(int localModels = 7, int claudeModels = 1) => new(LocalProviderInstallation.Installed,
    [
        Current(ProviderService.Local, ModelProviderIdentity.Ollama, localModels),
        new(ProviderService.Copilot, ProviderCatalogueStatus.AuthenticationRequired, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []),
        Current(ProviderService.Claude, ModelProviderIdentity.Claude, claudeModels),
        new(ProviderService.Codex, ProviderCatalogueStatus.Unavailable, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []),
    ]);

    private static ProviderProfileTuple ClaudeTuple(string model = "model-1") =>
        new(ProviderService.Claude, new("account"), new(1), new(model), new("effort"), new("window"));

    private static ProviderSelectionSnapshot Snapshot(int localModels = 7, int claudeModels = 1, string claudeModel = "model-1") =>
        new(new(ProviderService.Claude, [ClaudeTuple(claudeModel)]), Observation(localModels, claudeModels), Now);

    private static SessionProviderDraft Draft(SessionProviderOverrides desired, bool held = false)
    {
        var app = new ProviderProfilePreferences(ProviderService.Claude, [ClaudeTuple()]);
        var observation = Observation();
        var availability = desired.Explain(app, observation, Now);
        return new(new(new(new(Guid.NewGuid()), new(1), true), 0, desired, held), app, observation,
            availability == ProviderSelectionAvailability.Available ? desired.ResolveDesired(app) : null,
            RequestOrigin.LocalUi, static () => true, 1, availability, Now);
    }

    [Fact]
    public void ChatRecoveryDistinguishesProviderSetupFromChatOnlyChoices()
    {
        const string choose = "Choose an available model in this chat's model picker.";
        ModelSelectionText.ChatRecovery(ProviderService.Local, ProviderSelectionAvailability.ServiceUnavailable)
            .Should().Be(ModelSelectionText.OnDeviceModelRecovery + " " + choose);
        ModelSelectionText.ChatRecovery(ProviderService.Claude, ProviderSelectionAvailability.ServiceUnavailable)
            .Should().Be(choose);
        ModelSelectionText.ChatRecovery(ProviderService.Claude, ProviderSelectionAvailability.OnDeviceOnly)
            .Should().Be(ModelSelectionText.OnDeviceOnlyRecovery);
        ModelSelectionText.ChatRecovery(ProviderService.Local, ProviderSelectionAvailability.LocalNotInstalled)
            .Should().Contain("Install").And.EndWith(choose);
        ModelSelectionText.ChatRecovery(ProviderService.Copilot, ProviderSelectionAvailability.CatalogueExpired)
            .Should().Contain("Refresh").And.EndWith(choose);
        ModelSelectionText.ChatRecovery(ProviderService.Copilot, ProviderSelectionAvailability.SignInRequired)
            .Should().Contain("Sign in").And.EndWith(choose);
    }

    [Fact]
    public void ServicesSummaryCountsListableModelsAndExplainsTheRest()
    {
        var text = ModelSelectionText.Services(Snapshot());

        text.Should().Be("AI services. On-device (Ollama): 7 models. GitHub Copilot: you need to sign in to GitHub Copilot. "
            + "Claude: 1 model. Default service: Claude.");
    }

    [Fact]
    public void SpokenListsTellAnOnDeviceOnlyChatThatItCantUseOnlineModels()
    {
        ModelSelectionText.Services(Snapshot(), onDeviceOnlyChat: true)
            .Should().EndWith("Default service: Claude. This session uses on-device models only, so it can't use online services.");
        ModelSelectionText.Models(Snapshot(), ProviderService.Claude, 0, null, onDeviceOnlyChat: true)
            .Should().Be(("Claude models: Model 1. This session uses on-device models only, so it can't use these.", null));
        ModelSelectionText.Models(Snapshot(), ProviderService.Local, 6, null, onDeviceOnlyChat: true)
            .Should().Be(("More On-device (Ollama) models: Model 7.", null));
    }

    [Fact]
    public void ModelListsArePagedWithoutSpeakingIdentifiers()
    {
        var snapshot = Snapshot();

        ModelSelectionText.Models(snapshot, ProviderService.Local, 0, null).Should().Be(("On-device (Ollama) models: Model 1, Model 2, Model 3, "
            + "Model 4, Model 5, Model 6. And 1 more; say 'more on-device models'.", 6));
        ModelSelectionText.Models(snapshot, ProviderService.Local, 6, null).Should().Be(("More On-device (Ollama) models: Model 7.", null));
        ModelSelectionText.Models(snapshot, ProviderService.Local, 7, null).Should().Be(("No more On-device (Ollama) models.", null));
        ModelSelectionText.Models(Snapshot(claudeModels: 0), ProviderService.Claude, 0, null).Should().Be(("Claude currently offers no models.", null));
        ModelSelectionText.Models(snapshot, ProviderService.Copilot, 0, null).Text
            .Should().Be("GitHub Copilot's model list isn't available because you need to sign in to GitHub Copilot. Sign in under Settings, Models, GitHub Copilot.");
        snapshot.Models(ProviderService.Unset).Should().BeEmpty();
    }

    [Fact]
    public void SpokenListsPutPinnedModelsFirstInPinOrderAndSkipUnofferedPins()
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Local, new("model-7")).Pin(ProviderService.Local, new("retired"))
            .Pin(ProviderService.Local, new("model-3"));

        ModelSelectionText.Models(Snapshot(), ProviderService.Local, 0, pins).Text.Should().Be("On-device (Ollama) models: Model 7, Model 3, "
            + "Model 1, Model 2, Model 4, Model 5. And 1 more; say 'more on-device models'.");
        ModelSelectionText.Models(Snapshot(), ProviderService.Local, 6, pins).Text.Should().Be("More On-device (Ollama) models: Model 6.");
    }

    [Theory]
    [InlineData(PinnedModelChange.Pinned, "Pinned Sonnet for Claude.")]
    [InlineData(PinnedModelChange.Unpinned, "Unpinned Sonnet.")]
    [InlineData(PinnedModelChange.AlreadyPinned, "Sonnet is already pinned.")]
    [InlineData(PinnedModelChange.NotPinned, "Sonnet isn't pinned.")]
    [InlineData(PinnedModelChange.Full, "Claude already has 16 pinned models. Unpin one first. Nothing was pinned.")]
    [InlineData(PinnedModelChange.Unreadable, PinnedModelService.UnreadableText)]
    [InlineData(PinnedModelChange.NotSaved, "Pinned models couldn't be saved. Nothing was changed.")]
    public void PinOutcomesAreAcknowledgedPlainly(PinnedModelChange outcome, string text)
    {
        ModelSelectionText.PinOutcome(outcome, "Sonnet", ProviderService.Claude).Should().Be(text);
        FluentActions.Invoking(() => ModelSelectionText.PinOutcome((PinnedModelChange)99, "Sonnet", ProviderService.Claude))
            .Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void DefaultModelNamesTheResolvedChoiceOrItsRecovery()
    {
        ModelSelectionText.DefaultModel(Snapshot(), ProviderService.Claude).Should().Be("Your default Claude model is Model 1 with thinking level Effort and conversation size Window.");
        ModelSelectionText.DefaultModel(Snapshot(claudeModel: "retired"), ProviderService.Claude).Should().Be(
            "Your default Claude model isn't available because Claude no longer offers that model. "
            + "Choose a Claude model in Settings, Models. Say 'what Claude models are available' to hear them.");
    }

    [Fact]
    public void ChatModelDistinguishesInheritedExplicitUnavailableAndHeldPolicy()
    {
        ModelSelectionText.ChatModel(Draft(SessionProviderOverrides.Inherit))
            .Should().Be("This session uses Claude Model 1 with thinking level Effort and conversation size Window, saved for this chat.");
        ModelSelectionText.ChatModel(Draft(new(ProviderService.Claude)))
            .Should().Be("This session uses Claude Model 1 with thinking level Effort and conversation size Window, set for this session.");
        ModelSelectionText.ChatModel(Draft(new(model: new("model-1"), binding: ClaudeTuple())))
            .Should().EndWith(", set for this session.");
        ModelSelectionText.ChatModel(Draft(new(ProviderService.Copilot))).Should().Be(
            "This session's model isn't available because you need to sign in to GitHub Copilot. Sign in under Settings, Models, GitHub Copilot. Choose an available model in this chat's model picker.");
        ModelSelectionText.ChatModel(Draft(SessionProviderOverrides.Inherit, held: true)).Should()
            .StartWith("This session's last model change could not be confirmed")
            .And.Contain("Inspect its saved choice in Sessions").And.Contain("Nothing was retried");
    }

    [Theory]
    [InlineData(ProviderSelectionAvailability.Available, "it is available", "")]
    [InlineData(ProviderSelectionAvailability.ServiceUnset, "no AI service is selected", "Choose a service in Settings, Models.")]
    [InlineData(ProviderSelectionAvailability.NoSavedChoice, "no default Claude model is saved", "Choose a Claude model")]
    [InlineData(ProviderSelectionAvailability.SessionChoiceConflict, "don't match its service", "app defaults for this session")]
    [InlineData(ProviderSelectionAvailability.LocalNotInstalled, "Ollama isn't installed", "Install from the on-device AI model's actions menu when offered")]
    [InlineData(ProviderSelectionAvailability.ServiceUnavailable, "Claude isn't available to me yet", "Choose another service.")]
    [InlineData(ProviderSelectionAvailability.SignInRequired, "sign in to Claude", "Sign in under")]
    [InlineData(ProviderSelectionAvailability.CatalogueExpired, "Claude's model list is out of date", "Refresh Claude")]
    [InlineData(ProviderSelectionAvailability.AccountChanged, "your Claude account changed", "Choose a Claude model")]
    [InlineData(ProviderSelectionAvailability.ModelNotOffered, "no longer offers that model", "Choose a Claude model")]
    [InlineData(ProviderSelectionAvailability.OptionNotOffered, "saved effort or context size", "Choose a Claude model")]
    [InlineData(ProviderSelectionAvailability.CatalogueChanged, "model list changed since it was chosen", "Choose a Claude model")]
    [InlineData(ProviderSelectionAvailability.ModelChanged, "Claude changed that model's options or limits since it was chosen", "Choose a Claude model")]
    [InlineData(ProviderSelectionAvailability.OnDeviceOnly, "this session uses on-device models only", "Choose an on-device model instead. Choose an online model in this chat's model picker")]
    public void EveryReasonHasAnExplanationAndRecovery(ProviderSelectionAvailability availability, string reason, string recovery)
    {
        ModelSelectionText.Reason(ProviderService.Claude, availability).Should().Contain(reason);
        var text = ModelSelectionText.Recovery(ProviderService.Claude, availability);
        if (recovery.Length == 0) { text.Should().BeEmpty(); }
        else { text.Should().Contain(recovery); }
    }

    [Fact]
    public void AnOnlineServiceInAnOnDeviceChatNamesItsOwnProblemBeforeTheChatsRestriction()
    {
        ModelSelectionText.OnlineServiceInOnDeviceChat(ProviderService.Claude, ProviderSelectionAvailability.SignInRequired).Should().Be(
            "Claude isn't available because you need to sign in to Claude. Sign in under Settings, Models, Claude. "
            + "This session also uses on-device models only. Choose an online model in this chat's model picker. Independent host restrictions still apply.");
        ModelSelectionText.OnlineServiceInOnDeviceChat(ProviderService.Copilot, ProviderSelectionAvailability.NoSavedChoice).Should().Be(
            "GitHub Copilot can't be used in this session because it uses on-device models only. Choose an online model in this chat's model picker. Independent host restrictions still apply.");
        ModelSelectionText.OnlineServiceInOnDeviceChat(ProviderService.Claude, ProviderSelectionAvailability.ServiceUnavailable, "You're not signed in.").Should().Be(
            "You're not signed in. This session also uses on-device models only. Choose an on-device model.");
    }

    [Theory]
    [InlineData("MAI-Code-1.1-Flash has a planned deprecation date of 2026-12-18.", "Retiring on 18 December 2026.")]
    [InlineData("Data may be retained. GPT 5.1 has a planned deprecation date of 2026-12-18. Try GPT 6.",
        "Data may be retained. Retiring on 18 December 2026. Try GPT 6.")]
    [InlineData("Model X has a planned deprecation date of 2026-13-40.", "Model X has a planned deprecation date of 2026-13-40.")]
    [InlineData("Preview model; behaviour may change.", "Preview model; behaviour may change.")]
    public void PlannedDeprecationNoticesBecomeAPlainLocalRetirementDate(string notice, string expected)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo("en-GB");

        ModelSelectionText.Notice(notice, culture).Should().Be(expected.Replace("18 December 2026",
            LocalTimeDisplay.FormatDate(new(2026, 12, 18), culture), StringComparison.Ordinal));
        ModelSelectionText.Notice(null, culture).Should().BeNull();
    }

    [Fact]
    public void OnDeviceUnavailabilityNamesOllamaAndReadinessAndUnknownValuesFail()
    {
        ModelSelectionText.Reason(ProviderService.Local, ProviderSelectionAvailability.ServiceUnavailable).Should().Be("no on-device model is ready");
        ModelSelectionText.Recovery(ProviderService.Local, ProviderSelectionAvailability.ServiceUnavailable).Should().Be(
            "Make sure Ollama is running and has at least one model downloaded. To install one, use Readiness in Settings.");
        ModelSelectionText.Reason(ProviderService.Unset, ProviderSelectionAvailability.ServiceUnset).Should().Be("no AI service is selected");
        ModelSelectionText.Recovery(ProviderService.Unset, ProviderSelectionAvailability.ServiceUnset).Should().StartWith("Choose a service");
        ModelSelectionText.SpokenService(ProviderService.Copilot).Should().Be("Copilot");
        ModelSelectionText.SpokenService(ProviderService.Codex).Should().Be("Codex");
        FluentActions.Invoking(() => ModelSelectionText.SpokenService(ProviderService.Unset)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => ModelSelectionText.Reason(ProviderService.Claude, (ProviderSelectionAvailability)99))
            .Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData(ProviderSelectionAvailability.Available, "")]
    [InlineData(ProviderSelectionAvailability.SignInRequired, "")]
    [InlineData(ProviderSelectionAvailability.NoSavedChoice, " No default model is saved for this service yet.")]
    [InlineData(ProviderSelectionAvailability.AccountChanged, " The saved model isn't available because your Claude account changed.")]
    [InlineData(ProviderSelectionAvailability.ModelNotOffered, " The saved model isn't available because Claude no longer offers that model.")]
    [InlineData(ProviderSelectionAvailability.OptionNotOffered, " The saved model isn't available because that model no longer")]
    [InlineData(ProviderSelectionAvailability.CatalogueChanged, " The saved model isn't available because Claude's model list changed")]
    [InlineData(ProviderSelectionAvailability.CatalogueExpired, " The saved model isn't available because Claude's model list is out of date.")]
    [InlineData(ProviderSelectionAvailability.ModelChanged, " The saved model isn't available because Claude changed that model's options or limits")]
    public void SavedChoiceAddsOnlyChoiceLevelProblems(ProviderSelectionAvailability? availability, string expected)
    {
        var text = ModelSelectionText.SavedChoice(ProviderService.Claude, availability);

        if (expected.Length == 0) { text.Should().BeEmpty(); }
        else { text.Should().StartWith(expected); }
    }

    [Theory]
    [InlineData(ProviderSelectionAvailability.Available, true, " The saved model's notice or cost changed since you chose it. It is still available; review it in the model list.")]
    [InlineData(ProviderSelectionAvailability.Available, false, "")]
    [InlineData(ProviderSelectionAvailability.ModelNotOffered, true, " The saved model isn't available because")]
    public void ChangedNoticeOnAnAvailableSavedChoiceIsNonBlocking(ProviderSelectionAvailability availability, bool changed, string expected)
    {
        var text = ModelSelectionText.SavedChoice(ProviderService.Claude, availability, changed);

        if (expected.Length == 0) { text.Should().BeEmpty(); }
        else { text.Should().StartWith(expected); }
    }

    [Fact]
    public void ChatTextAndChipShowAChangedNoticeOnlyForTheModelBoundChoice()
    {
        var app = new ProviderProfilePreferences(ProviderService.Claude, [ClaudeTuple()]);
        var chosen = ProviderProfileRules.Bind(ClaudeTuple(), Observation().For(ProviderService.Claude), Now)!;
        var noticed = new ProviderCatalogueObservation(LocalProviderInstallation.Installed,
        [
            Current(ProviderService.Local, ModelProviderIdentity.Ollama, 1),
            new(ProviderService.Copilot, ProviderCatalogueStatus.AuthenticationRequired, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []),
            new(ProviderService.Claude, ProviderCatalogueStatus.Current, new("account"), new(2), Now.AddMinutes(-1), Now.AddMinutes(1),
                [new(new("model-1"), "Model 1", new(ModelProviderIdentity.Claude, new(new Guid(2, 0, 0, new byte[8])), new(2)),
                    [new(new("effort"), "Effort", false)], [new(new("window"), "Window", false, 4096)], TestModelBindings.For("model-1"),
                    "Retiring soon", 3m)]),
            new(ProviderService.Codex, ProviderCatalogueStatus.Unavailable, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []),
        ]);
        SessionProviderDraft DraftFor(SessionProviderOverrides desired)
        {
            var availability = desired.Explain(app, noticed, Now);
            return new(new(new(new(Guid.NewGuid()), new(1), true), 0, desired, false), app, noticed,
                availability == ProviderSelectionAvailability.Available ? desired.ResolveDesired(app) : null,
                RequestOrigin.LocalUi, static () => true, 1, availability, Now);
        }
        var bound = DraftFor(new(ProviderService.Claude, chosen.Model, chosen.Reasoning, chosen.Context, chosen));

        ModelSelectionText.ChatModel(bound).Should().Be("This session uses Claude Model 1 with thinking level Effort and conversation size Window, set for this session. "
            + "This model's notice or cost changed since you chose it. It is still available; review it in the model list.");
        ChatModelPicker.ChipLabel(bound).Should().Be("Claude · Model 1 · Effort · Changed");
        // A schema-1 default resolves only under its own revision, and never claims a display change.
        DraftFor(SessionProviderOverrides.Inherit).Availability.Should().Be(ProviderSelectionAvailability.CatalogueChanged);
        ModelSelectionText.ChangedSinceChosen(DraftFor(SessionProviderOverrides.Inherit)).Should().BeFalse();
        ChatModelPicker.ChipLabel(Draft(SessionProviderOverrides.Inherit)).Should().Be("Claude · Model 1 · Effort");
    }
}
