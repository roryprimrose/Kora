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
    [Fact]
    public async Task MissingProviderConfigurationOffersNoModelRowsOrDefaultPolicyClaim()
    {
        var f = new Fixture();
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        main.ProviderModelGroups.Should().BeEmpty();
        main.GetProviderModelGroups(main.ProviderDisplay, string.Empty).Should().BeEmpty();
        main.SavedModelService.Should().Be(ProviderService.Unset);
        main.ModelCatalogueState.Should().BeNull();
        main.RequestMissingModels(ProviderService.Local);
        main.ProviderDefaultPolicyStatus.Should().BeEmpty();
        await using var source = new ProviderProfileConfigurationFixture();
        source.Catalogue.Status = ProviderCatalogueStatus.Current;
        await source.Refresh();
        var detached = main.GetProviderModelGroups(source.Service.Display, string.Empty, ProviderService.Local).Single().Other.Single();
        main.SelectProviderModel(detached).Should().BeFalse("a display snapshot alone cannot authorize a settings change");
        main.CanSaveProviderProfile.Should().BeFalse();
    }

    [Theory]
    [InlineData("model")]
    [InlineData("reasoning")]
    [InlineData("context")]
    [InlineData("service")]
    public async Task AnIncompletePickedModelDraftCannotSaveAnAppDefault(string missing)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        await main.InitializeAsync();
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        var row = main.ProviderModelGroups.Single(group => group.Service == ProviderService.Local).Other.Single();
        main.SelectProviderModel(row).Should().BeTrue();
        if (missing is "model") { main.SelectedProviderProfileModel = null; }
        if (missing is "reasoning") { main.SelectedProviderReasoning = null; }
        if (missing is "context") { main.SelectedProviderContext = null; }
        if (missing is "service")
        {
            f.AppProviderConfiguration!.HoldUnavailable();
            f.AppProviderConfiguration.HoldUnavailable();
            main.SelectedProviderServiceChoice.Should().BeNull();
        }
        await main.SaveProviderProfileCommand.Invoking(command => command.ExecuteAsync())
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(missing is "service" ? "Choose a model's service." : "Choose a current exact *.");
        if (missing is not "service") { main.CanSaveProviderProfile.Should().BeFalse(); }
        else
        {
            main.CanSaveProviderProfile.Should().BeFalse("a picked model without its current service cannot be saved");
            main.SelectedProviderReasoning = null;
            main.ProviderProfileDraftStatus.Should().Be("Choose a thinking level to use Advertised fake model for new chats.");
        }
        f.ProfilePreferences.Writes.Should().Be(0);
        main.ResponseBody.Should().NotContain("Desired configuration saved only");
    }

    [Fact]
    public async Task UnconfirmedExecutionPreferencesDisableCurrentSettingsRowsWithoutChangingTheSavedModel()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        await main.InitializeAsync();
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        var row = main.ProviderModelGroups.Single(group => group.Service == ProviderService.Local).Other.Single();
        f.ModelExecutionPreferences.SaveFailure = new IOException("Synthetic model preference failure");
        await f.RunAsync("disable local models");
        main.CanObserveChatModelExecution.Should().BeFalse();
        main.RequestMissingModels(ProviderService.Local);
        main.ProviderModelGroups.SelectMany(group => group.Rows).Should().OnlyContain(item => !item.Enabled);
        main.SelectProviderModel(row).Should().BeFalse();
        f.ProfilePreferences.Writes.Should().Be(0);
    }
    [Fact]
    public async Task LosingOnlineAccessBeforeApplyingACrossProviderChoicePreservesTheExistingDefault()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, []);
        await main.InitializeAsync();
        main.HostedModelsEnabled = true;
        await main.PreferenceUpdate;
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        var row = main.ProviderModelGroups.Single(group => group.Service == ProviderService.Copilot).Other.Single();
        main.SelectProviderModel(row).Should().BeTrue();
        main.CanSaveProviderProfile.Should().BeTrue();
        main.HostedModelsEnabled = false;
        await main.PreferenceUpdate;
        main.CanSaveProviderProfile.Should().BeFalse();
        await main.ApplyProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Writes.Should().Be(0);
        f.ProfilePreferences.Value.Service.Should().Be(ProviderService.Local);
        f.ProfilePreferences.Value.For(ProviderService.Copilot).Should().BeNull();
    }

    [Fact]
    public async Task MetadataRefreshPreservesAnUnsentModelDraftButAChangedAppDefaultRetiresIt()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Copilot, []);
        await main.InitializeAsync();
        main.HostedModelsEnabled = true;
        await main.PreferenceUpdate;
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        var row = main.ProviderModelGroups.Single(group => group.Service == ProviderService.Copilot).Other.Single();
        main.SelectProviderModel(row).Should().BeTrue();
        await main.RefreshProviderProfileCommand.ExecuteAsync();
        main.SelectedProviderProfileModel.Should().BeSameAs(row.Model, "checking the model list again keeps the unsent choice");
        main.CanSaveProviderProfile.Should().BeTrue();
        f.ProfilePreferences.Writes.Should().Be(0);
        main.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(main.ProviderServiceChoices)) { main.SelectedProviderServiceChoice = null; }
        };
        await f.AppProviderConfiguration!.RefreshAsync(Kora.Core.Hosting.RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
        main.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Copilot);
        main.SelectedProviderProfileModel.Should().BeSameAs(row.Model);
        f.ProfilePreferences.Value = new(ProviderService.Claude, []);
        await f.AppProviderConfiguration.RefreshAsync(Kora.Core.Hosting.RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
        main.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Claude);
        main.SavedModelService.Should().Be(ProviderService.Claude);
        main.SelectedProviderProfileModel.Should().BeNull();
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("no-model")]
    [InlineData("chat-row")]
    [InlineData("foreign-service")]
    [InlineData("unset-service")]
    [InlineData("mismatched-service")]
    [InlineData("refused-account")]
    [InlineData("held")]
    [InlineData("local-disabled")]
    [InlineData("online-disabled")]
    [InlineData("changed-account")]
    [InlineData("removed-model")]
    [InlineData("disabled-row")]
    [InlineData("changed-default")]
    public async Task SettingsModelSelectionRejectsRowsWithoutCurrentPresentationAndExecutionScope(string boundary)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(boundary is "local-disabled" ? ProviderService.Local : ProviderService.Copilot, []);
        await main.InitializeAsync();
        main.HostedModelsEnabled = true;
        await main.PreferenceUpdate;
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        var row = main.ProviderModelGroups.Single(group => group.Service ==
            (boundary is "local-disabled" ? ProviderService.Local : ProviderService.Copilot)).Other.Single();
        row = boundary switch
        {
            "no-model" => row with { Model = null },
            "chat-row" => row with { SettingsSnapshot = null },
            "foreign-service" => row with { Service = (ProviderService)99 },
            "unset-service" => row with { Service = ProviderService.Unset },
            "mismatched-service" => row with { Service = ProviderService.Local },
            "disabled-row" => row with { Enabled = false },
            _ => row,
        };
        if (boundary is "changed-default")
        {
            f.ProfilePreferences.Value = new(ProviderService.Claude, []);
            await f.AppProviderConfiguration!.RefreshAsync(Kora.Core.Hosting.RequestOrigin.LocalUi, static () => true,
                TestContext.Current.CancellationToken);
            main.SavedModelService.Should().Be(ProviderService.Claude);
        }
        if (boundary is "local-disabled") { main.LocalModelsEnabled = false; }
        if (boundary is "online-disabled") { main.HostedModelsEnabled = false; }
        if (boundary is "held") { f.AppProviderConfiguration!.HoldUnavailable(); }
        if (boundary is "changed-account" or "removed-model")
        {
            if (boundary is "changed-account") { f.ProfileCatalogue.Account = "another-account"; }
            else { f.ProfileCatalogue.Model = "replacement-model"; }
            f.ProfileCatalogue.Revision++;
            await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
            if (boundary is "removed-model")
            {
                main.ProviderModelGroups.Should().Contain(group => group.Service == ProviderService.Copilot,
                    "the current page still offers this service, so only the stale row is refused");
            }
        }
        if (boundary is "refused-account")
        {
            main.BindPinnedModels(Pins(new()));
            main.ToggleProviderModelPin(row);
            main.PublishCopilotAccount(true, "Renewal refused", renewalRefused: true);
            main.ProviderModelGroups.SelectMany(group => group.Rows).Should().NotContain(item => item.Service == ProviderService.Copilot);
        }
        await main.PreferenceUpdate;
        main.SelectProviderModel(row).Should().BeFalse();
        main.ProviderProfileDraftStatus.Should().Contain("can't be confirmed");
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    private static PinnedModelService Pins(PinnedModelPreferencesFake preferences) => new(preferences, NullLogger<PinnedModelService>.Instance);

    [Fact]
    public async Task SettingsModelSelectionRefusesARowShownForAnAccountThatARefreshReplaced()
    {
        var source = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileCatalogue
        { Status = ProviderCatalogueStatus.Current };
        var time = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileTime();
        await using var cache = new ProviderCatalogueRefreshService(source, time, NullLogger<ProviderCatalogueRefreshService>.Instance);
        cache.BindAdmission(static () => new(true, new(true, true)), static _ => true);
        var f = new Fixture(enableProviderProfiles: true, providerProfileCatalogue: cache);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfilePreferences.Value = new(ProviderService.Copilot, []);
        await main.InitializeAsync();
        main.HostedModelsEnabled = true;
        await main.PreferenceUpdate;
        var token = TestContext.Current.CancellationToken;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cache.Changed += (_, _) => { if (cache.Get().Generation >= 1) { ready.TrySetResult(); } };
        await cache.StartAsync(token);
        await ready.Task.WaitAsync(token);
        await main.PrepareProviderProfileAsync(static () => true, token);
        var row = main.ProviderModelGroups.Single(group => group.Service == ProviderService.Copilot).Rows
            .Single(item => item.Model is not null && item.Enabled);

        source.Account = "another-account";
        await Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi,
            () => cache.RefreshAsync(ProviderService.Copilot, static () => true, token));

        main.ProviderDisplay!.Observation.For(ProviderService.Copilot).Account.Should().Be(new ProviderAccountId("another-account"));
        main.ProviderModelGroups.Single(group => group.Service == ProviderService.Copilot).Rows.Should().ContainSingle(item =>
            item.Model != null && item.Model.Id == row.Model!.Id && item.Enabled && !ReferenceEquals(item, row),
            "the new account still offers the same model, so only the row shown for the replaced account is refused");
        main.SelectProviderModel(row).Should().BeFalse();
        main.ProviderProfileDraftStatus.Should().Contain("can't be confirmed");
        main.SelectedProviderProfileModel.Should().BeNull();
        f.ProfilePreferences.Writes.Should().Be(0);
    }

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
            + "Advertised fake model on GitHub Copilot, Advertised fake model on Claude. "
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
        f.ViewModel.HostedModelsEnabled = true;
        await f.ViewModel.PreferenceUpdate;
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();

        var group = f.ViewModel.ProviderModelGroups.Single(group => group.Service == ProviderService.Claude);
        group.Other.Select(row => row.Model!.Id.Value).Should().Equal("compatible-model", "exact-model", "incompatible-model");
        var saved = group.Other.Single(row => row.IsCurrent);
        saved.Model!.Id.Value.Should().Be("exact-model");
        saved.Badges.Should().Be("Claude · For new chats");
        f.ViewModel.SelectedProviderProfileModel.Should().BeSameAs(saved.Model);
        var compatible = group.Other.Single(row => row.Model!.Id.Value is "compatible-model");
        var incompatible = group.Other.Single(row => row.Model!.Id.Value is "incompatible-model");
        f.ViewModel.SelectProviderModel(compatible).Should().BeTrue();
        (f.ViewModel.SelectedProviderProfileModel?.Id.Value, f.ViewModel.SelectedProviderReasoning?.Id.Value,
            f.ViewModel.SelectedProviderContext?.Id.Value).Should().Be(("compatible-model", "managed-effort", "managed-window"));
        f.ViewModel.CanSaveProviderProfile.Should().BeTrue();
        f.ViewModel.ProviderModelGroups.Single(group => group.Service == ProviderService.Claude).Other
            .Single(row => row.IsCurrent).Model.Should().BeSameAs(saved.Model);
        f.ViewModel.SelectProviderModel(incompatible).Should().BeTrue();
        (f.ViewModel.SelectedProviderReasoning?.Id.Value, f.ViewModel.SelectedProviderContext?.Id.Value)
            .Should().Be(("other-effort", "other-window"));

        f.ViewModel.ToggleProviderModelPin(incompatible);
        f.ViewModel.ProviderModelGroups[0].Rows.Should().ContainSingle().Which.Model!.Id.Value.Should().Be("incompatible-model");
        f.ViewModel.ProviderModelPinStatus.Should().BeNull();
        f.ViewModel.ProviderModelSearch = "compatible";
        f.ViewModel.ProviderModelGroups.SelectMany(group => group.Rows).Select(row => row.Model!.Id.Value).Should().Equal("incompatible-model", "compatible-model");
        f.ViewModel.ProviderModelSearch = null!;
        f.ViewModel.ProviderModelSearch.Should().BeEmpty();
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Copilot);
        f.ViewModel.ProviderModelGroups.SelectMany(group => group.Rows).Should().NotBeEmpty()
            .And.OnlyContain(row => row.Service == ProviderService.Claude, "an unsaved selector cannot retarget the picker");
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ProviderSetupCanPinAcrossServicesWithoutChangingAnUnsetChoice()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Unset, []);
        var pins = Pins(new());
        main.BindPinnedModels(pins);
        await main.InitializeAsync();
        main.HostedModelsEnabled = true;
        await main.PreferenceUpdate;
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);

        var setup = main.ProviderModelGroups;
        setup.Select(group => group.Service).Should().Equal(
            ProviderService.Local, ProviderService.Copilot, ProviderService.Claude);
        var local = setup.Single(group => group.Service == ProviderService.Local).Other.Single();
        var copilot = setup.Single(group => group.Service == ProviderService.Copilot).Other.Single();
        main.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Unset);
        main.ToggleProviderModelPin(copilot);
        main.ToggleProviderModelPin(local);

        setup = main.GetProviderModelGroups(main.ProviderDisplay, string.Empty);
        var pinned = setup[0];
        pinned.Title.Should().Be("Pinned");
        pinned.Rows.Select(row => row.Service).Should().Equal(ProviderService.Local, ProviderService.Copilot);
        setup.Skip(1).SelectMany(group => group.Rows).Should()
            .NotContain(row => row.Service == ProviderService.Local || row.Service == ProviderService.Copilot);
        main.ProviderModelSearch = "Advertised";
        main.ProviderModelGroups.SelectMany(group => group.Rows).Should().NotBeEmpty().And.NotContain(row => row.IsCurrent);
        main.ProviderModelSearch = string.Empty;
        f.ProfilePreferences.Value.Service.Should().Be(ProviderService.Unset);
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task SwitchingProvidersRestoresEachModelAndPinsWithoutChangingProcessingOrPickingAnotherModel()
    {
        var f = new Fixture(enableProviderProfiles: true, enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Unset, []);
        main.BindPinnedModels(Pins(new()));
        await main.InitializeAsync();
        main.HostedModelsEnabled = true;
        await main.PreferenceUpdate;
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        var writes = 0;
        ChatModelRow? previous = null;
        foreach (var service in new[] { ProviderService.Copilot, ProviderService.Local, ProviderService.Copilot, ProviderService.Local })
        {
            var saved = f.ProfilePreferences.Value!.For(service);
            main.ProviderModelSearch = "previous provider";
            main.SelectedProviderServiceChoice = main.ProviderServiceChoices.Single(choice => choice.Service == service);
            await main.SaveProviderServiceCommand.ExecuteAsync();
            f.ProfilePreferences.Writes.Should().Be(++writes);
            main.ProviderModelSearch.Should().BeEmpty();
            (main.SelectedProviderProfileModel?.Id).Should().Be(saved?.Model);
            var row = main.ProviderModelGroups.SelectMany(group => group.Rows).Single(item => item.Service == service);
            row.Service.Should().Be(service);
            row.IsPinned.Should().Be(saved is not null);
            if (previous is not null)
            {
                main.SelectProviderModel(previous).Should().BeFalse("a row from the previous provider cannot switch it back");
                f.ProfilePreferences.Value!.Service.Should().Be(service);
            }
            previous = row;
            if (saved is not null)
            {
                main.SelectedProviderReasoning!.Id.Should().Be(saved.Reasoning);
                main.SelectedProviderContext!.Id.Should().Be(saved.Context);
                f.ProfilePreferences.Writes.Should().Be(writes);
                continue;
            }
            main.ToggleProviderModelPin(row);
            f.ProfileCatalogue.Revision++;
            await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
            main.ProviderModelSearch = "Advertised";
            main.ProviderModelSearch = string.Empty;
            f.ProfilePreferences.Writes.Should().Be(writes);
            row = main.ProviderModelGroups.SelectMany(group => group.Rows).Single(row => row.Service == service);
            main.SelectProviderModel(row).Should().BeTrue();
            f.ProfilePreferences.Writes.Should().Be(writes, "choosing the draft is not a service-only save");
            await main.ApplyProviderProfileCommand.ExecuteAsync();
            f.ProfilePreferences.Writes.Should().Be(++writes);
            f.ProfilePreferences.Value!.Service.Should().Be(service);
            f.ProfilePreferences.Value.For(service)!.ModelBinding.Should().Be(row.Model!.Binding);
            main.ProviderModelGroups.SelectMany(group => group.Rows).Single(row => row.IsCurrent).Service.Should().Be(service);
        }
        f.ProviderPreferences.Mode.Should().BeNull("model selection does not change new-session processing policy");
        f.ProfileCatalogue.Refreshes.Should().BeEmpty("page preparation only observes the existing metadata seam");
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
        f.ViewModel.HostedModelsEnabled = true;
        await f.ViewModel.PreferenceUpdate;
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Copilot);
        await f.ViewModel.SaveProviderServiceCommand.ExecuteAsync();
        f.ViewModel.ProviderSelectedServiceStatus.Should().StartWith("2 models available.");
        ChatModelRow Row(string id) => f.ViewModel.ProviderModelGroups.Single(group => group.Service == ProviderService.Copilot)
            .Rows.Single(row => string.Equals(row.Model?.Id.Value, id, StringComparison.Ordinal));

        // The Settings row handler: fill in the choice, then save it when complete.
        f.ViewModel.SelectProviderModel(Row("sonnet"));
        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();

        var saved = f.ProfilePreferences.Value!.For(ProviderService.Copilot)!;
        (saved.Model.Value, saved.Reasoning.Value, saved.Context.Value).Should().Be(("sonnet", "default", "default"));
        (f.ViewModel.SelectedProviderProfileModel?.Label, f.ViewModel.SelectedProviderReasoning?.Label)
            .Should().Be(("Claude Sonnet 5.5", "Provider default (Medium)"), "the page shows the saved choice so another option can be chosen");
        f.ViewModel.ProviderProfileDraftStatus.Should().BeEmpty();
        Row("sonnet").Badges.Should().Be("GitHub Copilot · For new chats");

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
        f.ViewModel.HostedModelsEnabled = true;
        await f.ViewModel.PreferenceUpdate;
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();

        var group = f.ViewModel.ProviderModelGroups.Single(group => group.Service == ProviderService.Copilot);
        group.Other.Should().OnlyContain(row => row.Badges == "GitHub Copilot" && !row.CanPin);
        var exact = group.Other.Single(row => row.Model!.Id.Value is "exact-model");
        f.ViewModel.SelectProviderModel(exact).Should().BeTrue();
        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Value!.Service.Should().Be(ProviderService.Claude);

        f.ViewModel.SelectedProviderProfileModel!.Id.Value.Should().Be("exact-model");
        f.ViewModel.SelectedProviderReasoning.Should().BeNull("these options have no provider default, so none is invented");
        f.ViewModel.SelectedProviderContext.Should().BeNull();
        f.ViewModel.CanSaveProviderProfile.Should().BeFalse();
        f.ViewModel.ProviderProfileDraftStatus.Should().Be(
            "Choose a thinking level and conversation size to use GitHub Copilot · Same inert label for new chats.");
        var changes = new List<string?>();
        f.ViewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        f.ViewModel.ProviderModelSearch = "exact";
        f.ViewModel.ProviderModelSearch = "exact";
        changes.Count(name => string.Equals(name, nameof(f.ViewModel.ProviderModelSearch), StringComparison.Ordinal)).Should().Be(1);
        f.ProfilePreferences.Writes.Should().Be(0, "a cross-provider draft must not save an intermediate service");
        f.ViewModel.SelectedProviderReasoning = f.ViewModel.ProviderReasoningChoices[0];
        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Writes.Should().Be(0);
        f.ViewModel.SelectedProviderContext = f.ViewModel.ProviderContextChoices[0];
        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Writes.Should().Be(1);
        f.ProfilePreferences.Value.Service.Should().Be(ProviderService.Copilot);
        f.ProfilePreferences.Value.For(ProviderService.Copilot)!.Model.Should().Be(exact.Model!.Id);
        f.ProfilePreferences.Value.For(ProviderService.Claude).Should().Be(ProviderProfileFieldConfigurationTests.BaseTuple(ProviderService.Claude));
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
        f.ViewModel.HostedModelsEnabled = true;
        await f.ViewModel.PreferenceUpdate;
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        ChatModelRow ClaudeRow(string id) => f.ViewModel.ProviderModelGroups.Single(group => group.Service == ProviderService.Claude)
            .Other.Single(row => string.Equals(row.Model?.Id.Value, id, StringComparison.Ordinal));
        var stale = ClaudeRow("compatible-model");
        f.ViewModel.ToggleProviderModelPin(stale);
        f.ViewModel.ResetPinnedModels();
        f.ViewModel.ProviderModelPinStatus.Should().BeNull();
        f.ViewModel.CanResetPinnedModels.Should().BeFalse();

        var preferences = new PinnedModelPreferencesFake();
        f.ViewModel.BindPinnedModels(Pins(preferences));
        f.ViewModel.BindPinnedModels(Pins(preferences));
        f.ViewModel.ToggleProviderModelPin(new ChatModelRow(ProviderService.Claude, null, "App default", null, string.Empty, false, true));
        f.ViewModel.SelectProviderModel(new ChatModelRow(ProviderService.Claude, null, "retired", null, "Unavailable", false, false, true, new("retired"), true))
            .Should().BeFalse();
        f.ProfilePreferences.Writes.Should().Be(0);
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.ViewModel.SelectProviderModel(stale).Should().BeTrue();
        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Value!.For(ProviderService.Claude)!.Model.Value.Should().Be("compatible-model",
            "a refreshed catalogue still offering the exact same account and model binding is not preference drift");
        preferences.Saves.Should().Be(0);

        preferences.SaveFailure = new IOException("Synthetic locked file");
        f.ViewModel.ToggleProviderModelPin(ClaudeRow("exact-model"));
        f.ViewModel.ProviderModelPinStatus.Should().Be("Pinned models couldn't be saved. Nothing was changed.");
        preferences.SaveFailure = null;
        preferences.LoadFailure = new InvalidDataException("Synthetic malformed pins");
        f.ViewModel.ToggleProviderModelPin(ClaudeRow("exact-model"));
        f.ViewModel.ProviderModelPinStatus.Should().Be(PinnedModelService.UnreadableText);
        f.ViewModel.CanResetPinnedModels.Should().BeTrue();
        f.ViewModel.ProviderModelGroups.SelectMany(group => group.Rows).Should().OnlyContain(row => !row.CanPin);
        preferences.ResetFailure = new IOException("Synthetic locked file");
        f.ViewModel.ResetPinnedModels();
        f.ViewModel.ProviderModelPinStatus.Should().Be("Pinned models couldn't be reset. Nothing was changed.");
        preferences.ResetFailure = null;
        preferences.LoadFailure = null;
        await f.ViewModel.ResetPinnedModelsCommand.ExecuteAsync();
        f.ViewModel.ProviderModelPinStatus.Should().BeNull();
        f.ViewModel.CanResetPinnedModels.Should().BeFalse();

        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Unset);
        f.ViewModel.ProviderModelGroups.SelectMany(group => group.Rows).Single(row => row.IsCurrent).Service.Should().Be(ProviderService.Claude);
        f.ViewModel.Dispose();
        f.ViewModel.SelectProviderModel(stale);
        f.ViewModel.SelectedProviderProfileModel.Should().BeNull();
    }
}
