using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Providers;
using Kora.Core.Voice;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static PinnedModelService Pins(PinnedModelPreferencesFake preferences) => new(preferences, NullLogger<PinnedModelService>.Instance);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PinPhrasesChangeOnlyTheDevicePinnedListWithoutConfirmation(bool voice)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.OnlyService = ProviderService.Claude;
        var preferences = new PinnedModelPreferencesFake();
        var pins = Pins(preferences);
        f.ViewModel.BindPinnedModels(pins);
        f.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        f.Voice.DefaultMicrophoneId = "voice-fixture";
        await f.ViewModel.InitializeAsync();
        async Task Say(string text)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + text, 1); }
            else { await f.RunAsync(text); }
        }

        await Say("pin advertised fake model");
        (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody).Should().Be(("Pinned models", "Pinned Advertised fake model for Claude."));
        preferences.Value!.For(ProviderService.Claude).Should().Equal(new ProviderChoiceId("exact-model"));
        await Say("pin advertised fake model");
        (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody).Should().Be(("Pinned models unchanged.", "Advertised fake model is already pinned."));
        await Say("unpin advertised fake model");
        f.ViewModel.ResponseBody.Should().Be("Unpinned Advertised fake model.");
        await Say("unpin advertised fake model");
        f.ViewModel.ResponseBody.Should().Be("No pinned model matches advertised fake model. Nothing was unpinned.");
        await Say("pin gemini");
        f.ViewModel.ResponseBody.Should().StartWith("No available service offers gemini.").And.EndWith("Nothing was pinned.");

        // A pin the catalogue no longer offers is still named by its exact ID and can be removed.
        pins.Pin(ProviderService.Copilot, new("retired-model"));
        await Say("unpin retired model");
        f.ViewModel.ResponseBody.Should().Be("Unpinned retired-model.");
        preferences.Value.For(ProviderService.Copilot).Should().BeEmpty();
        f.ProfilePreferences.Writes.Should().Be(0);
        f.ViewModel.CanChangeProviderProfile.Should().BeTrue();
    }

    [Fact]
    public async Task AmbiguousPinNamesAskForTheFullNameAndChangeNothing()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var preferences = new PinnedModelPreferencesFake();
        var pins = Pins(preferences);
        f.ViewModel.BindPinnedModels(pins);
        await f.ViewModel.InitializeAsync();

        await f.RunAsync("pin advertised fake model");
        f.ViewModel.ResponseBody.Should().Be("Several models match advertised fake model: Advertised fake model on On-device (Ollama), "
            + "Advertised fake model on GitHub Copilot, Advertised fake model on Claude, Advertised fake model on Codex. "
            + "Say the full name. Nothing was changed.");
        preferences.Saves.Should().Be(0);

        pins.Pin(ProviderService.Local, new("exact-model"));
        pins.Pin(ProviderService.Claude, new("exact-model"));
        await f.RunAsync("unpin exact model");
        f.ViewModel.ResponseBody.Should().StartWith("Several models match exact model: ");
        preferences.Saves.Should().Be(2);
    }

    [Fact]
    public async Task PinPhrasesFailClosedWhenPinsOrAdmissionAreUnavailable()
    {
        var unbound = new Fixture(enableProviderProfiles: true);
        await using var unboundAdmission = unbound.OutputAdmission;
        await unbound.ViewModel.InitializeAsync();
        await unbound.RunAsync("pin sonnet");
        (unbound.ViewModel.ResponseTitle, unbound.ViewModel.ResponseBody).Should().Be(("Pinned models unavailable.",
            "Pinned models aren't available in this host. Nothing was changed."));

        var noProfiles = new Fixture();
        await using var noProfilesAdmission = noProfiles.OutputAdmission;
        noProfiles.ViewModel.BindPinnedModels(Pins(new()));
        await noProfiles.ViewModel.InitializeAsync();
        await noProfiles.RunAsync("pin sonnet");
        noProfiles.ViewModel.Transcript.Should().Contain("Pinning a model needs original input");

        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var preferences = new PinnedModelPreferencesFake { LoadFailure = new InvalidDataException("Synthetic malformed pins") };
        f.ViewModel.BindPinnedModels(Pins(preferences));
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("unpin advertised fake model");
        f.ViewModel.ResponseBody.Should().Be(PinnedModelService.UnreadableText);
        f.ProfileCatalogue.OnlyService = ProviderService.Claude;
        await f.RunAsync("pin advertised fake model");
        (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody).Should().Be(("Pinned models unchanged.", PinnedModelService.UnreadableText));

        f.ProfileCatalogue.BeforeObservation = () => throw new HttpRequestException("Synthetic offline service");
        await f.RunAsync("pin advertised fake model");
        (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody).Should().Be(("Pinned models unchanged.",
            "The cause is unknown. No safe recovery is currently available from this message. Nothing was changed."));
        f.ViewModel.State.Should().Be(Kora.Core.AssistantState.Failure);
        f.ViewModel.ResponseBody.Should().NotContain("Synthetic offline service");
        f.ViewModel.CanChangeProviderProfile.Should().BeTrue();
        preferences.Saves.Should().Be(0);
    }

    [Fact]
    public async Task APinLosingAdmissionDuringDiscoveryIsNotSavedAndDisposalSuppressesLateWork()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.OnlyService = ProviderService.Claude;
        var preferences = new PinnedModelPreferencesFake();
        var pins = Pins(preferences);
        f.ViewModel.BindPinnedModels(pins);
        await f.ViewModel.InitializeAsync();
        f.Dispatcher.DeferPosts = true;
        pins.Pin(ProviderService.Claude, new("exact-model"));
        f.Dispatcher.DeferPosts = false;
        // Discovery completes, then its change notification disposes the host before the pin is saved.
        f.Dispatcher.BeforePost = f.ViewModel.Dispose;

        await f.ViewModel.ExecuteModelPinAsync(new(false, "advertised fake model"), Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand,
            TestContext.Current.CancellationToken);
        await f.ViewModel.ExecuteModelPinAsync(new(false, "advertised fake model"), Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand,
            TestContext.Current.CancellationToken);
        f.Dispatcher.FlushPosts();

        preferences.Saves.Should().Be(1);
        preferences.Value!.For(ProviderService.Claude).Should().Equal(new ProviderChoiceId("exact-model"));
    }

    [Fact]
    public async Task SpokenModelListsRestartWhenPinsChangeBetweenPages()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.LargeCatalogue = true;
        var pins = Pins(new());
        f.ViewModel.BindPinnedModels(pins);
        await f.ViewModel.InitializeAsync();

        await f.RunAsync("what Claude models are available");
        await f.RunAsync("more Claude models");
        f.ViewModel.ResponseBody.Should().StartWith("More Claude models: ");
        pins.Pin(ProviderService.Claude, new("exact-model5"));
        await f.RunAsync("more Claude models");
        f.ViewModel.ResponseBody.Should().StartWith("Claude models: ");
    }

    [Fact]
    public async Task SettingsPickerFillsTheUnsavedDraftAndPinsWithoutWritingAppDefaults()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.FieldCatalogue = true;
        f.ProfileCatalogue.OnlyService = ProviderService.Claude;
        f.ProfilePreferences.Value = new(ProviderService.Claude, [ProviderProfileFieldConfigurationTests.BaseTuple(ProviderService.Claude)]);
        f.ViewModel.ProviderModelGroups.Should().BeEmpty();
        var preferences = new PinnedModelPreferencesFake();
        f.ViewModel.BindPinnedModels(Pins(preferences));
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();

        var group = f.ViewModel.ProviderModelGroups.Should().ContainSingle().Subject;
        group.Other.Select(row => row.Model!.Id.Value).Should().Equal("exact-model", "compatible-model", "incompatible-model");
        group.Other[0].Badges.Should().Be("Saved default");
        f.ViewModel.SelectProviderModel(group.Other[1]);
        (f.ViewModel.SelectedProviderProfileModel?.Id.Value, f.ViewModel.SelectedProviderReasoning?.Id.Value,
            f.ViewModel.SelectedProviderContext?.Id.Value).Should().Be(("compatible-model", "managed-effort", "managed-window"));
        f.ViewModel.CanSaveProviderProfile.Should().BeTrue();
        f.ViewModel.ProviderModelGroups.Single().Other[1].Badges.Should().Be("Selected");
        f.ViewModel.SelectProviderModel(group.Other[2]);
        (f.ViewModel.SelectedProviderReasoning?.Id.Value, f.ViewModel.SelectedProviderContext?.Id.Value)
            .Should().Be(("other-effort", "other-window"));

        f.ViewModel.ToggleProviderModelPin(group.Other[2]);
        f.ViewModel.ProviderModelGroups.Single().Pinned.Should().ContainSingle().Which.Model!.Id.Value.Should().Be("incompatible-model");
        f.ViewModel.ProviderModelPinStatus.Should().BeNull();
        f.ViewModel.ProviderModelSearch = "compatible";
        f.ViewModel.ProviderModelGroups.Single().Rows.Select(row => row.Model!.Id.Value).Should().Equal("incompatible-model", "compatible-model");
        f.ViewModel.ProviderModelSearch = null!;
        f.ViewModel.ProviderModelSearch.Should().BeEmpty();
        // A service without current models or pins shows no empty heading; its status explains why.
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Copilot);
        f.ViewModel.ProviderModelGroups.Should().BeEmpty();
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ChoosingAModelInSettingsFillsInTheServiceDefaultsAndSavesTheWholeChoice()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.OnlyService = ProviderService.Copilot;
        f.ProfileCatalogue.Models = selection =>
        [
            new(new("sonnet"), "Claude Sonnet 5.5", selection,
                [new(new("default"), "Provider default (Medium)", false, ProviderDefault: true), new(new("low"), "Low", false),
                    new(new("high"), "High", false)],
                [new(new("default"), "Provider default", true, ProviderDefault: true)], Kora.Testing.TestModelBindings.For("sonnet")),
            new(new("gpt"), "GPT", selection with { Model = new(Guid.Parse("55555555-5555-5555-5555-555555555555")) },
                [new(new("default"), "Provider default (Low)", false, ProviderDefault: true), new(new("high"), "High", false)],
                [new(new("default"), "272K", false, 272_000, ProviderDefault: true), new(new("long_context"), "1M", false, 1_000_000)],
                Kora.Testing.TestModelBindings.For("gpt")),
        ];
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Copilot);
        f.ViewModel.ProviderSelectedServiceStatus.Should().StartWith("2 models available.");
        ChatModelRow Row(string id) => f.ViewModel.ProviderModelGroups.Single().Rows.Single(row => string.Equals(row.Model?.Id.Value, id, StringComparison.Ordinal));

        // The Settings row handler: fill in the choice, then save it when complete.
        f.ViewModel.SelectProviderModel(Row("sonnet"));
        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();

        var saved = f.ProfilePreferences.Value!.For(ProviderService.Copilot)!;
        (saved.Model.Value, saved.Reasoning.Value, saved.Context.Value).Should().Be(("sonnet", "default", "default"));
        (f.ViewModel.SelectedProviderProfileModel?.Label, f.ViewModel.SelectedProviderReasoning?.Label)
            .Should().Be(("Claude Sonnet 5.5", "Provider default (Medium)"), "the page shows the saved choice so another option can be chosen");
        f.ViewModel.ProviderProfileDraftStatus.Should().BeEmpty();
        Row("sonnet").Badges.Should().Be("Saved default");

        f.ViewModel.SelectedProviderReasoning = f.ViewModel.ProviderReasoningChoices.Single(option => string.Equals(option.Id.Value, "high", StringComparison.Ordinal));
        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Value.For(ProviderService.Copilot)!.Reasoning.Value.Should().Be("high");

        f.ViewModel.SelectProviderModel(Row("gpt"));
        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();
        saved = f.ProfilePreferences.Value.For(ProviderService.Copilot)!;
        (saved.Model.Value, saved.Reasoning.Value, saved.Context.Value).Should().Be(("gpt", "high", "default"),
            "a saved option still offered is kept and the rest take the service's default");
    }

    [Fact]
    public async Task SettingsPickerLeavesSeveralOptionsUnchosenForAServiceWithoutASavedDefault()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.FieldCatalogue = true;
        f.ProfilePreferences.Value = new(ProviderService.Claude, [ProviderProfileFieldConfigurationTests.BaseTuple(ProviderService.Claude)]);
        var pins = Pins(new() { LoadFailure = new InvalidDataException("Synthetic malformed pins") });
        f.ViewModel.BindPinnedModels(pins);
        f.ViewModel.PinnedModels.Should().BeSameAs(pins);
        f.ViewModel.ProviderModelPinStatus.Should().Be(PinnedModelService.UnreadableText);
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();

        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Copilot);
        var group = f.ViewModel.ProviderModelGroups.Single();
        group.Other.Should().OnlyContain(row => row.Badges.Length == 0 && !row.CanPin);
        f.ViewModel.SelectProviderModel(group.Other[0]);

        f.ViewModel.SelectedProviderProfileModel!.Id.Value.Should().Be("exact-model");
        f.ViewModel.SelectedProviderReasoning.Should().BeNull("these options have no provider default, so none is invented");
        f.ViewModel.SelectedProviderContext.Should().BeNull();
        f.ViewModel.CanSaveProviderProfile.Should().BeFalse();
        f.ViewModel.ProviderProfileDraftStatus.Should().Be(
            "Choose a thinking level and conversation size for Same inert label to make it your default model.");
        var changes = new List<string?>();
        f.ViewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        f.ViewModel.ProviderModelSearch = "exact";
        f.ViewModel.ProviderModelSearch = "exact";
        changes.Count(name => string.Equals(name, nameof(f.ViewModel.ProviderModelSearch), StringComparison.Ordinal)).Should().Be(1);
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task SettingsPickerIgnoresStaleOrUnavailableRowsAndOffersResetForUnreadablePins()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.FieldCatalogue = true;
        f.ProfilePreferences.Value = new(ProviderService.Claude, [ProviderProfileFieldConfigurationTests.BaseTuple(ProviderService.Claude)]);
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        var stale = f.ViewModel.ProviderModelGroups.Single().Other[1];
        f.ViewModel.ToggleProviderModelPin(stale);
        f.ViewModel.ResetPinnedModels();
        f.ViewModel.ProviderModelPinStatus.Should().BeNull();
        f.ViewModel.CanResetPinnedModels.Should().BeFalse();

        var preferences = new PinnedModelPreferencesFake();
        f.ViewModel.BindPinnedModels(Pins(preferences));
        f.ViewModel.BindPinnedModels(Pins(preferences));
        f.ViewModel.ToggleProviderModelPin(new ChatModelRow(ProviderService.Claude, null, "App default", null, string.Empty, false, true));
        f.ViewModel.SelectProviderModel(new ChatModelRow(ProviderService.Claude, null, "retired", null, "Unavailable", false, false, true, new("retired"), true));
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.ViewModel.SelectProviderModel(stale);
        f.ViewModel.SelectedProviderProfileModel!.Id.Value.Should().Be("exact-model", "a stale row is ignored and the saved choice stays shown");
        preferences.Saves.Should().Be(0);

        preferences.SaveFailure = new IOException("Synthetic locked file");
        f.ViewModel.ToggleProviderModelPin(f.ViewModel.ProviderModelGroups.Single().Other[0]);
        f.ViewModel.ProviderModelPinStatus.Should().Be("Pinned models couldn't be saved. Nothing was changed.");
        preferences.SaveFailure = null;
        preferences.LoadFailure = new InvalidDataException("Synthetic malformed pins");
        f.ViewModel.ToggleProviderModelPin(f.ViewModel.ProviderModelGroups.Single().Other[0]);
        f.ViewModel.ProviderModelPinStatus.Should().Be(PinnedModelService.UnreadableText);
        f.ViewModel.CanResetPinnedModels.Should().BeTrue();
        f.ViewModel.ProviderModelGroups.Single().Rows.Should().OnlyContain(row => !row.CanPin);
        preferences.ResetFailure = new IOException("Synthetic locked file");
        f.ViewModel.ResetPinnedModels();
        f.ViewModel.ProviderModelPinStatus.Should().Be("Pinned models couldn't be reset. Nothing was changed.");
        preferences.ResetFailure = null;
        preferences.LoadFailure = null;
        await f.ViewModel.ResetPinnedModelsCommand.ExecuteAsync();
        f.ViewModel.ProviderModelPinStatus.Should().BeNull();
        f.ViewModel.CanResetPinnedModels.Should().BeFalse();

        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Unset);
        f.ViewModel.ProviderModelGroups.Should().BeEmpty();
        f.ViewModel.Dispose();
        f.ViewModel.SelectProviderModel(stale);
        f.ViewModel.SelectedProviderProfileModel.Should().BeNull();
    }
}
