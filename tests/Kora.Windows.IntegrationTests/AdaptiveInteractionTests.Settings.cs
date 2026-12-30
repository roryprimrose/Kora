using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Fact]
    public async Task ResettingReadingTextSizeInSettingsLeavesNoSaveBannerInSessions()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            var main = f.Native.Main;
            using var settings = new SettingsWindowController(main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            window.FindControl<Button>("DismissKoraStatus")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.ShowSettings();
            var pane = (SettingsView)window.PresentedHostedView!;
            pane.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!.SelectedIndex = 0;
            window.UpdateLayout();
            var cog = pane.GetVisualDescendants().OfType<Kora.Controls.SettingActionsButton>()
                .Single(button => string.Equals(button.SettingName, "App text size", StringComparison.Ordinal));
            main.ReaderTextScalePercent = 125;
            await main.AppearanceUpdate;
            main.ReaderTextScalePercent.Should().Be(125);
            await cog.ResetCommand.Should().BeOfType<Kora.Application.Infrastructure.AsyncCommand>().Which.ExecuteAsync();
            main.ReaderTextScalePercent.Should().Be(100);

            window.FindControl<Button>("SessionsActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Sessions.InteractionOperation;
            Dispatcher.UIThread.RunJobs();
            window.IsSessionWorkspacePresented.Should().BeTrue();
            window.FindControl<Border>("KoraStatusLine")!.IsVisible.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData("show setting settings.speech-audio.output.windows-rate", "settings.speech-audio.output.windows-rate", "settings.speech-audio.output.windows-rate")]
    [InlineData("show settings.appearance.presence.show", "settings.appearance.presence.show", "settings.appearance.presence.show")]
    [InlineData("show settings for Reduced motion", "Reduced motion", "settings.appearance.theme-and-reading.reduced-motion")]
    public async Task OriginalSettingRequestPrefillsTheSharedPaneWithoutRetargetingOrSubmittingConversationText(
        string command, string filter, string id)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var window = f.Window!;
            var selected = f.Model.SelectedSessionRecord;
            f.Model.ComposerBody = "keep this unsent";
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            await f.Run(command);
            window.ActiveActivity.Should().Be(WorkbenchActivity.Settings);
            var view = (SettingsView)window.PresentedHostedView!;
            var browser = view.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!;
            browser.Filter.Should().Be(filter);
            browser.SelectedItem.Should().BeNull();
            browser.IsSettingVisible(id).Should().BeTrue();
            browser.MatchCount.Should().Be(1);
            f.Model.SelectedSessionRecord.Should().Be(selected);
            f.Model.ComposerBody.Should().Be("keep this unsent");
            await Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi,
                () => f.Native.Main.ShowSettingFilterAsync("settings.appearance.presence.show", static () => true, CancellationToken.None));
            browser.Filter.Should().Be("settings.appearance.presence.show");
            browser.MatchCount.Should().Be(1);
            browser.IsSettingVisible("settings.appearance.presence.show").Should().BeTrue();
            f.Admission.Calls.Should().Be(0);
            await Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi,
                () => f.Native.Main.ShowSettingFilterAsync("voice speed", static () => true, CancellationToken.None));
            browser.Filter.Should().Be("voice speed");
            browser.IsSettingVisible("settings.speech-audio.output.windows-rate").Should().BeTrue();
            f.Model.ComposerBody.Should().Be("keep this unsent");
        });
    }

    [Fact]
    public async Task SkillRuntimeSetupOpensReadinessInTheSharedPaneWithoutSetupOperationsOrANewWindow()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            // Kora always probes its PowerShell setup; Readiness hosts this setup in the PowerShell card that status shows.
            await f.Initialize(readinessProbe: new Kora.NativeUxFixture.FixtureBoundaries.FixtureExecution());
            f.Native.Main.PowerShellDependency.Should().NotBeNull();
            await f.Run("show sessions");
            var window = f.Window!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            settings.TryShowSkillRuntimeSetup(static () => true).Should().BeFalse("nothing is shown before the setup is bound");
            var runtime = new Skills.BundledRuntimeSetupFixture();
            await using var setup = runtime.Service;
            settings.BindSkillRuntimeSetup(setup, static () => 1);
            var opened = 0;
            using var windows = Window.WindowOpenedEvent.AddClassHandler<Window>((_, _) => opened++);

            settings.TryShowSkillRuntimeSetup(static () => true).Should().BeTrue();
            settings.TryShowSkillRuntimeSetup(static () => true).Should().BeTrue();

            opened.Should().Be(0, "Settings opens in the existing workbench and the setup stays in place");
            window.ActiveActivity.Should().Be(WorkbenchActivity.Settings);
            var view = (SettingsView)window.PresentedHostedView!;
            view.SelectedPageName.Should().Be("ReadinessTab");
            view.SkillRuntimeSetup!.IsEffectivelyVisible.Should().BeTrue();
            settings.TryShowSkillRuntimeSetup(static () => false).Should().BeFalse("a revoked request is never reported as opened");
            runtime.Native.Entered.Task.IsCompleted.Should().BeFalse();
            runtime.Saved.Writes.Should().Be(0);
            runtime.AuditLog.Events.Should().BeEmpty();
        });
    }

    [Fact]
    public void Settings_view_cannot_be_created_without_an_explicit_owner() =>
        FluentActions.Invoking(() => new SettingsView()).Should().Throw<InvalidOperationException>();

    [Fact]
    public async Task Hosted_settings_stays_attached_but_unpresented_while_the_chat_is_shown()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            f.Native.Main.ShowSettings();
            var view = (SettingsView)window.PresentedHostedView!;
            var captured = view.CapturePresentation();
            var detached = 0;
            view.DetachedFromVisualTree += (_, _) => detached++;
            window.FindControl<Button>("SessionsActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Sessions.InteractionOperation;
            Dispatcher.UIThread.RunJobs();
            window.PresentedHostedView.Should().BeNull();
            window.IsSessionWorkspacePresented.Should().BeTrue();
            view.IsNativePresented.Should().BeFalse();
            captured().Should().BeFalse();
            f.Native.Main.ShowSettings();
            window.PresentedHostedView.Should().BeSameAs(view);
            view.IsNativePresented.Should().BeTrue();
            captured().Should().BeFalse("returning must not revive an earlier presentation");
            detached.Should().Be(0, "switching workbench activities keeps the settings tree attached");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Hosted_settings_from_a_hidden_compact_window_opens_directly_expanded()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            window.ShowSessions(expanded: false);
            window.HideResponse();
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            var opened = new List<(bool Expanded, bool Chat, Control? Hosted)>();
            window.Opened += (_, _) => opened.Add((window.IsExpanded, window.SessionView.IsVisible, window.PresentedHostedView));
            f.Native.Main.ShowSettings();
            var view = window.PresentedHostedView.Should().BeOfType<SettingsView>().Which;
            opened.Should().Equal((true, false, view));
            view.IsNativePresented.Should().BeTrue();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Opening_hosted_settings_binds_native_lifetimes_once_and_reopening_still_rebinds()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            window.HideResponse();
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            var binds = 0;
            f.Native.Main.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName,
                    nameof(Kora.Application.ViewModels.MainViewModel.CanEnableCommunicationActivity), StringComparison.Ordinal))
                { binds++; }
            };
            f.Native.Main.ShowSettings();
            binds.Should().Be(1, "presenting the view binds its lifetimes; the same presentation is not rebound");
            var earlier = settings.CaptureLifetime();
            f.Native.Main.ShowSettings();
            binds.Should().Be(2, "a new request for an already presented view still rebinds");
            earlier().Should().BeFalse();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Closing_an_unpresented_settings_host_retires_lifetimes_without_rebinding()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            f.Native.Main.ShowSettings();
            window.FindControl<Button>("SessionsActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Sessions.InteractionOperation;
            Dispatcher.UIThread.RunJobs();
            var binds = 0;
            f.Native.Main.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName,
                    nameof(Kora.Application.ViewModels.MainViewModel.CanEnableCommunicationActivity), StringComparison.Ordinal))
                { binds++; }
            };
            var captured = settings.CaptureLifetime();
            captured().Should().BeTrue();
            window.Close();
            binds.Should().Be(0, "the unpresented view was already unbound");
            captured().Should().BeFalse("closing retires lifetimes captured after the view stopped presenting");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Hosted_settings_uses_the_same_shell_and_never_retargets_the_conversation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var window = f.Window!;
            var selected = f.Model.SelectedSessionRecord;
            f.Model.ComposerBody = "keep while inspecting settings";
            var captured = f.Sessions.CaptureSessionSelection(3, static () => true);
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            var standaloneOpens = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<SettingsWindow>((_, _) => standaloneOpens++);
            window.FindControl<Button>("SettingsActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.ActiveActivity.Should().Be(WorkbenchActivity.Settings);
            var view = window.PresentedHostedView.Should().BeOfType<SettingsView>().Which;
            view.IsNativePresented.Should().BeTrue();
            window.IsSessionWorkspacePresented.Should().BeFalse();
            standaloneOpens.Should().Be(0);
            f.Model.SelectedSessionRecord.Should().Be(selected);
            f.Model.ComposerBody.Should().Be("keep while inspecting settings");
            var native = view.CapturePresentation();
            window.FindControl<Button>("SessionsActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Sessions.InteractionOperation;
            Dispatcher.UIThread.RunJobs();
            view.IsNativePresented.Should().BeFalse();
            native().Should().BeFalse();
            await captured();
            f.Model.SelectedSessionRecord.Should().Be(selected);
            f.Model.ComposerBody.Should().Be("keep while inspecting settings");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Hosted_settings_minimize_and_return_require_fresh_native_presentation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            f.Native.Main.ShowSettings();
            var view = (SettingsView)window.PresentedHostedView!;
            var captured = view.CapturePresentation();
            captured().Should().BeTrue();
            window.WindowState = WindowState.Minimized;
            captured().Should().BeFalse();
            view.IsNativePresented.Should().BeFalse();
            f.Native.Main.ShowApplication();
            view.IsNativePresented.Should().BeTrue();
            captured().Should().BeFalse("returning must not revive a previously captured settings review");
            view.CapturePresentation()().Should().BeTrue();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Hosted_settings_navigation_revocation_hides_the_failed_presentation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            var admitted = true;
            settings.BindWorkbench(() => window, view =>
            {
                window.ShowHostedView(WorkbenchActivity.Settings, view);
                admitted = false;
            });
            Action navigate = () => settings.Navigate(Kora.Application.Presentation.SettingsSection.Calls, () => admitted);
            navigate.Should().Throw<InvalidOperationException>();
            window.IsVisible.Should().BeFalse();
            ((SettingsView)window.PresentedHostedView!).IsNativePresented.Should().BeFalse();
            f.Admission.Calls.Should().Be(0);
        });
    }
}
