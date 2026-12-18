using System.Reflection;

using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.NativeUxFixture;
using Kora.Application.Configuration;
using Kora.Application.Voice;
using Kora.Core.Communication;
using Kora.Core.Voice;
using Kora.Core.Providers;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Controls;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SettingsChoiceLoadingTests
{
    [Fact]
    public async Task EmptyModelsOverviewKeepsSetupDiscoverableWithoutBlankModelLists()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                browser.ShowFilter("Models");
                var page = browser.SelectedItem!;
                page.Header.Should().Be("Models");
                browser.Items.Should().NotContain(item => item.Header == "Providers");
                browser.IsSettingVisible("settings.providers.profile").Should().BeTrue();
                browser.IsSettingVisible("settings.models.hosted-enabled").Should().BeTrue();
                browser.IsSettingVisible("settings.models.claude.account").Should().BeFalse();
                browser.IsSettingVisible("settings.models.github-copilot.account").Should().BeFalse();
                browser.IsSettingVisible("settings.models.local-enabled").Should().BeFalse();
                window.FindControl<Expander>("DefaultModelChooser")!.IsVisible.Should().BeFalse();
                foreach (var (title, id) in new[]
                {
                    ("GitHub Copilot", "settings.models.github-copilot.account"),
                    ("Claude", "settings.models.claude.account"),
                    ("Codex", "settings.models.codex.availability"),
                    ("Ollama", "settings.models.local-enabled"),
                })
                {
                    browser.ShowGroup(page, title);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    browser.IsSettingVisible(id).Should().BeTrue(title);
                    browser.IsSettingVisible("settings.providers.profile").Should().BeFalse();
                    browser.IsSettingVisible("settings.models.claude-reply-size").Should().BeFalse();
                    window.GetVisualDescendants().OfType<ModelPickerList>().Should().NotContain(list => list.IsEffectivelyVisible);
                }
                browser.ShowFilter("settings.models.github-copilot");
                window.FindControl<StackPanel>("CopilotDetails")!.IsEffectivelyVisible.Should().BeTrue();
                browser.ShowFilter("settings.providers");
                browser.SelectedItem.Should().BeSameAs(page);
                browser.IsSettingVisible("settings.providers.default-mode").Should().BeTrue();
                browser.ShowFilter("settings.models.claude-reply-size");
                browser.MatchCount.Should().Be(1);
                browser.IsSettingVisible("settings.models.claude-reply-size").Should().BeTrue();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task ActualSettingsModelRowsSwitchProvidersAfterPinningAndCachePublicationWithoutIncidentalDefaultWrites()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var preferences = new BrowserPreferences();
            var source = new BrowserCatalogue(f.Time);
            await using var cache = new ProviderCatalogueRefreshService(source, f.Time, NullLogger<ProviderCatalogueRefreshService>.Instance);
            cache.BindAdmission(static () => new(true, new(true, true)), static _ => true);
            var configuration = new ProviderProfileConfigurationService(preferences, cache, admission, f.Audit, f.Time);
            await f.InitializeAsync(null, providerProfileConfiguration: configuration);
            f.Main.LocalModelsEnabled = true;
            f.Main.HostedModelsEnabled = true;
            await f.Main.PreferenceUpdate;
            f.Main.BindPinnedModels(new(new LocalPinnedModelPreferences(f), NullLogger<PinnedModelService>.Instance));
            f.Main.BindProviderCatalogueLifecycle(cache);
            await cache.StartAsync(f.Token);
            (await cache.WaitForMetadataAsync(f.Token)).Should().BeTrue();
            var calls = source.Calls;
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                window.Activate();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                window.View.ShowFilter("settings.providers");
                await window.View.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                source.Calls.Should().Be(calls, "opening Settings reads the cache, not the provider");
                preferences.Writes.Should().Be(0);
                preferences.Value!.Service.Should().Be(ProviderService.Unset);
                window.FindControl<ComboBox>("ProviderServiceSelector").Should().BeNull();
                var picker = window.FindControl<ModelPickerList>("ProviderModelPicker")!;
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                browser.ShowFilter("Models");
                browser.IsSettingVisible("settings.models.github-copilot.account").Should().BeTrue();
                browser.IsSettingVisible("settings.models.claude.account").Should().BeFalse();
                browser.IsSettingVisible("settings.models.ollama.models").Should().BeTrue();
                browser.ShowGroup(browser.SelectedItem!, "GitHub Copilot");
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var details = window.FindControl<StackPanel>("CopilotDetails")!;
                details.IsEffectivelyVisible.Should().BeTrue();
                details.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("model-row") && button.IsEffectivelyVisible)
                    .Should().ContainSingle().Which.DataContext.Should().BeOfType<Kora.Application.Presentation.ChatModelRow>()
                    .Which.Service.Should().Be(ProviderService.Copilot);
                source.Calls.Should().Be(calls);
                var check = window.FindControl<MenuItem>("RefreshCopilot")!;
                await ((AsyncCommand)check.Command!).ExecuteAsync();
                Dispatcher.UIThread.RunJobs();
                source.Calls.Should().Be(calls + 1);
                source.LastService.Should().Be(ProviderService.Copilot);
                preferences.Writes.Should().Be(0);
                f.Main.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Unset);
                browser.ShowGroup(browser.SelectedItem!, "Default model");
                var chooser = window.FindControl<Expander>("DefaultModelChooser")!;
                Button Row(ProviderService service) => picker.GetVisualDescendants().OfType<Button>().Single(button =>
                    button.IsEffectivelyVisible && button.Classes.Contains("model-row")
                    && button.DataContext is Kora.Application.Presentation.ChatModelRow row && row.Service == service);
                var writes = 0;
                foreach (var service in new[] { ProviderService.Copilot, ProviderService.Local, ProviderService.Copilot, ProviderService.Local })
                {
                    chooser.IsExpanded = true;
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    var matchingPins = picker.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Where(button =>
                        button.IsEffectivelyVisible && button.Classes.Contains("model-pin")
                        && button.DataContext is Kora.Application.Presentation.ChatModelRow row && row.Service == service).ToArray();
                    matchingPins.Should().ContainSingle("service " + service + ", writes " + writes + ", groups "
                        + string.Join("; ", f.Main.ProviderModelGroups.Select(group => group.Title + ": " + group.Rows.Count + " " + group.Status))
                        + ", execution " + f.Main.CanObserveChatModelExecution + "/" + f.Main.LocalModelsEnabled + "/" + f.Main.HostedModelsEnabled
                        + ", cache " + string.Join("; ", cache.Get().Observation.Catalogues.Select(item => item.Service + ":" + item.Status))
                        + ", status " + f.Main.ProviderProfileConfigurationStatus);
                    var pin = matchingPins.Single();
                    pin.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Primitives.ToggleButton.ClickEvent));
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    preferences.Writes.Should().Be(writes);
                    source.Revision++;
                    await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                        () => cache.RefreshAsync(service, static () => true, f.Token));
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    preferences.Writes.Should().Be(writes, "cache publication and pin rebinding cannot apply a setting");
                    var row = Row(service);
                    row.Focus().Should().BeTrue();
                    window.KeyPress(Key.Space, Avalonia.Input.RawInputModifiers.None, PhysicalKey.Space, " ");
                    window.KeyRelease(Key.Space, Avalonia.Input.RawInputModifiers.None, PhysicalKey.Space, " ");
                    await window.View.ProviderModelOperation;
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    preferences.Writes.Should().Be(++writes, f.Main.ProviderProfileDraftStatus + " / " + f.Main.ResponseTitle + " / " + f.Main.ResponseBody);
                    preferences.Value.Service.Should().Be(service);
                    preferences.Value.For(service)!.ModelBinding.Should().Be(Kora.Testing.TestModelBindings.For("same-model"));
                    (f.Main.LocalModelsEnabled, f.Main.HostedModelsEnabled).Should().Be((true, true));
                }
                f.Main.ProviderModelGroups.Single(group => group.Service == ProviderService.Claude).Status.Should().Contain("Sign in under Models");
                f.Main.ProviderModelGroups.Single(group => group.Service == ProviderService.Codex).Status.Should().Contain("Not supported");
                f.Main.ProviderModelGroups.SelectMany(group => group.Rows).Should().OnlyContain(row =>
                    row.Service == ProviderService.Local || row.Service == ProviderService.Copilot);
                source.ClaudeSignedIn = true;
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                    () => cache.RefreshAsync(ProviderService.Claude, static () => true, f.Token));
                Dispatcher.UIThread.RunJobs();
                f.Main.ProviderModelGroups.Single(group => group.Service == ProviderService.Claude).Rows.Should()
                    .ContainSingle().Which.Enabled.Should().BeTrue("the account owner's newly published current metadata enables the row");
                preferences.Writes.Should().Be(writes, "sign-in metadata never selects the service");
                f.Main.ProviderServiceChoices.Should().HaveCount(5, "canonical service/reset and typed routes remain available internally");
                browser.ShowFilter("Models");
                browser.IsSettingVisible("settings.models.claude.account").Should().BeTrue();
                f.Main.HostedModelsEnabled = false;
                await f.Main.PreferenceUpdate;
                Dispatcher.UIThread.RunJobs();
                browser.IsSettingVisible("settings.models.github-copilot.account").Should().BeFalse();
                browser.IsSettingVisible("settings.models.claude.account").Should().BeFalse();
                browser.IsSettingVisible("settings.models.ollama.models").Should().BeTrue();
                f.Main.LocalModelsEnabled = false;
                await f.Main.PreferenceUpdate;
                Dispatcher.UIThread.RunJobs();
                browser.IsSettingVisible("settings.models.local-enabled").Should().BeTrue("a disabled saved default needs recovery");
                window.FindControl<TextBlock>("OllamaModelsStatus")!.Text.Should().Contain("turned off");
                preferences.Writes.Should().Be(writes);
            }
            finally { window.Close(); }
        });
    }

    private sealed class BrowserPreferences : IProviderProfilePreferences
    {
        public ProviderProfilePreferences? Value { get; private set; } = new(ProviderService.Unset, []);
        public int Writes { get; private set; }
        public ProviderProfilePreferences? Load() => Value;
        public ProviderProfilePreferences? ReadBack() => Value;
        public void BeginWrite() { }
        public void Save(ProviderProfilePreferences preferences) { Value = preferences; Writes++; }
        public void ConfirmWrite() { }
    }

    private sealed class BrowserCatalogue(TimeProvider time) : IProviderCapabilityRefresh
    {
        internal int Calls { get; private set; }
        internal ProviderService LastService { get; private set; }
        internal long Revision { get; set; } = 1;
        internal bool ClaudeSignedIn { get; set; }
        public Task<ProviderCatalogueObservation> RefreshAsync(ProviderService service, Func<bool> admitted, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            admitted().Should().BeTrue();
            Calls++;
            LastService = service;
            var now = time.GetUtcNow();
            return Task.FromResult(new ProviderCatalogueObservation(LocalProviderInstallation.Installed,
                Enum.GetValues<ProviderService>().Where(item => item != ProviderService.Unset).Select(item =>
                {
                    var status = item is ProviderService.Local or ProviderService.Copilot || item == ProviderService.Claude && ClaudeSignedIn ? ProviderCatalogueStatus.Current
                        : item == ProviderService.Claude ? ProviderCatalogueStatus.AuthenticationRequired : ProviderCatalogueStatus.Unavailable;
                    var selection = ModelProviderSelection.OllamaCandidate with
                    { Provider = item switch { ProviderService.Local => ModelProviderIdentity.Ollama, ProviderService.Claude => ModelProviderIdentity.Claude,
                        _ => ModelProviderIdentity.Copilot }, Revision = new(Revision) };
                    return new ProviderCapabilityCatalogue(item, status, status == ProviderCatalogueStatus.Current ? new("account") : null,
                        new(Revision), now.AddMinutes(-1), now.AddMinutes(10), status != ProviderCatalogueStatus.Current ? [] :
                        [new(new("same-model"), "Same model name", selection, [new(new("effort"), "Provider managed", true)],
                            [new(new("context"), "Provider managed", true)], Kora.Testing.TestModelBindings.For("same-model"))]);
                }).ToArray()));
        }
    }

    [Fact]
    public async Task Showing_settings_loads_caption_choices_and_shows_saved_mode_and_placement()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await f.InitializeAsync();
            f.Main.SpeechTextChoices.Should().BeEmpty();
            f.Main.SpeechCaptionOptionChoices.Should().BeEmpty();
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            f.Main.ShowSettings();
            var view = controller.CurrentView!;
            view.ShowSection(Kora.Application.Presentation.SettingsSection.Responses);
            var mode = Choice(view, "Speech caption mode");
            var placement = Choice(view, "Caption position");
            await WaitForChoicesAsync(mode, placement);

            mode.ItemCount.Should().Be(f.Main.SpeechTextChoices.Count).And.BePositive();
            mode.SelectedItem.Should().NotBeNull().And.BeSameAs(f.Main.SelectedSpeechTextChoice);
            f.Main.SelectedSpeechTextChoice!.Mode.Should().Be(SpeechTextMode.CurrentUtterance);
            placement.ItemCount.Should().Be(f.Main.CaptionPlacementChoices.Count).And.BePositive();
            placement.SelectedItem.Should().NotBeNull().And.BeSameAs(f.Main.SelectedCaptionPlacementChoice);
            f.Main.SelectedCaptionPlacementChoice!.CaptionValue.Should().Be(new SpeechCaptionValue.Placement(SpeechCaptionPlacement.TopLeft));
            mode.IsDropDownOpen.Should().BeFalse();
            placement.IsDropDownOpen.Should().BeFalse();
        });
    }

    [Fact]
    public async Task Showing_settings_loads_in_call_feedback_choices_and_shows_saved_mode()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var preferences = new LocalInCallFeedbackPreferences(f);
            preferences.Save(InCallFeedbackMode.Both);
            var configuration = new InCallFeedbackConfigurationService(preferences, admission, f.Audit,
                f.SilentSpeech!, NullLogger<InCallFeedbackConfigurationService>.Instance);
            await f.InitializeAsync(null, inCallFeedbackConfiguration: configuration);
            f.Main.InCallFeedbackChoices.Should().BeEmpty();
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            f.Main.ShowSettings();
            var view = controller.CurrentView!;
            view.ShowSection(Kora.Application.Presentation.SettingsSection.Calls);
            var choice = Choice(view, "Response mode during calls");
            await WaitForChoicesAsync(choice);

            choice.ItemCount.Should().Be(f.Main.InCallFeedbackChoices.Count).And.BePositive();
            choice.SelectedItem.Should().NotBeNull().And.BeSameAs(f.Main.SelectedInCallFeedbackChoice);
            f.Main.SelectedInCallFeedbackChoice!.Mode.Should().Be(InCallFeedbackMode.Both);
            choice.IsDropDownOpen.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData("settings.appearance.theme-and-reading.theme")]
    [InlineData("settings.responses.presentation.speech-text")]
    [InlineData("settings.calls.output.feedback-mode")]
    public async Task Settings_cards_keep_text_and_controls_readable_when_the_workbench_narrows(string id)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory);
            await f.InitializeAsync();
            var owner = new Window { Width = 1040, Height = 760 };
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            controller.BindWorkbench(() => owner, view => { owner.Content = view; owner.Show(); });
            try
            {
                f.Main.ShowSettings();
                var view = controller.CurrentView!;
                view.ShowFilter(id);
                var card = view.GetLogicalDescendants().OfType<Border>()
                    .Single(control => SettingsSearch.GetId(control).Split(' ').Contains(id));
                var grid = (Grid)card.Child!;
                var title = grid.Children.OfType<TextBlock>().Single(control => control.Classes.Contains("settings-title"));
                var description = grid.Children.Single(control => Grid.GetColumn(control) == 0 && Grid.GetRow(control) == 1);
                var input = grid.Children.Single(control => Grid.GetColumn(control) == 1);
                var cog = grid.Children.OfType<SettingActionsButton>().Single();
                var originalInputRow = Grid.GetRow(input);
                owner.UpdateLayout();
                input.Bounds.Width.Should().Be(300);
                var normalTitleWidth = title.Bounds.Width;
                var normalDescriptionWidth = description.Bounds.Width;

                owner.Width = 560;
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
                title.Bounds.Width.Should().BeGreaterThanOrEqualTo(280);
                description.Bounds.Width.Should().BeGreaterThanOrEqualTo(280);
                input.Bounds.Top.Should().BeGreaterThanOrEqualTo(description.Bounds.Bottom);
                foreach (var control in new Control[] { title, description, input, cog })
                {
                    control.Bounds.Left.Should().BeGreaterThanOrEqualTo(0);
                    control.Bounds.Right.Should().BeLessThanOrEqualTo(grid.Bounds.Width);
                    control.Bounds.Bottom.Should().BeLessThanOrEqualTo(grid.Bounds.Height);
                }
                input.Bounds.Intersects(cog.Bounds).Should().BeFalse();
                AutomationProperties.GetName(Choice(view, id is "settings.appearance.theme-and-reading.theme" ? "Application theme"
                    : id is "settings.responses.presentation.speech-text" ? "Speech caption mode" : "Response mode during calls"))
                    .Should().NotBeNullOrWhiteSpace();

                owner.Width = 1040;
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
                grid.ColumnDefinitions[1].Width.Value.Should().Be(300,
                    $"the restored card width is {grid.Bounds.Width} and browser width is {view.Bounds.Width}");
                input.Bounds.Width.Should().Be(300);
                Grid.GetRow(input).Should().Be(originalInputRow);
                title.Bounds.Width.Should().Be(normalTitleWidth);
                description.Bounds.Width.Should().Be(normalDescriptionWidth);
            }
            finally { owner.Close(); }
        });
    }

    private static ComboBox Choice(SettingsView view, string name) => view.GetLogicalDescendants()
        .OfType<ComboBox>().Single(control => string.Equals(AutomationProperties.GetName(control), name, StringComparison.Ordinal));

    private static async Task WaitForChoicesAsync(params ComboBox[] choices)
    {
        for (var attempt = 0; attempt < 500 && choices.Any(choice => choice.SelectedItem is null); attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task Showing_settings_loads_speaker_and_response_mode_choices_and_shows_the_saved_choice()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Environment.CurrentDirectory);
            await f.InitializeAsync(null, enableOutputChoices: true);
            f.Main.OutputDeviceChoices.Should().BeEmpty("startup only observes the speakers");
            f.Main.ResponseModeChoices.Should().BeEmpty();
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            f.Main.ShowSettings();
            var window = (SettingsWindow)typeof(SettingsWindowController)
                .GetField("window", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
            var speaker = window.FindControl<ComboBox>("SpeakerChoice")!;
            var responseMode = window.FindControl<ComboBox>("ResponseModeChoice")!;

            // Showing Settings starts the loads as local UI requests; they finish asynchronously.
            for (var attempt = 0; attempt < 500 && (speaker.SelectedItem is null || responseMode.SelectedItem is null); attempt++)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(10);
            }
            Dispatcher.UIThread.RunJobs();

            f.Main.OutputDeviceChoices.Should().NotBeEmpty("showing Settings loads the speakers without Refresh");
            speaker.ItemCount.Should().Be(f.Main.OutputDeviceChoices.Count);
            speaker.SelectedItem.Should().NotBeNull("the closed dropdown shows the saved speaker, not its placeholder")
                .And.BeSameAs(f.Main.SelectedOutputChoice);
            f.Main.SelectedOutputChoice!.Device.IsSystemDefault.Should().BeTrue();
            responseMode.ItemCount.Should().Be(f.Main.ResponseModeChoices.Count).And.BePositive();
            responseMode.SelectedItem.Should().NotBeNull("the closed dropdown shows the saved response mode")
                .And.BeSameAs(f.Main.SelectedResponseModeChoice);
        });
    }
}
