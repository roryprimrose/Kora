using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Providers;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task SettingsSignInCarriesTheLivePresentationCheckAndDoesNotOpenTheOrdinaryAccountFlow()
    {
        var f = new Fixture();
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        var opened = false;
        main.CopilotAccountSetupRequested += (_, _) => opened = true;
        main.ConfigureCopilotAccountFromSettings(static () => true);
        Func<bool>? guard = null;
        main.CopilotSettingsActionRequested += current => guard = current;
        main.ConfigureCopilotAccountFromSettings(() => main.CanRevealPrivatePresentation);
        guard!().Should().BeTrue();
        f.Session.IsUnlocked = false;
        guard().Should().BeTrue("a Windows lock keeps the presented Settings window");
        main.BindCallOwnershipGate(static () => false);
        guard().Should().BeFalse();
        opened.Should().BeFalse();
    }

    [Fact]
    public async Task EmptyLocalCatalogueOffersReadinessOnlyWhileThePresenterOwnsTheWindow()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.Models = static _ => [];
        await main.InitializeAsync();
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        main.SavedModelService.Should().Be(ProviderService.Unset);
        main.ProviderSelectedServiceStatus.Should().Contain("Ollama reported no available models");
        var link = main.OllamaReadinessFeedback;
        link.Actions.Should().ContainSingle();
        link.IsCurrent.Should().BeTrue();
        f.Session.IsUnlocked = false;
        link.IsCurrent.Should().BeFalse();
        await main.DisposeAsync();
        link.IsCurrent.Should().BeFalse();
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ProviderPagesRequestOnlyMissingModelsForAdmittedAccounts()
    {
        var source = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileCatalogue();
        var time = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileTime();
        await using var cache = new ProviderCatalogueRefreshService(source, time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ProviderCatalogueRefreshService>.Instance);
        cache.BindAdmission(static () => new(true, new(true, true)), static _ => true);
        var f = new Fixture(enableProviderProfiles: true, providerProfileCatalogue: cache);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        main.RequestMissingModels(ProviderService.Local);
        main.BindProviderCatalogueLifecycle(cache);
        var token = TestContext.Current.CancellationToken;
        await cache.StartAsync(token);
        await cache.WaitForMetadataAsync(token);
        await cache.PauseAndJoinAsync();
        cache.Resume();
        var generation = main.ModelCatalogueState!.Generation;
        main.RequestMissingModels(ProviderService.Copilot);
        main.RequestMissingModels(ProviderService.Claude);
        main.HostedModelsEnabled = true;
        await main.PreferenceUpdate;
        main.RequestMissingModels(ProviderService.Codex);
        main.RequestMissingModels(ProviderService.Copilot);
        main.RequestMissingModels(ProviderService.Claude);
        main.ModelCatalogueState!.Generation.Should().Be(generation);
        main.PublishCopilotAccount(true, "Signed in.");
        main.PublishClaudeAccount(true, "Signed in.");
        var reads = 0;
        main.BindCallOwnershipGate(() => ++reads == 1);
        main.RequestMissingModels(ProviderService.Local);
        main.BindCallOwnershipGate(static () => true);
        await cache.WaitForMetadataAsync(token);
        source.Refreshes.Should().BeEquivalentTo([ProviderService.Local, ProviderService.Copilot, ProviderService.Claude]);
        main.RequestMissingModels(ProviderService.Local);
        main.RequestMissingModels(ProviderService.Copilot);
        main.RequestMissingModels(ProviderService.Claude);
        await cache.WaitForMetadataAsync(token);
        source.Refreshes.Should().BeEquivalentTo([ProviderService.Local, ProviderService.Copilot, ProviderService.Claude,
            ProviderService.Local, ProviderService.Copilot, ProviderService.Claude]);
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task SavedCodexDefaultRemainsUnavailableAndRefreshCannotChangeIt()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Codex, []);
        var saved = f.ProfilePreferences.Value.Serialize();
        await main.InitializeAsync();
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        main.SelectedProviderServiceChoice.Should().BeNull();
        main.ProviderProfileConfigurationStatus.Should().Contain("no longer supported");
        main.ProviderProfileModels.Should().BeEmpty();
        main.ProviderServiceChoices.Should().NotContain(choice => choice.Service == ProviderService.Codex);
        await main.RefreshProviderProfileCommand.ExecuteAsync();
        f.ProfileCatalogue.Refreshes.Should().BeEmpty();
        f.ProfilePreferences.Value.Serialize().Should().Be(saved);
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task UnavailableModelRecoverySurvivesCacheReadsButNotNewObservations()
    {
        var source = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileCatalogue();
        var time = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileTime();
        await using var cache = new ProviderCatalogueRefreshService(source, time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ProviderCatalogueRefreshService>.Instance);
        cache.BindAdmission(static () => new(true, new(true, false)), static _ => true);
        var f = new Fixture(enableProviderProfiles: true, providerProfileCatalogue: cache);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        main.BindProviderCatalogueLifecycle(cache);
        f.ProfilePreferences.Value = new(ProviderService.Local, []);
        var token = TestContext.Current.CancellationToken;
        await cache.StartAsync(token);
        await cache.WaitForMetadataAsync(token);
        await main.PrepareProviderProfileAsync(static () => true, token);
        var original = main.ProviderSelectedServiceStatusFeedback!;
        original.IsCurrent.Should().BeTrue();
        time.Now = time.Now.AddSeconds(1);
        original.IsCurrent.Should().BeTrue("reading unavailable metadata creates placeholders, not a new observation");
        var notifications = 0;
        main.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(main.ProviderSelectedServiceStatusFeedback)) { notifications++; }
        };
        await Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi,
            () => cache.RefreshAsync(ProviderService.Local, static () => true, token));
        original.IsCurrent.Should().BeFalse("a later observation replaces even an unavailable result");
        notifications.Should().BePositive();
        var replacement = main.ProviderSelectedServiceStatusFeedback!;
        replacement.IsCurrent.Should().BeTrue();
        source.Status = ProviderCatalogueStatus.Current;
        await Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi,
            () => cache.RefreshAsync(ProviderService.Local, static () => true, token));
        replacement.IsCurrent.Should().BeFalse();
        main.ProviderSelectedServiceStatusFeedback.Should().BeNull();
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FailedExplicitRefreshKeepsTheLastCurrentCachedModelListAndSavedChoices(bool subsection, bool clearSelection)
    {
        var source = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileCatalogue
        { Status = ProviderCatalogueStatus.Current, OnlyService = ProviderService.Local };
        var time = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileTime();
        await using var cache = new ProviderCatalogueRefreshService(source, time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ProviderCatalogueRefreshService>.Instance);
        cache.BindAdmission(static () => new(true, new(true, false)), static _ => true);
        var f = new Fixture(enableProviderProfiles: true, providerProfileCatalogue: cache);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cache.Changed += (_, _) => { if (cache.Get().Generation >= 1) { ready.TrySetResult(); } };
        await cache.StartAsync(TestContext.Current.CancellationToken);
        await ready.Task.WaitAsync(TestContext.Current.CancellationToken);
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        source.BeforeObservation = () => throw new IOException("Synthetic private metadata failure");
        if (subsection)
        {
            main.SelectedProviderServiceChoice = clearSelection ? null
                : main.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Claude);
            await Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi,
                () => main.ExecuteProviderProfileCommandAsync(new(AppearanceCommandOperation.Get, ProviderService.Local, Refresh: true),
                    SecurityAuditInitiator.LocalUser, settingsPage: true, preserveSelection: true));
            if (!clearSelection) { main.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Claude); }
            cache.Get().For(ProviderService.Local).Phase.Should().Be(ProviderCatalogueRefreshPhase.Failed);
            main.ResponseTitle.Should().NotBe("App provider configuration not confirmed.");
        }
        else
        {
            await main.RefreshProviderProfileCommand.ExecuteAsync();
            main.ResponseTitle.Should().Be("App provider configuration not confirmed.");
        }
        main.ProviderModelGroups.SelectMany(group => group.Rows).Should().NotBeEmpty();
        f.AppProviderConfiguration!.Get().ConfigurationAvailable.Should().BeTrue();
        main.ResponseBody.Should().NotContain("Synthetic private");
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task AnAlreadyCapturedCatalogueEventCannotReadSavedChoicesAfterItsLifecycleWasUnbound()
    {
        var source = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileCatalogue
        { Status = ProviderCatalogueStatus.Current, OnlyService = ProviderService.Local };
        var time = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileTime();
        await using var cache = new ProviderCatalogueRefreshService(source, time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ProviderCatalogueRefreshService>.Instance);
        cache.BindAdmission(static () => new(true, new(true, false)), static _ => true);
        var f = new Fixture(enableProviderProfiles: true, providerProfileCatalogue: cache);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        var reads = 0;
        f.ProfilePreferences.AfterRead = () => reads++;
        cache.Changed += (_, _) => main.UnbindProviderCatalogueLifecycle();
        main.BindProviderCatalogueLifecycle(cache);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cache.Changed += (_, _) => { if (cache.Get().Generation >= 1) { ready.TrySetResult(); } };
        await cache.StartAsync(TestContext.Current.CancellationToken);
        await ready.Task.WaitAsync(TestContext.Current.CancellationToken);
        main.ProviderCatalogueGeneration.Should().Be(0);
        f.AppProviderConfiguration!.CachedDisplay.Should().BeNull();
        reads.Should().Be(0);
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlineDefaultDoesNotInventAConfirmedModeWhenItsPreferenceOwnerHasNotBeenPrepared(bool modeOwner)
    {
        var f = new Fixture(enableProviderProfiles: true, enableProviderModeConfiguration: modeOwner);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        main.ProviderDefaultPolicyStatus.Should().BeEmpty();
        f.ProfilePreferences.Value = new(ProviderService.Copilot, []);
        await main.InitializeAsync();
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        main.ProviderDefaultPolicyStatus.Should().BeEmpty();
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(ProviderService.Local, false)]
    [InlineData(ProviderService.Unset, false)]
    [InlineData(ProviderService.Copilot, true)]
    [InlineData(ProviderService.Claude, true)]
    [InlineData(ProviderService.Codex, false)]
    public async Task AnOnlineAppDefaultNeverClaimsToLiftOnDeviceOnlyPolicyForNewOrExistingChats(ProviderService service, bool warning)
    {
        var f = new Fixture(enableProviderProfiles: true, enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfilePreferences.Value = new(service, []);
        f.ProviderPreferences.Save(Kora.Core.Dependencies.ModelProviderMode.LocalOnly);
        await main.InitializeAsync();
        await main.PrepareProviderModeAsync(static () => true, TestContext.Current.CancellationToken);
        await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
        if (warning)
        {
            main.ProviderDefaultPolicyStatus.Should().Contain("doesn't change the On-device only mode")
                .And.Contain("Existing chats keep their own processing permissions");
        }
        else { main.ProviderDefaultPolicyStatus.Should().BeEmpty(); }
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("missing")]
    [InlineData("private")]
    [InlineData("disabled")]
    [InlineData("disposed")]
    [InlineData("hidden")]
    [InlineData("unproven")]
    public async Task Native_chat_thinking_preparation_uses_only_the_current_visible_proven_definition(string boundary)
    {
        await using var native = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture();
        native.PrepareLegacyThinking();
        var f = new Fixture(enableProviderProfiles: boundary is not "missing", providerProfileCatalogue: native.Catalogue,
            legacyProviderUpgrade: boundary is "unproven" ? null : native.UpgradeLegacy);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfilePreferences.Value = native.Preferences.Value;
        await main.InitializeAsync();
        main.LocalModelsEnabled = boundary is not "disabled";
        await main.PreferenceUpdate;
        if (boundary is "private") { main.BindCallOwnershipGate(static () => false); }
        if (boundary is "disposed") { await main.DisposeAsync(); }
        using var root = Kora.Core.Diagnostics.HostActivity.BeginRoot(
            Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.LocalUi),
            Kora.Core.Diagnostics.HostActivityLayer.Desktop, Kora.Core.Diagnostics.HostOperation.Request);
        if (boundary is "hidden")
        {
            await main.Invoking(value => value.UpgradeLegacyChatThinkingAsync(static () => false, TestContext.Current.CancellationToken))
                .Should().ThrowAsync<InvalidOperationException>();
        }
        else
        {
            (await main.UpgradeLegacyChatThinkingAsync(static () => true, TestContext.Current.CancellationToken))
                .Should().Be(boundary is "current");
        }
        f.ProfilePreferences.Writes.Should().Be(boundary is "current" ? 1 : 0);
        f.ProfilePreferences.Value!.For(ProviderService.Local)!.Reasoning.Value.Should().Be(boundary is "current" ? "default" : "off");
        if (boundary is "current") { f.AppProviderConfiguration!.Get().ConfigurationAvailable.Should().BeTrue(); }
    }

    [Theory]
    [InlineData("current")]
    [InlineData("saved-model")]
    [InlineData("unset")]
    [InlineData("failed-read")]
    [InlineData("retired-read")]
    [InlineData("disposed")]
    public async Task Cached_provider_updates_only_publish_current_confirmed_choices_and_suppress_retired_feedback(string boundary)
    {
        var source = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileCatalogue
        { Status = ProviderCatalogueStatus.Current, OnlyService = ProviderService.Local };
        var time = new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileTime();
        await using var cache = new ProviderCatalogueRefreshService(source, time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ProviderCatalogueRefreshService>.Instance);
        cache.BindAdmission(static () => new(true, new(true, false)), static _ => true);
        var f = new Fixture(enableProviderProfiles: true, providerProfileCatalogue: cache);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        main.ProviderCatalogueGeneration.Should().Be(0);
        main.IsProviderCataloguePreparationAvailable.Should().BeTrue();
        main.BindProviderCatalogueLifecycle(cache);
        main.Invoking(value => value.BindProviderCatalogueLifecycle(cache)).Should().Throw<InvalidOperationException>();
        main.ProviderSelectedServiceStatus.Should().Contain("loading in the background");
        f.ProfilePreferences.Value = new(ProviderService.Local, []);
        if (boundary is "saved-model")
        { f.ProfilePreferences.Value = new(ProviderService.Local, [new(ProviderService.Local, new("account"), new(1),
            new("exact-model"), new("managed-effort"), new("managed-window"))]); }
        if (boundary is "unset") { f.ProfilePreferences.Value = new(ProviderService.Unset, []); }
        if (boundary is "failed-read" or "disposed")
        { f.ProfilePreferences.LoadFailure = new IOException("Synthetic private preference diagnostic"); }
        if (boundary is "retired-read")
        { f.ProfilePreferences.AfterRead = () => f.AppProviderConfiguration!.HoldUnavailable(); }
        if (boundary is "disposed") { f.Dispatcher.DeferPosts = true; }
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cache.Changed += (_, _) => { if (cache.Get().Generation >= 1) { ready.TrySetResult(); } };
        await cache.StartAsync(TestContext.Current.CancellationToken);
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        if (boundary is "disposed")
        {
            await main.DisposeAsync();
            var before = (main.ResponseTitle, main.ResponseBody);
            f.Dispatcher.FlushPosts();
            (main.ResponseTitle, main.ResponseBody).Should().Be(before);
        }
        else if (boundary is "failed-read")
        {
            main.ResponseTitle.Should().Be("Saved model choices couldn't be read.");
            main.ResponseBody.Should().Contain("Settings > Models").And.NotContain("Synthetic private");
            f.AppProviderConfiguration!.CachedDisplay.Should().BeNull();
        }
        else if (boundary is "retired-read") { f.AppProviderConfiguration!.CachedDisplay.Should().BeNull(); }
        else
        {
            main.ProviderCatalogueGeneration.Should().Be(1);
            main.IsProviderCataloguePreparationAvailable.Should().BeTrue();
            f.AppProviderConfiguration!.CachedDisplay!.App.Service.Should().Be(boundary is "unset" ? ProviderService.Unset : ProviderService.Local);
            main.ProviderProfileModels.Count.Should().Be(boundary is "unset" ? 0 : 1);
            main.ProviderModelGroups.SelectMany(group => group.Rows).Should().ContainSingle().Which.Service.Should().Be(ProviderService.Local);
            if (boundary is "saved-model") { main.SelectedProviderProfileModel!.Id.Value.Should().Be("exact-model"); }
            else { main.SelectedProviderProfileModel.Should().BeNull(); }
            main.ProviderSelectedServiceStatus.Should().Contain("every 15 minutes");
            if (boundary is "current")
            {
                var cached = main.ProviderModelGroups.Single(group => group.Service == ProviderService.Local).Other.Single();
                main.SelectProviderModel(cached).Should().BeFalse("the cached list has no issued service choices yet");
                main.CanSaveProviderProfile.Should().BeFalse();
                await main.PrepareProviderProfileAsync(static () => true, TestContext.Current.CancellationToken);
                source.BeforeObservation = () => throw new IOException("Synthetic bounded refresh failure");
                using var root = Kora.Core.Diagnostics.HostActivity.BeginRoot(
                    Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.LocalUi),
                    Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
                await cache.Invoking(value => value.RefreshAsync(ProviderService.Local, static () => true, TestContext.Current.CancellationToken))
                    .Should().ThrowAsync<IOException>();
                main.ProviderSelectedServiceStatus.Should().Contain("couldn't be refreshed");
            }
            main.UnbindProviderCatalogueLifecycle();
            main.ProviderCatalogueGeneration.Should().Be(0);
            main.UnbindProviderCatalogueLifecycle();
        }
        f.ProfilePreferences.Writes.Should().Be(0);
        source.Calls.Should().Be(boundary is "current" ? 2 : 1);
    }

    [Fact]
    public async Task InitialProviderPickerLoadsSignedInCopilotWhenItsPresentationRequestsItWithoutChangingChoices()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.OnlyService = ProviderService.Copilot;
        await main.InitializeAsync();
        main.PublishCopilotAccount(true, "Signed in.");
        main.HostedModelsEnabled = true;
        await main.PreferenceUpdate;

        main.ProviderServiceChoices.Should().BeEmpty();
        main.ProviderSelectedServiceStatus.Should().Be("AI services haven't been loaded in this window. "
            + "Open Models or a session's model picker to load them. To check again, "
            + "choose Refresh from this setting's actions menu (the gear icon on the right). Loading won't change your saved choices.");
        f.ProfileCatalogue.Calls.Should().Be(0);
        f.ProfilePreferences.Writes.Should().Be(0);

        await Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi,
            () => main.PrepareProviderProfileAsync(static () => true));
        f.ProfilePreferences.Writes.Should().Be(0);
        f.ProfileCatalogue.Refreshes.Should().BeEmpty("opening observes the current catalogue; the cog retains forced refresh");
        main.SelectedProviderServiceChoice = main.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Copilot);
        await main.SaveProviderServiceCommand.ExecuteAsync();
        main.ProviderProfileModels.Should().ContainSingle();
        var model = main.ProviderProfileModels[0];
        main.SelectedProviderProfileModel = model;
        main.SelectedProviderReasoning = model.Reasoning[0];
        main.SelectedProviderContext = model.Context[0];
        await main.ApplyProviderProfileCommand.ExecuteAsync();

        main.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Copilot);
        main.ProviderSelectedServiceStatus.Should().Be("1 model available.");
        f.ProfilePreferences.Value!.Service.Should().Be(ProviderService.Copilot);
        f.ProfilePreferences.Value.For(ProviderService.Copilot)!.Model.Should().Be(model.Id);
        f.ProfilePreferences.Writes.Should().Be(2);
    }

    [Fact]
    public async Task ProviderPreparationDiscardsLateObservationAfterItsNativePresentationCloses()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        var before = (main.ResponseTitle, main.ResponseBody);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ProfileCatalogue.BeforeObservation = async () =>
        {
            entered.TrySetResult();
            await release.Task;
        };
        var shown = true;
        var preparing = Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi,
            () => main.PrepareProviderProfileAsync(() => shown));
        await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        shown = false;
        release.SetResult();

        await preparing;

        main.ProviderServiceChoices.Should().BeEmpty();
        f.ProfilePreferences.Writes.Should().Be(0);
        (main.ResponseTitle, main.ResponseBody).Should().Be(before, "a closed picker must not publish a late failure card");
    }

    [Theory]
    [InlineData("unset", "Choose a model for new chats or choose one in each chat. Built-in commands still work without a model.")]
    [InlineData("missing", "Kora couldn't confirm that Ollama is installed on this PC. Install Ollama, then choose Refresh")]
    [InlineData("auth", "Sign in to Claude under Models > Claude to see its models.")]
    [InlineData("current", "1 model available.")]
    [InlineData("unavailable", "Claude has no models available right now. Check that you're signed in")]
    [InlineData("local-unavailable", "Ollama is installed, but Kora couldn't verify the running app and its model list.")]
    [InlineData("unknown", "Kora couldn't verify the Ollama installation. Open Readiness to check it.")]
    [InlineData("unconfirmed", "Kora hasn't checked Claude in this window yet, or the last check didn't finish. To check it now, choose Refresh")]
    public async Task ProviderServiceStatusNamesTheActualRecoveryWithoutSubstitution(string state, string expected)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        if (state is "missing") { f.ProfileCatalogue.Installation = LocalProviderInstallation.Missing; }
        if (state is "unknown") { f.ProfileCatalogue.Installation = LocalProviderInstallation.Unknown; }
        f.ProfileCatalogue.Status = state is "auth" ? ProviderCatalogueStatus.AuthenticationRequired
            : state is "current" ? ProviderCatalogueStatus.Current : ProviderCatalogueStatus.Unavailable;
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("get settings.providers.profile");
        var selected = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service ==
            (state is "unset" ? ProviderService.Unset : state is "missing" or "unknown" or "local-unavailable" ? ProviderService.Local : ProviderService.Claude));
        if (state is "unconfirmed") { f.AppProviderConfiguration!.HoldUnavailable(); }
        f.ViewModel.SelectedProviderServiceChoice = selected;
        selected.ToString().Should().Be(selected.Label);
        f.ViewModel.ProviderSelectedServiceStatus.Should().Contain(expected);
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProviderSuggestionsShowExactValuesAndLateNotificationsDoNotRepopulateDisposedPresentation(bool changedAccount)
    {
        var missing = new Fixture();
        missing.ViewModel.CanReviewProviderSuggestion.Should().BeFalse();
        missing.ViewModel.ProviderSuggestionStatus.Should().Contain("No current AI service suggestion");
        missing.ViewModel.ProviderSelectedServiceStatus.Should().Be("Choose a model for new chats or choose one in each chat. Built-in commands still work without a model.");
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        if (changedAccount)
        {
            f.ProfilePreferences.Value = new(ProviderService.Local,
                [Kora.Application.UnitTests.Configuration.ProviderProfileFieldConfigurationTests.BaseTuple()
                    with { Account = new("old-account") }]);
        }
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("get settings.providers.profile");
        missing.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Local);
        missing.ViewModel.ProviderSelectedServiceStatus.Should().Contain("Kora hasn't checked On-device (Ollama)");
        f.ViewModel.ProviderSuggestionStatus.Should().Contain("No current AI service suggestion");
        using var root = Kora.Core.Diagnostics.HostActivity.BeginRoot(
            Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.LocalUi),
            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
        await f.AppProviderConfiguration!.InvokeToolAsync(Kora.Core.Tools.ProviderSettingsTools.Propose,
            """{"service":"Claude"}""", () => true, TestContext.Current.CancellationToken);
        f.ViewModel.ProviderSuggestionStatus.Should().Contain("Unsaved AI service suggestion").And.Contain("No model selected");
        f.AppProviderConfiguration.WithdrawSuggestion(root.Request);
        f.AppProviderConfiguration.Suggested.Should().BeNull();
        await f.AppProviderConfiguration.InvokeToolAsync(Kora.Core.Tools.ProviderSettingsTools.Propose,
            """{"service":"Local","model":"exact-model","reasoning":"managed-effort","context":"managed-window","account":"account","revision":1}""",
            () => true, TestContext.Current.CancellationToken);
        f.ViewModel.ProviderSuggestionStatus.Should().Contain("Advertised fake model").And.Contain("Provider-managed reasoning");
        await f.ViewModel.ReviewProviderSuggestionCommand.ExecuteAsync();
        f.ViewModel.ProviderFieldPreviewStatus.Should().Contain("Advertised fake model").And.NotContain("exact-model");
        if (changedAccount)
        {
            f.ViewModel.ProviderFieldPreviewStatus.Should().Contain("Account: old-account.").And.Contain("Account: account.");
        }
        await f.ViewModel.CancelProviderFieldCommand.ExecuteAsync();
        f.Dispatcher.DeferPosts = true;
        await f.AppProviderConfiguration.InvokeToolAsync(Kora.Core.Tools.ProviderSettingsTools.Propose,
            """{"service":"Copilot"}""", () => true, TestContext.Current.CancellationToken);
        f.ViewModel.Dispose();
        var changed = new List<string?>();
        f.ViewModel.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        f.Dispatcher.FlushPosts();
        changed.Should().NotContain(nameof(f.ViewModel.ProviderSuggestionStatus));
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ProviderModelBrowsingAndFailedRefreshKeepSavedPreferencesAndExposeRecovery()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("list settings.providers.models for Claude");
        f.ViewModel.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Local);
        f.ViewModel.ProviderProfileModels.Should().ContainSingle();
        f.ProfilePreferences.Writes.Should().Be(0);
        f.ProfileCatalogue.BeforeObservation = () => throw new HttpRequestException("Synthetic offline service");
        await f.RunAsync("refresh settings.providers.profile for Claude");
        f.ViewModel.ResponseTitle.Should().Be("App provider configuration not confirmed.");
        f.ViewModel.SelectedProviderServiceChoice.Should().BeNull();
        f.ProfilePreferences.Writes.Should().Be(0);

    }

    [Fact]
    public async Task NativeAndActivatedProviderSuggestionReviewConfirmAndCancelShareTheAuditedWriter()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        f.Voice.DefaultMicrophoneId = "voice-fixture";
        await f.ViewModel.InitializeAsync();
        using (Kora.Core.Diagnostics.HostActivity.BeginRoot(Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.LocalUi),
            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request))
        {
            await f.AppProviderConfiguration!.InvokeToolAsync(Kora.Core.Tools.ProviderSettingsTools.Propose,
                """{"service":"Claude"}""", () => true, TestContext.Current.CancellationToken);
        }
        f.ViewModel.CanReviewProviderSuggestion.Should().BeTrue();
        f.ProfilePreferences.Writes.Should().Be(0);
        await f.ViewModel.ReviewProviderSuggestionCommand.ExecuteAsync();
        f.ViewModel.ProviderFieldPreviewStatus.Should().Contain("No model tuple");
        f.ViewModel.ProviderFieldConfirmationId.Should().NotBe(Guid.Empty);
        f.ViewModel.CanConfirmProviderField.Should().BeTrue();
        f.ProfilePreferences.Writes.Should().Be(0);
        await f.ViewModel.ConfirmProviderFieldCommand.ExecuteAsync();
        f.ProfilePreferences.Value!.Service.Should().Be(ProviderService.Claude);
        using (Kora.Core.Diagnostics.HostActivity.BeginRoot(Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.LocalUi),
            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request))
        {
            await f.AppProviderConfiguration!.InvokeToolAsync(Kora.Core.Tools.ProviderSettingsTools.Propose,
                """{"service":"Copilot"}""", () => true, TestContext.Current.CancellationToken);
        }
        await f.RaiseActivatedTranscriptAsync("Kora, review settings.providers.suggestion", 1);
        f.ViewModel.CanConfirmProviderField.Should().BeTrue();
        var confirmation = f.ViewModel.ProviderFieldConfirmationId;
        await f.RunAsync($"cancel settings.providers.profile {confirmation:D}");
        f.ProfilePreferences.Value.Service.Should().Be(ProviderService.Claude);
        f.ProfilePreferences.Writes.Should().Be(1);
        await f.ViewModel.DiscardProviderSuggestionCommand.ExecuteAsync();
        f.ViewModel.CanReviewProviderSuggestion.Should().BeFalse();
    }

    [Fact]
    public async Task NativeAndActivatedProviderRefreshTargetsSelectedServiceWithoutChangingSavedSelectionsOrRunningModels()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        f.Voice.DefaultMicrophoneId = "voice-fixture";
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("set settings.providers.default-service to Claude");
        var before = f.ProfilePreferences.Value!.Serialize();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Copilot);
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.ProfileCatalogue.Refreshes.Should().Contain(ProviderService.Copilot);
        f.ViewModel.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Copilot);
        await f.RaiseActivatedTranscriptAsync("Kora, refresh settings.providers.profile", 1);
        f.ProfileCatalogue.Refreshes.Should().Contain(ProviderService.Claude);
        f.ProfilePreferences.Value.Serialize().Should().Be(before);
        f.ViewModel.ProviderSelectedServiceStatus.Should().Contain("has no models available right now");
        f.ViewModel.ProviderProfileModels.Should().BeEmpty();
        f.ViewModel.CanSaveProviderProfile.Should().BeFalse();
        f.Voice.StartedPhrases.Should().Contain("refresh settings.providers.profile");

    }

    [Fact]
    public async Task ARefreshKeepsItsServiceSelectedWhenItsOwnChangeNotificationArrivesLate()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("set settings.providers.default-service to Claude");
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Copilot);
        f.Dispatcher.DeferPosts = true;

        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.Dispatcher.FlushPosts();

        f.ProfileCatalogue.Refreshes.Should().Contain(ProviderService.Copilot);
        f.ViewModel.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Copilot,
            "the refresh's own change notification is already shown and must not return the page to the saved service");
        f.ProfilePreferences.Value!.Service.Should().Be(ProviderService.Claude);
    }

    [Theory]
    [InlineData(LocalProviderInstallation.Installed, ProviderService.Local)]
    [InlineData(LocalProviderInstallation.Unknown, ProviderService.Unset)]
    public async Task NativeTypedAndActivatedAppProviderDefaultsNeverAuthenticateOrInfer(LocalProviderInstallation installation, ProviderService expected)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Installation = installation;
        f.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        f.Voice.DefaultMicrophoneId = "voice-fixture";
        await f.ViewModel.InitializeAsync();
        f.TextToSpeech.ClearSpokenResponse();
        await f.RunAsync("Kora, list app provider settings");
        f.ViewModel.ProviderProfileConfigurationStatus.Should().Contain(Kora.Application.Presentation.SettingsText.Service(expected));
        f.ViewModel.ProviderProfileModels.Should().BeEmpty();
        f.ViewModel.CanSaveProviderProfile.Should().BeFalse();
        await f.RunAsync("set settings.providers.default-service to Claude");
        f.ProfilePreferences.Value!.Service.Should().Be(ProviderService.Claude);
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Local);
        f.ViewModel.CanSaveProviderService.Should().BeTrue();
        await f.ViewModel.SaveProviderServiceCommand.ExecuteAsync();
        f.ProfilePreferences.Value.Service.Should().Be(ProviderService.Local);
        await f.RunAsync("sign in settings.providers.default-service");
        f.ViewModel.ResponseBody.Should().Contain("Unavailable: choose Claude or GitHub Copilot as the default service to sign in");
        await f.ViewModel.ResetProviderServiceCommand.ExecuteAsync();
        f.ProfilePreferences.Value.Service.Should().Be(expected);
        await f.RaiseActivatedTranscriptAsync("Kora, set settings.providers.default-service to Copilot", 1);
        f.ProfilePreferences.Value.Service.Should().Be(ProviderService.Copilot);
        f.ProfilePreferences.Pending.Should().BeFalse();
        f.ProviderPreferences.Mode.Should().BeNull();
        f.Voice.StartedPhrases.Should().Contain("set settings.providers.default-service to Claude");
        f.TextToSpeech.SpokenText.Should().BeNull();

    }

    [Fact]
    public async Task SettingsPageActionsShowTheirResultInThePageAndKeepItsListsFilledAfterSaving()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        await f.ViewModel.InitializeAsync();
        var (title, body) = (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody);

        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Claude);
        await f.ViewModel.SaveProviderServiceCommand.ExecuteAsync();

        (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody).Should().Be((title, body), "the Settings page shows the result, not a raw JSON card");
        f.ProfilePreferences.Value!.Service.Should().Be(ProviderService.Claude);
        f.ViewModel.ProviderProfileConfigurationStatus.Should().StartWith("Provider for new chats: Claude.");
        f.ViewModel.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Claude, "a save must not leave the dropdown blank");
        f.ViewModel.ProviderProfileModels.Should().NotBeEmpty("the saved service's models stay listed for choosing");
        var model = f.ViewModel.ProviderProfileModels[0];
        f.ViewModel.SelectedProviderProfileModel = model;
        f.ViewModel.SelectedProviderReasoning = model.Reasoning[0];
        f.ViewModel.SelectedProviderContext = model.Context[0];
        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Value.For(ProviderService.Claude)!.Model.Should().Be(model.Id);
        (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody).Should().Be((title, body));
        f.ViewModel.ProviderProfileModels.Should().NotBeEmpty();
        f.ViewModel.ProviderProfileDraftStatus.Should().BeEmpty("the page shows the saved model, which needs nothing more");

        await f.RunAsync("list app provider settings");
        f.ViewModel.ResponseTitle.Should().Be("App provider configuration only.", "typed commands keep their exact readback");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARefusedSettingsPageChangeSaysPlainlyThatNothingWasSaved(bool speaking)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        Task? spoken = null;
        if (speaking)
        {
            f.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            spoken = f.RunAsync("what power action is pending");
            await f.TextToSpeech.SpeakStarted.Task;
        }
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Claude);
        // A refusal at the commit itself, after the choice was checked, is the only way a Settings page change is refused.
        f.Audit.BeforeWrite = audit => { if (audit.Outcome == SecurityAuditOutcome.Requested) { ((Kora.Application.Communication.CallCommunicationPolicy)f.ViewModel.AuthorizationPolicyGate).HoldManualControlEvidenceUnavailable(); } };

        await f.ViewModel.SaveProviderServiceCommand.ExecuteAsync();

        f.ProfilePreferences.Value.Should().BeNull();
        const string Detail = "Kora couldn't save this change right now, for example because a call limits setting changes. "
            + "Your previous choice is unchanged.";
        // Losing call evidence also stops any speech, so the refusal is always shown in the response view.
        (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody, f.ViewModel.IsSpeaking).Should().Be(("AI service setting not saved.", Detail, false));
        if (spoken is not null)
        {
            f.TextToSpeech.SpeakGate!.TrySetResult();
            await spoken;
        }
    }

    [Fact]
    public async Task TheMaximumInputSizeIsShownOnlyWhenTheChosenConversationSizePublishesIt()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        var model = f.ViewModel.ProviderProfileModels[0];
        f.ViewModel.SelectedProviderProfileModel = model;
        f.ViewModel.ProviderContextLimitText.Should().BeEmpty();

        f.ViewModel.SelectedProviderContext = model.Context[0] with { InputTokenLimit = 272000 };
        f.ViewModel.ProviderContextLimitText.Should().Be("Maximum input size: "
            + 272000.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) + " tokens.");
        f.ViewModel.SelectedProviderContext = model.Context[0] with { InputTokenLimit = null };
        f.ViewModel.ProviderContextLimitText.Should().BeEmpty("an unknown limit is hidden rather than shown blank");
    }

    [Theory]
    [InlineData(ProviderService.Claude, "Opened Claude sign-in")]
    [InlineData(ProviderService.Copilot, "Opened GitHub Copilot settings")]
    public async Task Exact_sign_in_command_only_opens_the_desired_service_native_window(ProviderService service, string outcome)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await f.ViewModel.InitializeAsync();
        var claude = 0;
        var copilot = 0;
        f.ViewModel.ClaudeAccountSetupRequested += (_, _) => claude++;
        f.ViewModel.CopilotAccountSetupRequested += (_, _) => copilot++;
        await f.RunAsync("set settings.providers.default-service to " + service);
        await f.RunAsync("sign in settings.providers.default-service");
        f.ViewModel.ResponseBody.Should().Contain(outcome).And.Contain("Nothing was sent or saved");
        claude.Should().Be(service == ProviderService.Claude ? 1 : 0);
        copilot.Should().Be(service == ProviderService.Copilot ? 1 : 0);
    }

    [Fact]
    public async Task Copilot_sign_in_state_switches_the_settings_action_and_rejects_empty_status()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.CopilotAccountStatus.Should().Be("GitHub is not signed in.");
        f.ViewModel.CopilotAccountAction.Should().Be("Sign in with GitHub");
        var changed = new List<string?>();
        f.ViewModel.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        f.ViewModel.PublishCopilotAccount(true, "Signed in to GitHub as octocat.");
        f.ViewModel.IsCopilotSignedIn.Should().BeTrue();
        f.ViewModel.CopilotAccountStatus.Should().Be("Signed in to GitHub as octocat.");
        f.ViewModel.CopilotAccountAction.Should().Be("Sign out");
        changed.Should().Contain(["CopilotAccountStatus", "IsCopilotSignedIn", "CopilotAccountAction"]);
        Assert.Throws<ArgumentException>(() => f.ViewModel.PublishCopilotAccount(false, ""));
    }

    [Fact]
    public async Task NativeAndExactTypedTupleControlsUseSameCompleteAccountCatalogueWorkflow()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        var model = f.ViewModel.ProviderProfileModels.Single();
        f.ViewModel.SelectedProviderProfileModel = model;
        f.ViewModel.SelectedProviderProfileModel = model;
        f.ViewModel.ProviderReasoningChoices.Should().Equal(model.Reasoning);
        f.ViewModel.ProviderContextChoices.Should().Equal(model.Context);
        f.ViewModel.CanSaveProviderProfile.Should().BeFalse();
        await f.ViewModel.Invoking(item => item.SaveProviderProfileCommand.ExecuteAsync()).Should().ThrowAsync<InvalidOperationException>();
        f.ViewModel.SelectedProviderReasoning = model.Reasoning[0];
        f.ViewModel.CanSaveProviderProfile.Should().BeFalse();
        await f.ViewModel.Invoking(item => item.SaveProviderProfileCommand.ExecuteAsync()).Should().ThrowAsync<InvalidOperationException>();
        f.ViewModel.SelectedProviderContext = model.Context[0];
        f.ViewModel.CanSaveProviderProfile.Should().BeTrue();
        f.ViewModel.SelectedProviderProfileModel = new(model.Id, model.Label, model.Selection, model.Reasoning, model.Context, model.Binding);
        f.ViewModel.SelectedProviderReasoning = model.Reasoning[0];
        f.ViewModel.SelectedProviderContext = model.Context[0];
        f.ViewModel.CanSaveProviderProfile.Should().BeFalse();
        f.ViewModel.SelectedProviderProfileModel = model;
        f.ViewModel.SelectedProviderReasoning = model.Reasoning[0];
        f.ViewModel.SelectedProviderContext = model.Context[0];
        await f.ViewModel.SaveProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Value!.For(ProviderService.Local)!.Model.Should().Be(model.Id);
        await f.RunAsync("set settings.providers.profile to exact-model managed-effort managed-window for account at 1");
        f.ViewModel.ResponseBody.Should().Contain("Desired configuration saved only");
        await f.ViewModel.ResetProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Value.For(ProviderService.Local).Should().BeNull();

    }

    [Theory]
    [InlineData("model")]
    [InlineData("reasoning")]
    [InlineData("context")]
    [InlineData("account")]
    [InlineData("revision")]
    [InlineData("write")]
    public async Task ExactTupleFailuresNeverSelectSubstitutesOrGenerate(string field)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        await f.ViewModel.InitializeAsync();
        if (field is "write") { f.ProfilePreferences.SaveFailure = new IOException("atomic profile failure"); }
        var model = field is "model" ? "unknown-model" : "exact-model";
        var reasoning = field is "reasoning" ? "unknown-effort" : "managed-effort";
        var context = field is "context" ? "unknown-window" : "managed-window";
        var account = field is "account" ? "other-account" : "account";
        var revision = field is "revision" ? "2" : "1";
        await f.RunAsync($"set settings.providers.profile to {model} {reasoning} {context} for {account} at {revision}");
        f.ViewModel.ResponseTitle.Should().Be("App provider configuration not confirmed.");
        f.ProfilePreferences.Value.Should().BeNull();
        f.ViewModel.ProviderProfileConfigurationStatus.Should().Be("This setting could not be used. Provider profile state/evidence is unconfirmed. Inspect saved selections and audit/control receipts before explicit repair and refresh; no fallback or retry.");

    }

    [Fact]
    public async Task MissingDisposedCancelledAndMalformedAppControlsDoNotWriteOrInfer()
    {
        var missing = new Fixture();
        missing.ViewModel.ProviderServiceChoices.Should().BeEmpty();
        missing.ViewModel.ProviderProfileModels.Should().BeEmpty();
        missing.ViewModel.SelectedProviderProfileModel.Should().BeNull();
        missing.ViewModel.ProviderReasoningChoices.Should().BeEmpty();
        missing.ViewModel.ProviderContextChoices.Should().BeEmpty();
        missing.ViewModel.ProviderProfileDraftStatus.Should().BeEmpty("no model is chosen, so nothing is waiting to save");
        missing.ViewModel.SelectedProviderServiceChoice = new(new(ProviderService.Local, []), 1, Guid.NewGuid(),
            new(new(Guid.NewGuid()), new(1), true), Kora.Core.Hosting.RequestOrigin.LocalUi, static () => true);
        missing.ViewModel.ProviderProfileModels.Should().BeEmpty();
        missing.ViewModel.ProviderProfileDraftStatus.Should().BeEmpty();
        missing.ViewModel.ProviderProfileConfigurationStatus.Should().Contain("unavailable");
        await missing.RunAsync("reset settings.providers.default-service");

        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.Invoking(model => model.SaveProviderServiceCommand.ExecuteAsync()).Should().ThrowAsync<InvalidOperationException>();
        await f.ViewModel.Invoking(model => model.SaveProviderProfileCommand.ExecuteAsync()).Should().ThrowAsync<InvalidOperationException>();
        await f.RunAsync("set settings.providers.default-service to Unknown");
        f.ViewModel.ResponseTitle.Should().Be("App provider scope or exact choice required.");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await f.ViewModel.ExecuteProviderProfileCommandAsync(new(AppearanceCommandOperation.Reset), SecurityAuditInitiator.TypedCommand,
            cancellationToken: cancelled.Token);
        f.ViewModel.ProviderProfileConfigurationStatus.Should().Contain("unconfirmed");
        f.ViewModel.Dispose();
        await f.ViewModel.ResetProviderServiceCommand.ExecuteAsync();
        f.ViewModel.CanChangeProviderProfile.Should().BeFalse();
        f.ProfilePreferences.Value.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DirectActivatedAppServiceWriteRetainsOriginalChannelAndCallRestrictions(bool protectedCall)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        f.Voice.DefaultMicrophoneId = "voice-fixture";
        await f.ViewModel.InitializeAsync();
        if (protectedCall) { f.CallState.SetState(CallState.Unknown); await f.Dispatcher.LastInvocation; }
        await f.ViewModel.ExecuteProviderProfileCommandAsync(new(AppearanceCommandOperation.Set, ProviderService.Claude),
            SecurityAuditInitiator.VoiceCommand, cancellationToken: TestContext.Current.CancellationToken);
        (f.ProfilePreferences.Value?.Service).Should().Be(protectedCall ? null : ProviderService.Claude);

    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AppProviderResultsPreserveAnAlreadySpeakingResponseAndExplicitFailures(bool fail)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var speaking = f.RunAsync("what power action is pending");
        await f.TextToSpeech.SpeakStarted.Task;
        var body = f.ViewModel.ResponseBody;
        if (fail) { f.ProfilePreferences.SaveFailure = new IOException("atomic failure"); }
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Claude);
        await f.ViewModel.SaveProviderServiceCommand.ExecuteAsync();
        // A typed command's exact readback goes to the transcript rather than replacing the spoken response.
        if (!fail)
        {
            await f.ViewModel.ExecuteProviderProfileCommandAsync(new(AppearanceCommandOperation.Get), SecurityAuditInitiator.TypedCommand,
                cancellationToken: TestContext.Current.CancellationToken);
            f.ViewModel.Transcript.Should().Contain("\"scope\":\"App default only");
        }
        f.TextToSpeech.SpeakGate.TrySetResult();
        await speaking;
        f.ViewModel.ResponseBody.Should().Be(body);
        if (fail) { f.ViewModel.Transcript.Should().Contain("not confirmed"); }
    }

    [Theory]
    [InlineData("receipt")]
    [InlineData("disposed")]
    [InlineData("presentation")]
    [InlineData("no-subscriber")]
    public async Task AppProfilePresentationRechecksOwnershipAndDisposedWindow(string stage)
    {
        var f = new Fixture(subscribeToWindowActions: stage is not "no-subscriber", enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (string.Equals(args.PropertyName, nameof(f.ViewModel.ProviderServiceChoices), StringComparison.Ordinal))
            {
                if (stage is "receipt") { f.Session.IsUnlocked = false; }
                if (stage is "disposed") { f.ViewModel.Dispose(); }
            }
            if (stage is "presentation" && string.Equals(args.PropertyName, nameof(f.ViewModel.ResponseBody), StringComparison.Ordinal))
            { f.Session.IsUnlocked = false; }
        };
        await f.RunAsync("get settings.providers.profile");
        f.ProfilePreferences.Value.Should().BeNull();

    }

    [Fact]
    public async Task OversizedCompleteCataloguePresentationFailsExplicitlyRatherThanTruncatingChoices()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.LargeCatalogue = true;
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("list app provider settings");
        f.ViewModel.ResponseTitle.Should().Be("App provider configuration not confirmed.");
        f.ViewModel.ResponseBody.Should().Contain("64 KiB");
        f.ProfilePreferences.Writes.Should().Be(0);

    }

    [Fact]
    public async Task ServiceDraftSwitchReplacesItsExactDependentChoicesWithoutErasingOrSavingOtherServices()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        var model = f.ViewModel.ProviderProfileModels[0];
        f.ViewModel.SelectedProviderProfileModel = model;
        f.ViewModel.ProviderProfileDraftStatus.Should().Be("Choose a thinking level and conversation size to use " + model.Label
            + " for new chats.");
        f.ViewModel.SelectedProviderContext = model.Context[0];
        f.ViewModel.ProviderProfileDraftStatus.Should().Be("Choose a thinking level to use " + model.Label + " for new chats.");
        f.ViewModel.SelectedProviderContext = null;
        f.ViewModel.SelectedProviderReasoning = model.Reasoning[0];
        f.ViewModel.ProviderProfileDraftStatus.Should().Be("Choose a conversation size to use " + model.Label + " for new chats.");
        f.ViewModel.SelectedProviderContext = model.Context[0];
        f.ViewModel.ProviderProfileDraftStatus.Should().BeEmpty("a complete choice has nothing left to choose");
        f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Claude);
        f.ProfilePreferences.Value.Should().BeNull();
        f.ViewModel.SelectedProviderProfileModel.Should().BeNull();
        f.ViewModel.SelectedProviderReasoning.Should().BeNull();
        f.ViewModel.SelectedProviderContext.Should().BeNull();
        f.ViewModel.CanSaveProviderProfile.Should().BeFalse();
        model = f.ViewModel.ProviderProfileModels[0];
        f.ViewModel.SelectedProviderProfileModel = model;
        f.ViewModel.SelectedProviderReasoning = model.Reasoning[0];
        f.ViewModel.SelectedProviderContext = model.Context[0];
        await f.ViewModel.SaveProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Value!.Service.Should().Be(ProviderService.Claude);
        f.ProfilePreferences.Value.For(ProviderService.Claude).Should().NotBeNull();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        f.ViewModel.ProviderProfileDraftStatus.Should().BeEmpty("the page shows the saved choice, which needs nothing more");
        await f.ViewModel.ResetProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Value.For(ProviderService.Claude).Should().BeNull();
        f.ViewModel.SelectedProviderServiceChoice = null;
        f.ViewModel.CanSaveProviderService.Should().BeFalse();
        f.ViewModel.ProviderProfileDraftStatus.Should().BeEmpty();
        f.ViewModel.SelectedProviderServiceChoice = new(new(ProviderService.Local, []), 1, Guid.NewGuid(),
            new(new(Guid.NewGuid()), new(1), true), Kora.Core.Hosting.RequestOrigin.LocalUi, static () => true);
        f.ViewModel.CanSaveProviderService.Should().BeFalse();
    }
}
