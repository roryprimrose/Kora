using System.Reflection;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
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
using Kora.Windows.IntegrationTests.Dependencies;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SettingsChoiceLoadingTests
{
    private static readonly string[] NewChatQueries =
        ["Default model", "settings.models.default-model", "settings.models.for-new-chats", "For new chats"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenReadinessFromUnavailableModelsShowsTheReadinessPageInTheSameWorkbench(bool ollamaWithoutDefault)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var preferences = new BrowserPreferences(ollamaWithoutDefault ? ProviderService.Unset : ProviderService.Copilot);
            var source = new BrowserCatalogue(f.Time) { CopilotUnavailable = true };
            await using var cache = new ProviderCatalogueRefreshService(source, f.Time, NullLogger<ProviderCatalogueRefreshService>.Instance);
            cache.BindAdmission(static () => new(true, new(true, true)), static _ => true);
            var configuration = new ProviderProfileConfigurationService(preferences, cache, admission, f.Audit, f.Time);
            await f.InitializeAsync(null, modelProbe: new LocalReadyProbe(), providerProfileConfiguration: configuration);
            f.Main.HostedModelsEnabled = true;
            await f.Main.PreferenceUpdate;
            f.Main.BindProviderCatalogueLifecycle(cache);
            await cache.StartAsync(f.Token);
            (await cache.WaitForMetadataAsync(f.Token)).Should().BeTrue();
            var calls = source.Calls;
            var window = new ResponseWindow(f.Main);
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            controller.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            try
            {
                f.Main.ShowSettings();
                HeadlessSession.SetActivation(window, true);
                var view = controller.CurrentView!;
                var browser = view.FindControl<SettingsBrowser>("SettingsTabs")!;
                if (ollamaWithoutDefault) { browser.ShowGroup(view.FindControl<SettingsPage>("ProvidersTab")!, "Ollama"); }
                else { browser.SelectedItem = view.FindControl<SettingsPage>("ProvidersTab"); }
                await view.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var link = view.GetVisualDescendants().OfType<HyperlinkButton>().Single(button =>
                    button.IsEffectivelyVisible && AutomationProperties.GetName(button) is "Open readiness settings");
                var feedback = link.FindAncestorOfType<FeedbackActionsView>()!;
                link.BringIntoView();
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                link.IsEffectivelyEnabled.Should().BeTrue();
                var click = link.TranslatePoint(new Point(link.Bounds.Width / 2, link.Bounds.Height / 2), window)!.Value;
                window.MouseDown(click, MouseButton.Left);
                window.MouseUp(click, MouseButton.Left);
                await feedback.WhenIdleAsync();
                Dispatcher.UIThread.RunJobs();
                await WaitForReadinessAsync(f);
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                browser.SelectedItem?.Name.Should().Be("ReadinessTab");
                ReferenceEquals(window.PresentedHostedView, view).Should().BeTrue();
                view.IsNativePresented.Should().BeTrue();
                browser.IsSettingVisible("settings.providers.profile").Should().BeFalse();
                var heading = view.FindControl<SettingsPage>("ReadinessTab")!.GetVisualDescendants()
                    .OfType<TextBlock>().Single(text => text.Text is "Synthetic Ollama");
                heading.IsEffectivelyVisible.Should().BeTrue();
                var point = heading.TranslatePoint(new Point(4, 4), window)!.Value;
                ReferenceEquals(window.InputHitTest(point), heading).Should().BeTrue();
                source.Calls.Should().Be(calls);
                preferences.Writes.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    private sealed class LocalReadyProbe : ISetupDependencyProbe
    {
        public string TaskId => "local.inference";
        public string TaskName => "Synthetic Ollama";
        public ValueTask<DependencyStatus> ProbeAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(new DependencyStatus(TaskId, TaskName, DependencyReadiness.Ready, "Local model installed."));
    }

    [Fact]
    public async Task ReadinessKeepsStatusAlignedWithAndWithoutActionsAndWrappedPaths()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await f.InitializeAsync(null, modelProbe: new LocalReadyProbe());
            var owner = new Window { Width = 1040, Height = 900 };
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            controller.BindWorkbench(() => owner, view => { owner.Content = view; owner.Show(); });
            try
            {
                f.Main.ShowSettings();
                var view = controller.CurrentView!;
                view.ShowReadiness();
                await WaitForReadinessAsync(f);
                f.Main.Dependencies.Add(new("fixture.setup.denied", "Synthetic PowerShell", DependencyReadiness.Ready, "Installed."));
                f.Main.Dependencies.Add(new("synthetic", "Other dependency", DependencyReadiness.NeedsConfiguration, "Check setup."));
                var path = "C:\\" + new string('a', 200) + "\\copilot.exe";
                f.Main.ApplyCopilotCliStatus(new("copilot.cli", "Synthetic CLI", DependencyReadiness.Ready, path));
                int[] widths = [1040, 560];
                foreach (var width in widths)
                {
                    owner.Width = width;
                    Dispatcher.UIThread.RunJobs();
                    owner.UpdateLayout();
                    using (owner.CaptureRenderedFrame()) { }
                    var text = view.FindControl<SettingsPage>("ReadinessTab")!.GetVisualDescendants()
                        .OfType<TextBlock>().Where(block => block.IsEffectivelyVisible).ToArray();
                    var labels = text.Where(block => block.Text is "Ready" or "Needs configuration").ToArray();
                    labels.Should().HaveCount(4);
                    var left = labels.Select(label => label.TranslatePoint(default, owner)!.Value.X).ToArray();
                    (left.Max() - left.Min()).Should().BeLessThanOrEqualTo(1);
                    var detail = text.Single(block => string.Equals(block.Text, path, StringComparison.Ordinal));
                    detail.TextLayout.TextLines.Count.Should().BeGreaterThan(1);
                    detail.TranslatePoint(new Point(detail.Bounds.Width, 0), owner)!.Value.X.Should().BeLessThan(left.Min());
                    view.FindControl<SettingActionsButton>("PowerShellActions")!.IsEffectivelyVisible.Should().BeTrue();
                    view.FindControl<SettingActionsButton>("CopilotCliActions")!.IsEffectivelyVisible.Should().BeFalse();
                }
            }
            finally { owner.Close(); }
        });
    }

    private static async Task WaitForReadinessAsync(NativeUxFixtureSession fixture)
    {
        var command = fixture.Main.RefreshCommand;
        if (command.CanExecute(null)) { return; }
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, EventArgs args)
        {
            if (command.CanExecute(null)) { ready.TrySetResult(); }
        }
        command.CanExecuteChanged += OnChanged;
        try { await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), fixture.Token); }
        finally { command.CanExecuteChanged -= OnChanged; }
    }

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
                browser.ShowGroup(page, "All chats");
                browser.IsSettingVisible("settings.models.hosted-enabled").Should().BeTrue();
                browser.IsSettingVisible("settings.providers.profile").Should().BeFalse();
                foreach (var alias in NewChatQueries)
                {
                    browser.ShowFilter(alias);
                    browser.IsSettingVisible("settings.providers.profile").Should().BeTrue(alias);
                    browser.IsSettingVisible("settings.models.hosted-enabled").Should().BeFalse(alias);
                    browser.IsSettingVisible("settings.models.github-copilot.account").Should().BeFalse(alias);
                }
                foreach (var (title, id) in new[]
                {
                    ("GitHub Copilot", "settings.models.github-copilot.account"),
                    ("Claude", "settings.models.claude.account"),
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
                browser.ShowFilter("settings.models.codex");
                browser.MatchCount.Should().Be(0);
                browser.ShowFilter("settings.models.codex.availability");
                browser.MatchCount.Should().Be(0);
                browser.ShowFilter("Codex");
                browser.MatchCount.Should().Be(0);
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
    public async Task Settings_warnings_follow_matching_sections_without_changing_selection_or_search()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, syntheticVoice: true);
            await f.InitializeAsync();
            f.Main.BindVoiceOwnershipGate(static () => true);
            await f.Main.SetVoiceConsentAsync(true);
            f.Main.HostedModelsEnabled = true;
            await f.Main.PreferenceUpdate;
            var window = new ResponseWindow(f.Main);
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            controller.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            try
            {
                f.Main.ShowSettings();
                HeadlessSession.SetActivation(window, true);
                var browser = controller.CurrentView!.FindControl<SettingsBrowser>("SettingsTabs")!;
                var all = browser.SectionTree.Items.Cast<TreeViewItem>().Single();
                var speech = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Speech & audio");
                var models = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Models");
                var rail = window.FindControl<Button>("SettingsActivity")!;
                var badge = window.FindControl<Avalonia.Controls.Shapes.Ellipse>("SettingsWarningBadge")!;
                CheckWarnings();
                badge.IsVisible.Should().BeFalse();
                f.Main.PublishCopilotAccount(true, "Saved.", renewalRefused: true);
                CheckWarnings("All settings", "Models");
                badge.IsEffectivelyVisible.Should().BeTrue();
                ControlAutomationPeer.CreatePeerForElement(rail)!.GetName().Should().Contain("needs attention");
                models.IsExpanded.Should().BeFalse();
                models.IsExpanded = true;
                f.Voice.SyntheticMicrophoneRemoved = true;
                await f.Main.RefreshMicrophonesAsync();
                CheckWarnings("All settings", "Speech & audio", "Models", "GitHub Copilot");
                speech.IsExpanded.Should().BeFalse();
                speech.IsExpanded = true;
                CheckWarnings("All settings", "Speech & audio", "Input", "Models", "GitHub Copilot");

                browser.ShowFilter("settings.models.github-copilot.account");
                CheckWarnings("All settings", "Models", "GitHub Copilot");
                f.Main.PublishCopilotAccount(true, "Signed in.");
                CheckWarnings();
                browser.Filter.Should().Be("settings.models.github-copilot.account");
                browser.MatchCount.Should().Be(1);
                browser.SearchField.IsFocused.Should().BeTrue();
                browser.SectionTree.SelectedItem.Should().BeSameAs(all);
                badge.IsVisible.Should().BeTrue("the microphone is still unavailable");
                browser.Filter = string.Empty;
                CheckWarnings("All settings", "Speech & audio", "Input");
                f.Voice.SyntheticMicrophoneRemoved = false;
                await f.Main.RefreshMicrophonesAsync();
                CheckWarnings();
                badge.IsVisible.Should().BeFalse();
                ControlAutomationPeer.CreatePeerForElement(rail)!.GetName().Should().Be("Settings workbench view");

                void CheckWarnings(params string[] expected)
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    using (window.CaptureRenderedFrame()) { }
                    var nodes = browser.SectionTree.GetVisualDescendants().OfType<TreeViewItem>()
                        .Where(node => node.IsEffectivelyVisible).ToArray();
                    var markers = browser.SectionTree.GetVisualDescendants().OfType<TextBlock>()
                        .Where(text => text.IsEffectivelyVisible && text.Text is "!").ToArray();
                    markers.Select(text => text.FindAncestorOfType<TreeViewItem>()!.Header).Should().BeEquivalentTo(expected);
                    foreach (var node in nodes)
                    {
                        var title = (string)node.Header!;
                        ControlAutomationPeer.CreatePeerForElement(node)!.GetName().Should().Be(
                            expected.Contains(title, StringComparer.Ordinal) ? title + ", needs attention" : title);
                    }
                }
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Copilot_refusal_uses_one_click_and_an_unattended_code_expires_without_a_second_prompt()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var now = f.Time.GetUtcNow();
            var account = new CopilotAccountBrokerTests.Fixture
            {
                Saved = new("ghu_old", "selected-user", now, "ghr_old", now.AddDays(5)),
                ApprovalExpiresAt = now.AddDays(1),
                Refresh = """{"error":"incorrect_client_credentials"}""",
            };
            account.Time.Now = now;
            await using var broker = account.Create();
            var preferences = new BrowserPreferences();
            var source = new BrowserCatalogue(account.Time)
            {
                CopilotUnavailable = true,
                BeforeCheck = async service =>
                {
                    if (service == ProviderService.Copilot)
                    { await broker.RefreshCatalogueFromOwnedHostAsync(static () => true, f.Token); }
                },
                CopilotCatalogue = broker.ReadCurrent,
            };
            await using var cache = new ProviderCatalogueRefreshService(source, account.Time, NullLogger<ProviderCatalogueRefreshService>.Instance);
            cache.BindAdmission(static () => new(true, new(true, true)), static _ => true);
            await f.InitializeAsync(null, providerProfileConfiguration:
                new ProviderProfileConfigurationService(preferences, cache, admission, f.Audit, account.Time));
            f.Main.HostedModelsEnabled = true;
            await f.Main.PreferenceUpdate;
            f.Main.BindProviderCatalogueLifecycle(cache);
            var pins = new PinnedModelService(new LocalPinnedModelPreferences(f), NullLogger<PinnedModelService>.Instance);
            pins.Pin(ProviderService.Copilot, new("model-1"));
            pins.Pin(ProviderService.Copilot, new("model-2"));
            f.Main.BindPinnedModels(pins);
            broker.StatusChanged += (_, _) => App.RevalidateCatalogueAccount(cache, ProviderService.Copilot, broker.ReadCurrent());
            await cache.StartAsync(f.Token);
            (await cache.WaitForMetadataAsync(f.Token)).Should().BeTrue();
            cache.Get().For(ProviderService.Copilot).Phase.Should().Be(ProviderCatalogueRefreshPhase.Failed);
            using var controller = new CopilotAccountWindowController(f.Main, broker, admission,
                NullLogger<CopilotAccountWindowController>.Instance);
            f.Main.ApplyCopilotCliStatus(new("copilot.cli", "Synthetic CLI", DependencyReadiness.Ready, "Installed."));
            var window = new SettingsWindow(f.Main);
            controller.BindSettingsHost(() => window.View);
            try
            {
                window.Show();
                window.Activate();
                Dispatcher.UIThread.RunJobs();
                window.View.ShowFilter("settings.models.github-copilot.account");
                await window.View.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                (await cache.WaitForMetadataAsync(f.Token)).Should().BeTrue();
                Dispatcher.UIThread.RunJobs();
                var warning = window.FindControl<TextBlock>("CopilotAccountLabel")!;
                warning.IsEffectivelyVisible.Should().BeTrue();
                warning.Text.Should().Be("GitHub is not signed in.");
                window.FindControl<TextBlock>("CopilotModelsStatus")!.IsEffectivelyVisible.Should().BeFalse();
                var accountRow = window.FindControl<Grid>("CopilotAccountRow")!;
                var details = window.FindControl<StackPanel>("CopilotDetails")!;
                details.GetVisualDescendants().OfType<ModelPickerList>().Single().IsEffectivelyVisible.Should().BeFalse();
                details.GetVisualDescendants().OfType<TextBlock>().Where(item => item.IsEffectivelyVisible)
                    .Select(item => item.Text).Should().Equal("GitHub is not signed in.", "Sign in with GitHub");
                var accountButton = window.FindControl<Button>("CopilotAccountButton")!;
                accountButton.IsEffectivelyEnabled.Should().BeTrue();
                accountButton.Content.Should().Be("Sign in with GitHub");
                ControlAutomationPeer.CreatePeerForElement(accountButton)!.GetName().Should().Be("Sign in with GitHub");
                var priorRequests = account.GitHub.Count;
                var previous = account.Saved;
                previous.Should().NotBeNull();
                account.CredentialWrites.Should().Be(0);
                account.CredentialDeletes.Should().Be(0);
                account.FailWrite = entry => entry.ActionId is "model.copilot.sign-out"
                    && entry.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Requested;
                accountButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                account.Saved.Should().BeSameAs(previous);
                account.CredentialDeletes.Should().Be(0);
                account.GitHub.Should().HaveCount(priorRequests);
                accountRow.IsEffectivelyVisible.Should().BeTrue();
                account.FailWrite = null;
                var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var expire = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                account.WaitForPoll = (_, token) =>
                {
                    waiting.TrySetResult();
                    return expire.Task.WaitAsync(token);
                };
                accountButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await waiting.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                accountRow.IsEffectivelyVisible.Should().BeFalse();
                account.CredentialDeletes.Should().Be(1);
                account.Saved.Should().BeNull();
                account.GitHub.Should().HaveCount(priorRequests + 1);
                var panel = controller.PresentedInline!;
                panel.Parent.Should().BeSameAs(window.View.CopilotSignInPanel);
                panel.GetVisualDescendants().OfType<Button>().Where(item => item.IsEffectivelyVisible)
                    .Select(item => item.Content).Should().Equal("Copy code", "Open GitHub");
                var code = panel.GetVisualDescendants().OfType<SelectableTextBlock>().Single();
                code.Text.Should().Be("ABCD-1234");
                account.Time.Now += TimeSpan.FromMinutes(15);
                expire.SetResult();
                await Assert.ThrowsAsync<TimeoutException>(() => controller.Operation);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                code.Text.Should().BeNullOrEmpty();
                code.IsVisible.Should().BeFalse();
                panel.GetVisualDescendants().OfType<Button>().Should().NotContain(item => item.IsEffectivelyVisible);
                account.GitHub.Should().HaveCount(priorRequests + 1, "an expired code cannot be polled");
                account.CredentialWrites.Should().Be(0);
                accountRow.IsEffectivelyVisible.Should().BeTrue();
                accountButton.IsEffectivelyEnabled.Should().BeTrue();
                accountButton.Content.Should().Be("Sign in with GitHub");
                account.WaitForPoll = null;
                accountButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await controller.Operation;
                (await cache.WaitForMetadataAsync(f.Token)).Should().BeTrue();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                account.CredentialDeletes.Should().Be(1);
                account.CredentialWrites.Should().Be(1);
                account.GitHub.Should().HaveCount(priorRequests + 3);
                f.Main.CopilotRenewalRefused.Should().BeFalse();
                accountRow.IsEffectivelyVisible.Should().BeTrue();
                warning.Text.Should().NotBe("GitHub is not signed in.");
                accountButton.Content.Should().Be("Sign out");
                accountRow.GetVisualDescendants().OfType<TextBlock>().Should().Contain(block => block.IsEffectivelyVisible
                    && block.Text == "Signing out removes the sign-in from this PC and stops Copilot in all chats.");
                var rows = window.FindControl<StackPanel>("CopilotDetails")!.GetVisualDescendants().OfType<Button>()
                    .Where(button => button.Classes.Contains("model-row") && button.IsEffectivelyVisible)
                    .Select(button => button.DataContext.Should().BeOfType<Kora.Application.Presentation.ChatModelRow>().Which).ToArray();
                rows.Should().HaveCount(2).And.OnlyContain(row => row.Service == ProviderService.Copilot && row.IsPinned);
                rows.Single(row => row.Model is not null).Model!.Id.Value.Should().Be("model-1");
                var unavailable = rows.Single(row => row.Model is null);
                unavailable.PinnedId!.Value.Should().Be("model-2");
                unavailable.Enabled.Should().BeFalse();
                preferences.Writes.Should().Be(0);

                account.Time.Now += TimeSpan.FromHours(8);
                await Assert.ThrowsAsync<InvalidDataException>(() => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                    () => broker.RefreshAsync(static () => true, f.Token)));
                Dispatcher.UIThread.RunJobs();
                controller.PresentedInline.Should().BeNull("the previous model instructions no longer apply");
                warning.Text.Should().Be("GitHub is not signed in.");
                accountButton.Content.Should().Be("Sign in with GitHub");
                var requests = account.GitHub.Count;
                account.FailWrite = entry => entry.ActionId is "model.copilot.sign-out"
                    && entry.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded;
                accountButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                account.CredentialDeletes.Should().Be(2);
                account.GitHub.Should().HaveCount(requests, "unconfirmed removal cannot start another sign-in");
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
                f.Main.ProviderModelGroups.SelectMany(group => group.Rows).Select(row => row.Service)
                    .Should().BeEquivalentTo([ProviderService.Copilot, ProviderService.Local]);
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
                browser.ShowGroup(browser.SelectedItem!, "For new chats");
                var chooser = window.FindControl<Expander>("DefaultModelChooser")!;
                Button Row(ProviderService service) => picker.GetVisualDescendants().OfType<Button>().Single(button =>
                    button.IsEffectivelyVisible && button.Classes.Contains("model-row")
                    && button.DataContext is Kora.Application.Presentation.ChatModelRow row && row.Service == service);
                var writes = 0;
                foreach (var service in new[] { ProviderService.Copilot, ProviderService.Local, ProviderService.Copilot, ProviderService.Local })
                {
                    var previous = preferences.Value.Serialize();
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
                    preferences.Value.Serialize().Should().Be(previous, "browsing never changes the provider or model");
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
                    chooser.Header.Should().Be(Kora.Application.Presentation.SettingsText.Service(service) + " · "
                        + f.Main.SelectedProviderProfileModel!.Label);
                    (f.Main.LocalModelsEnabled, f.Main.HostedModelsEnabled).Should().Be((true, true));
                }
                f.Main.GetProviderModelGroups(f.Main.ProviderDisplay, string.Empty)
                    .Single(group => group.Service == ProviderService.Claude).Status.Should().Contain("Sign in under Models");
                f.Main.ProviderModelGroups.Should().NotContain(group => group.Service == ProviderService.Codex);
                f.Main.ProviderModelGroups.SelectMany(group => group.Rows).Should().OnlyContain(row =>
                    row.Service == ProviderService.Local || row.Service == ProviderService.Copilot);
                source.ClaudeSignedIn = true;
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                    () => cache.RefreshAsync(ProviderService.Claude, static () => true, f.Token));
                Dispatcher.UIThread.RunJobs();
                f.Main.GetProviderModelGroups(f.Main.ProviderDisplay, string.Empty)
                    .Single(group => group.Service == ProviderService.Claude).Rows.Should()
                    .ContainSingle().Which.Enabled.Should().BeTrue("the account owner's newly published current metadata enables the row");
                preferences.Writes.Should().Be(writes, "sign-in metadata never selects the service");
                f.Main.ProviderServiceChoices.Select(choice => choice.Service).Should()
                    .Equal(ProviderService.Unset, ProviderService.Local, ProviderService.Copilot, ProviderService.Claude);
                browser.ShowFilter("Models");
                // Returning to Models from a section prepares its choices again; model changes wait for that to finish.
                await window.View.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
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
                var saved = preferences.Value.For(ProviderService.Local);
                var clear = window.FindControl<MenuItem>("ClearDefaultModel")!;
                clear.IsVisible.Should().BeTrue();
                await ((AsyncCommand)clear.Command!).ExecuteAsync();
                Dispatcher.UIThread.RunJobs();
                preferences.Writes.Should().Be(writes + 1);
                preferences.Value.Service.Should().Be(ProviderService.Unset);
                preferences.Value.For(ProviderService.Local).Should().Be(saved);
                clear.IsVisible.Should().BeFalse();
                (f.Main.LocalModelsEnabled, f.Main.HostedModelsEnabled).Should().Be((false, false));
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(ProviderService.Local, "Ollama", "Ollama")]
    [InlineData(ProviderService.Copilot, "GitHub Copilot", "Copilot")]
    public async Task ServicePageChecksMissingModelsAndRecoversWithoutSelectingADefault(
        ProviderService service, string title, string prefix)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var preferences = new BrowserPreferences();
            var source = new BrowserCatalogue(f.Time) { LocalUnavailable = true, CopilotUnavailable = true };
            source.BeforeCheck = target => target == ProviderService.Copilot
                ? Task.FromException(new InvalidDataException("Synthetic private renewal failure")) : Task.CompletedTask;
            await using var cache = new ProviderCatalogueRefreshService(source, f.Time, NullLogger<ProviderCatalogueRefreshService>.Instance);
            var configuration = new ProviderProfileConfigurationService(preferences, cache, admission, f.Audit, f.Time);
            await f.InitializeAsync(null, modelProbe: new LocalReadyProbe(), providerProfileConfiguration: configuration);
            await f.Main.RefreshCommand.ExecuteAsync();
            f.Main.LocalModelDependency!.Readiness.Should().Be(DependencyReadiness.Ready);
            f.Main.LocalModelsEnabled = true;
            await f.Main.PreferenceUpdate;
            f.Main.HostedModelsEnabled = true;
            await f.Main.PreferenceUpdate;
            f.Main.LocalModelsEnabled.Should().BeTrue();
            f.Main.PublishCopilotAccount(true, "Signed in.");
            cache.BindAdmission(static () => new(true, new(true, true)), static _ => true);
            f.Main.BindProviderCatalogueLifecycle(cache);
            await cache.StartAsync(f.Token);
            (await cache.WaitForMetadataAsync(f.Token)).Should().BeTrue();
            await cache.PauseAndJoinAsync();
            cache.Resume();
            var calls = source.Calls;
            var window = new SettingsWindow(f.Main);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                window.Show();
                window.Activate();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var page = window.FindControl<SettingsPage>("ProvidersTab")!;
                browser.SelectedItem = page;
                await window.View.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var status = window.FindControl<TextBlock>(prefix + "ModelsStatus")!;
                var details = window.FindControl<StackPanel>(prefix + "Details")!;
                var picker = details.Children.OfType<ModelPickerList>().Single();
                var refresh = window.FindControl<MenuItem>("Refresh" + prefix)!;
                status.IsEffectivelyVisible.Should().BeTrue($"the enabled service is installed or signed in: {status.Text}, {cache.Get().Observation.Installation}");
                status.Text.Should().Contain(service == ProviderService.Local ? "couldn't verify" : "couldn't refresh")
                    .And.NotContain("No AI service is selected").And.NotContain("Synthetic private").And.NotContain("To install");
                f.Main.ProviderModelGroups.SelectMany(group => group.Rows).Should().NotContain(row => row.Enabled);
                source.Calls.Should().Be(calls, "the overview only reads cached metadata");

                if (service == ProviderService.Copilot)
                {
                    await ((AsyncCommand)refresh.Command!).ExecuteAsync();
                    Dispatcher.UIThread.RunJobs();
                    source.Calls.Should().Be(++calls, "re-reading the held profile must not retry the failed network request");
                    status.Text.Should().Contain("couldn't refresh GitHub Copilot").And.Contain("cause is unknown")
                        .And.NotContain("No AI service").And.NotContain("Synthetic private");
                    f.Main.IsCopilotSignedIn.Should().BeTrue();
                    f.Main.ProviderServiceChoices.Should().NotBeEmpty();
                    picker.IsEffectivelyVisible.Should().BeFalse();
                }

                if (service == ProviderService.Local) { f.Main.LocalModelsEnabled = false; }
                else { f.Main.HostedModelsEnabled = false; }
                await f.Main.PreferenceUpdate;
                browser.ShowGroup(page, title);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                refresh.IsEnabled.Should().BeFalse();
                status.Text.Should().Contain("turned off");
                source.Calls.Should().Be(calls, "disabled services must not be checked on page entry");
                browser.ShowGroup(page, "For new chats");
                if (service == ProviderService.Local) { f.Main.LocalModelsEnabled = true; }
                else { f.Main.HostedModelsEnabled = true; }
                await f.Main.PreferenceUpdate;
                configuration.HoldUnavailable();
                var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                source.BeforeCheck = target =>
                {
                    target.Should().Be(service);
                    entered.TrySetResult();
                    return release.Task;
                };
                browser.ShowGroup(page, title);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
                await window.View.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                status.Text.Should().Contain("Checking " + title);
                status.IsEffectivelyVisible.Should().BeTrue();
                picker.IsEffectivelyVisible.Should().BeFalse();
                refresh.IsEnabled.Should().BeFalse();
                browser.ShowGroup(page, "For new chats");
                browser.ShowGroup(page, title);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                source.Calls.Should().Be(calls + 1);
                source.LocalUnavailable = false;
                source.CopilotUnavailable = false;
                release.SetResult();
                (await cache.WaitForMetadataAsync(f.Token)).Should().BeTrue();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                status.Text.Should().Contain("1 model available").And.Contain("Last checked:");
                picker.IsEffectivelyVisible.Should().BeTrue();
                picker.GetVisualDescendants().OfType<Button>().Should().ContainSingle(button =>
                    button.IsEffectivelyVisible && button.IsEffectivelyEnabled && button.Classes.Contains("model-row"));
                browser.ShowGroup(page, "For new chats");
                browser.ShowGroup(page, title);
                source.Calls.Should().Be(calls + 1, "a fresh list is reused");

                var manual = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var manualStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                source.BeforeCheck = _ => { manualStarted.TrySetResult(); return manual.Task; };
                var operation = ((AsyncCommand)refresh.Command!).ExecuteAsync();
                Dispatcher.UIThread.RunJobs();
                status.Text.Should().Contain("Checking " + title);
                await manualStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
                Dispatcher.UIThread.RunJobs();
                status.Text.Should().Contain("Checking " + title);
                picker.IsEffectivelyVisible.Should().BeTrue("a current verified list is kept during a refresh");
                manual.SetException(new InvalidDataException("Synthetic private failure"));
                await operation;
                Dispatcher.UIThread.RunJobs();
                status.Text.Should().Contain("couldn't refresh").And.Contain("last verified list")
                    .And.NotContain("Synthetic private").And.NotContain("Sign in");
                source.BeforeCheck = null;
                await ((AsyncCommand)refresh.Command!).ExecuteAsync();
                Dispatcher.UIThread.RunJobs();
                status.Text.Should().Contain("1 model available").And.Contain("Last checked:").And.NotContain("couldn't");
                preferences.Writes.Should().Be(0);
                f.Main.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Unset);
                f.Main.IsCopilotSignedIn.Should().BeTrue();
                var row = picker.GetVisualDescendants().OfType<Button>().Single(button =>
                    button.IsEffectivelyVisible && button.Classes.Contains("model-row"));
                row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.View.ProviderModelOperation;
                Dispatcher.UIThread.RunJobs();
                preferences.Writes.Should().Be(1);
                preferences.Value!.Service.Should().Be(service);
                preferences.Value.For(service)!.ModelBinding.Should().Be(Kora.Testing.TestModelBindings.For("same-model"));
                browser.IsSettingVisible("settings.providers.profile").Should().BeTrue();
            }
            finally
            {
                release.TrySetResult();
                window.Close();
            }
        });
    }

    private sealed class BrowserPreferences(ProviderService service = ProviderService.Unset) : IProviderProfilePreferences
    {
        public ProviderProfilePreferences? Value { get; private set; } = new(service, []);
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
        internal bool CopilotUnavailable { get; set; }
        internal Func<ProviderCapabilityCatalogue?>? CopilotCatalogue { get; init; }
        internal bool LocalUnavailable { get; set; }
        internal Func<ProviderService, Task>? BeforeCheck { get; set; }
        public async Task<ProviderCatalogueObservation> RefreshAsync(ProviderService service, Func<bool> admitted, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            admitted().Should().BeTrue();
            Calls++;
            LastService = service;
            if (BeforeCheck is { } check) { await check(service).WaitAsync(token); }
            var now = time.GetUtcNow();
            return new ProviderCatalogueObservation(LocalProviderInstallation.Installed,
                Enum.GetValues<ProviderService>().Where(item => item != ProviderService.Unset).Select(item =>
                {
                    if (item == ProviderService.Copilot && CopilotCatalogue?.Invoke() is { } verified) { return verified; }
                    var status = item == ProviderService.Local && !LocalUnavailable || item == ProviderService.Copilot && !CopilotUnavailable || item == ProviderService.Claude && ClaudeSignedIn ? ProviderCatalogueStatus.Current
                        : item == ProviderService.Claude ? ProviderCatalogueStatus.AuthenticationRequired : ProviderCatalogueStatus.Unavailable;
                    var selection = ModelProviderSelection.OllamaCandidate with
                    { Provider = item switch { ProviderService.Local => ModelProviderIdentity.Ollama, ProviderService.Claude => ModelProviderIdentity.Claude,
                        _ => ModelProviderIdentity.Copilot }, Revision = new(Revision) };
                    return new ProviderCapabilityCatalogue(item, status, status == ProviderCatalogueStatus.Current ? new("account") : null,
                        new(Revision), now.AddMinutes(-1), now.AddMinutes(10), status != ProviderCatalogueStatus.Current ? [] :
                        [new(new("same-model"), "Same model name", selection, [new(new("effort"), "Provider managed", true)],
                            [new(new("context"), "Provider managed", true)], Kora.Testing.TestModelBindings.For("same-model"))]);
                }).ToArray());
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
                var choice = input as ComboBox ?? input.GetLogicalDescendants().OfType<ComboBox>().First();
                owner.UpdateLayout();
                if (input is not ComboBox) { input.Bounds.Width.Should().Be(300, "the control column keeps its width for status text"); }
                choice.Bounds.Width.Should().BeInRange(112, 200, "short choices start compact and grow only to fit their label");
                var normalChoiceWidth = choice.Bounds.Width;
                choice.TranslatePoint(new Point(choice.Bounds.Width, 0), grid)!.Value.X.Should().BeApproximately(cog.Bounds.Left - 16, 0.5,
                    "short choices end at the cog edge of their column");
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
                choice.Bounds.Width.Should().BeGreaterThan(normalChoiceWidth, "a stacked choice uses the full row width");
                AutomationProperties.GetName(Choice(view, id is "settings.appearance.theme-and-reading.theme" ? "Application theme"
                    : id is "settings.responses.presentation.speech-text" ? "Speech caption mode" : "Response mode during calls"))
                    .Should().NotBeNullOrWhiteSpace();

                owner.Width = 1040;
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
                grid.ColumnDefinitions[1].Width.Value.Should().Be(300,
                    $"the restored card width is {grid.Bounds.Width} and browser width is {view.Bounds.Width}");
                choice.Bounds.Width.Should().Be(normalChoiceWidth);
                choice.TranslatePoint(new Point(choice.Bounds.Width, 0), grid)!.Value.X.Should().BeApproximately(cog.Bounds.Left - 16, 0.5);
                Grid.GetRow(input).Should().Be(originalInputRow);
                title.Bounds.Width.Should().Be(normalTitleWidth);
                description.Bounds.Width.Should().Be(normalDescriptionWidth);
            }
            finally { owner.Close(); }
        });
    }

    [Fact]
    public async Task Settings_inputs_are_compact_at_the_cog_edge_without_shrinking_setting_text()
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
                foreach (var (id, name, width) in new[]
                {
                    ("settings.appearance.theme-and-reading.theme", "Application theme", 112d),
                    ("settings.speech-audio.input.name", "Assistant name", 144d),
                    ("settings.speech-audio.input.command-start-wait", "Wait for a command to start in seconds", 104d),
                })
                {
                    view.ShowFilter(id);
                    Dispatcher.UIThread.RunJobs();
                    owner.UpdateLayout();
                    var input = view.GetLogicalDescendants().OfType<TemplatedControl>().Single(control => control.IsEffectivelyVisible
                        && string.Equals(AutomationProperties.GetName(control), name, StringComparison.Ordinal));
                    var grid = input.GetLogicalAncestors().OfType<Grid>().First();
                    var cog = grid.Children.OfType<SettingActionsButton>().Single();
                    input.Bounds.Width.Should().Be(width, $"{name} needs no more width than its value");
                    input.Bounds.Height.Should().Be(24, $"{name} keeps a 24-unit target");
                    input.GetVisualDescendants().OfType<Border>().Should().Contain(border =>
                        border.Bounds.Size == input.Bounds.Size && border.BorderThickness == new Thickness(1));
                    input.FontSize.Should().Be(12);
                    input.TranslatePoint(new Point(input.Bounds.Width, 0), grid)!.Value.X.Should().BeApproximately(cog.Bounds.Left - 16, 0.5,
                        $"{name} ends at the cog edge of its column");
                    grid.Children.OfType<TextBlock>().Single(text => text.Classes.Contains("settings-title")).FontSize.Should().Be(14);
                    grid.GetLogicalDescendants().OfType<TextBlock>().Where(text => text.Classes.Contains("settings-description"))
                        .Should().NotBeEmpty().And.OnlyContain(text => text.FontSize == 12, "setting descriptions keep their size");
                }

                var nameInput = view.GetLogicalDescendants().OfType<TextBox>()
                    .Single(control => string.Equals(AutomationProperties.GetName(control), "Assistant name", StringComparison.Ordinal));
                var nameGrid = nameInput.GetLogicalAncestors().OfType<Grid>().First();
                view.ShowFilter("settings.speech-audio.input.name");
                owner.Width = 560;
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
                nameGrid.Classes.Should().Contain("narrow-settings-card");
                nameInput.Bounds.Width.Should().BeGreaterThan(200, "a stacked name entry uses the full row width");
                nameInput.Bounds.Intersects(nameGrid.Children.OfType<SettingActionsButton>().Single().Bounds).Should().BeFalse();
            }
            finally { owner.Close(); }
        });
    }

    [Theory]
    [InlineData(560)]
    [InlineData(1040)]
    public async Task Settings_text_scales_in_place_and_new_editors_fit_their_card(int width)
    {
        var output = TestContext.Current.TestOutputHelper!;
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory);
            await f.InitializeAsync();
            f.Main.ReaderTextScalePercent = 75;
            await f.Main.AppearanceUpdate;
            using var typography = HeadlessTestApp.Typography.Bind(f.Main);
            var owner = new Window { Width = width, Height = 760 };
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            controller.BindWorkbench(() => owner, view => { owner.Content = view; owner.Show(); });
            try
            {
                f.Main.ShowSettings();
                var view = controller.CurrentView!;
                var browser = view.FindControl<SettingsBrowser>("SettingsTabs")!;
                browser.SelectedIndex = 0;
                var search = browser.SearchField;
                var theme = Choice(view, "Application theme");
                var startup = view.FindControl<CheckBox>("LogonStartupToggle")!;
                var grid = (Grid)theme.Parent!;
                var title = grid.Children.OfType<TextBlock>().Single(control => control.Classes.Contains("settings-title"));
                var description = grid.GetLogicalDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains("settings-description"));
                var page = view.FindControl<SettingsPage>("AppearanceTab")!.GetLogicalDescendants()
                    .OfType<TextBlock>().Single(block => block.Text is "Appearance");
                Measure(75);
                f.Main.ReaderTextScalePercent = 200;
                await f.Main.AppearanceUpdate;
                Measure(200);
                await f.Main.ResetReaderTextScaleCommand.ExecuteAsync();
                await f.Main.AppearanceUpdate;
                Measure(100);

                void Measure(int percent)
                {
                    Dispatcher.UIThread.RunJobs();
                    owner.UpdateLayout();
                    using (owner.CaptureRenderedFrame()) { }
                    var factor = percent / 100d;
                    output.WriteLine($"{width} at {percent}%: search {search.Bounds.Size}, dropdown {theme.Bounds.Size}, title {title.FontSize}, description {description.FontSize}");
                    page.FontSize.Should().Be(28 * factor);
                    browser.SectionTree.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text is "Appearance")
                        .FontSize.Should().Be(14 * factor);
                    title.FontSize.Should().Be(14 * factor);
                    description.FontSize.Should().Be(12 * factor);
                    description.LineHeight.Should().Be(17 * factor);
                    search.FontSize.Should().Be(12 * factor);
                    search.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Name is "PART_Placeholder")
                        .FontSize.Should().Be(search.FontSize);
                    var square = startup.GetVisualDescendants().OfType<Border>().Single(border => border.Name is "NormalRectangle");
                    theme.FontSize.Should().Be(12 * factor);
                    var selected = theme.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text is "System");
                    selected.FontSize.Should().Be(theme.FontSize);
                    var inset = selected.TranslatePoint(default, theme)!.Value.X;
                    output.WriteLine($"Checkbox {square.Bounds.Size}, target {startup.Bounds.Size}, selected value inset {inset}");
                    foreach (var input in new TemplatedControl[] { theme, search })
                    {
                        input.Bounds.Height.Should().BeGreaterThanOrEqualTo(Math.Max(24, input.FontSize * 1.2));
                        input.TranslatePoint(new Point(input.Bounds.Width, 0), owner)!.Value.X.Should().BeLessThanOrEqualTo(width);
                    }
                    theme.Bounds.Intersects(grid.Children.OfType<SettingActionsButton>().Single().Bounds).Should().BeFalse();
                    theme.BringIntoView();
                    owner.UpdateLayout();
                    theme.IsDropDownOpen = true;
                    Dispatcher.UIThread.RunJobs();
                    owner.UpdateLayout();
                    var rows = theme.GetRealizedContainers().OfType<ComboBoxItem>().ToArray();
                    rows.Should().HaveCount(theme.ItemCount);
                    rows.Should().ContainSingle(row => row.IsSelected);
                    foreach (var row in rows)
                    {
                        var label = row.GetVisualDescendants().OfType<TextBlock>().Single();
                        var left = label.TranslatePoint(default, row)!.Value.X;
                        output.WriteLine($"Popup selected={row.IsSelected}: {row.Bounds.Size}, left inset {left}, font {label.FontSize}");
                        left.Should().BeInRange(8, 10);
                        row.Bounds.Height.Should().BeGreaterThanOrEqualTo(24);
                        label.Bounds.Height.Should().BeLessThanOrEqualTo(row.Bounds.Height);
                    }
                    theme.IsDropDownOpen = false;
                    square.Bounds.Size.Should().Be(new Size(14, 14));
                    startup.Bounds.Height.Should().BeGreaterThanOrEqualTo(28);
                    inset.Should().BeInRange(8, 10);
                    var size = search.Bounds.Size;
                    search.Focus().Should().BeTrue();
                    search.Text = "asdfsadf";
                    SearchClearInteraction.Click(owner, search, size, "Clear settings search");
                }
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
