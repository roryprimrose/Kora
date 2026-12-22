using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.ViewModels;
using Kora.Application.Voice;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Application.Dependencies;
using Kora.Windows.Dependencies;
using Kora.Windows.IntegrationTests.Dependencies;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class AccountWorkbenchTests
{
    [Theory]
    [InlineData(ProviderService.Claude)]
    [InlineData(ProviderService.Copilot)]
    public async Task PickerRevalidatesAStaleSignInLinkWithoutOpeningSignOutOrCheckingModels(ProviderService service)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var native = NativeUxTestFixture.Create(OwnedStorageFixture.ScratchParent());
            await using var admission = new AudioControlAdmission(native.Interactions, native.Interactions, new(native.Tasks));
            var source = new SessionsProviderProfileTests.CachedPickerSource(new SessionsProviderProfileTests.Catalogue(native.Time));
            await using var cache = new ProviderCatalogueRefreshService(source, native.Time, NullLogger<ProviderCatalogueRefreshService>.Instance);
            cache.BindAdmission(static () => new(true, new(true, true)), static _ => true);
            var prefs = new LocalProviderProfilePreferences(native);
            var app = new ProviderProfileConfigurationService(prefs, cache, admission, native.Audit, native.Time);
            await native.InitializeAsync(null, providerProfileConfiguration: app);
            await cache.StartAsync(native.Token);
            (await cache.WaitForMetadataAsync(native.Token)).Should().BeTrue();
            var initial = source.Calls;
            var f = new ClaudeAccountBrokerTests.Fixture();
            await using var broker = f.Create();
            using var controller = new ClaudeAccountWindowController(native.Main, broker, admission,
                NullLogger<ClaudeAccountWindowController>.Instance);
            var github = new CopilotAccountBrokerTests.Fixture();
            await using var copilot = github.Create();
            using var copilotController = new CopilotAccountWindowController(native.Main, copilot, admission,
                NullLogger<CopilotAccountWindowController>.Instance);
            var shell = new ResponseWindow(native.Main);
            controller.BindWorkbench(() => shell);
            using var settings = new SettingsWindowController(native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => shell, view => shell.ShowHostedView(WorkbenchActivity.Settings, view));
            copilotController.BindSettingsHost(() => settings.CurrentView);
            var profiles = new SessionProviderProfileConfigurationService(native.Sessions, native.Interactions, prefs, cache,
                native.Time, NullLogger<SessionProviderProfileConfigurationService>.Instance, app);
            var chat = new SessionsViewModel(native.Sessions, native.Evidence, native.Access, NullLogger<SessionsViewModel>.Instance, providers: profiles);
            chat.BindChatCommands(_ => false, _ => throw new InvalidOperationException("No command is expected."), feedbackModel: native.Main);
            try
            {
                var target = await native.Sessions.CreateAsync(new("Account test"), RequestOrigin.LocalUi, native.Token);
                await chat.SelectExactAsync(target.Authority.SessionId, static () => true, native.Token);
                await chat.OpenChatModelsAsync();
                chat.ChatModelGroups.Single(group => group.Service == service).RecoveryLabel.Should().BeNull();
                native.Main.HostedModelsEnabled = true;
                await native.Main.PreferenceUpdate;
                if (service == ProviderService.Copilot)
                {
                    chat.ChatModelGroups.Single(group => group.Service == service).RecoveryLabel.Should().NotBe("Sign in with GitHub");
                    native.Main.ApplyCopilotCliStatus(new("copilot.cli", "Synthetic CLI", Kora.Core.Dependencies.DependencyReadiness.Ready, "Installed."));
                }
                var link = chat.ChatModelGroups.Single(group => group.Service == service);
                link.RecoveryLabel.Should().Be(service == ProviderService.Claude ? "Sign in to Claude" : "Sign in with GitHub");
                controller.PresentedView.Should().BeNull();
                if (service == ProviderService.Claude) { f.Saved = new(ClaudeAccountBrokerTests.Fixture.Credential); }
                else { github.Saved = new("ghu_newer", "new-account"); }
                (await chat.RecoverChatModelsAsync(link)).Should().BeFalse();
                controller.PresentedView.Should().BeNull();
                settings.CurrentView.Should().BeNull();
                if (service == ProviderService.Claude) { f.Saved.Should().NotBeNull(); }
                else { github.Saved.Should().NotBeNull(); }
                chat.ChatModelGroups.Single(group => group.Service == service).RecoveryLabel.Should().Be("Check availability");
                (await chat.RecoverChatModelsAsync(link)).Should().BeFalse("a stale sign-in link must not start a check");
                source.Calls.Should().Be(initial);
                f.Requests.Should().BeEmpty();
                github.CredentialDeletes.Should().Be(0);
                github.GitHub.Should().BeEmpty();
                github.Starts.Should().Be(0);
            }
            finally { chat.Close(); shell.Close(); }
        });
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("sign-in")]
    [InlineData("sign-out")]
    [InlineData("hide")]
    [InlineData("minimize")]
    [InlineData("tab")]
    public async Task Claude_sign_in_and_sign_out_are_native_clicks_that_persist_and_withdrawal_clears_the_key(string action)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = NativeUxTestFixture.Create(OwnedStorageFixture.ScratchParent());
            await native.InitializeAsync();
            var f = new ClaudeAccountBrokerTests.Fixture
            {
                StoreUnavailable = action is "unavailable",
                Saved = action is "sign-out" ? new(ClaudeAccountBrokerTests.Fixture.Credential) : null,
            };
            await using var broker = f.Create();
            await using var admission = new AudioControlAdmission(native.Interactions, native.Interactions, new(native.Tasks));
            using var controller = new ClaudeAccountWindowController(native.Main, broker, admission,
                NullLogger<ClaudeAccountWindowController>.Instance);
            native.Main.IsClaudeSignedIn.Should().Be(action is "sign-out");
            native.Main.ClaudeAccountAction.Should().Be(action is "sign-out" ? "Sign out of Claude" : "Sign in to Claude");
            var shell = new ResponseWindow(native.Main);
            controller.BindWorkbench(() => shell);
            var windows = new List<Window>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));
            try
            {
                if (action is "sign-out")
                {
                    native.Main.OpenClaudeSignIn!().Should().BeFalse("a stale picker link must not present sign-out");
                    controller.PresentedView.Should().BeNull();
                    f.Saved.Should().NotBeNull();
                    f.Audits.Should().BeEmpty();
                }
                if (action is "sign-in") { native.Main.OpenClaudeSignIn!().Should().BeTrue(); }
                else { native.Main.ConfigureClaudeAccount(); }
                Dispatcher.UIThread.RunJobs();
                var view = controller.PresentedView!;
                var buttons = view.GetVisualDescendants().OfType<Button>().ToArray();
                if (action is "sign-out")
                {
                    view.GetVisualDescendants().OfType<TextBox>().Should().BeEmpty("sign-out never shows or accepts a key");
                    PointerClick(buttons.Single(button => button.Content is "Sign out"));
                    Dispatcher.UIThread.RunJobs();
                    f.Saved.Should().BeNull();
                    controller.PresentedView.Should().BeNull();
                    native.Main.IsClaudeSignedIn.Should().BeFalse();
                    native.Main.ClaudeAccountStatus.Should().Be("Not signed in.");
                    f.Requests.Should().BeEmpty();
                    f.Audits.Select(item => item.ActionId).Should().Equal("model.claude.sign-out", "model.claude.sign-out");
                    return;
                }
                var secret = view.GetVisualDescendants().OfType<TextBox>().Single();
                secret.PasswordChar.Should().Be('*');
                secret.IsEnabled.Should().Be(action is not "unavailable");
                f.Requests.Should().BeEmpty();
                if (action is "sign-in")
                {
                    secret.Text = ClaudeAccountBrokerTests.Fixture.Credential;
                    PointerClick(buttons.Single(button => button.Content is "Sign in"));
                    await controller.Operation;
                    Dispatcher.UIThread.RunJobs();
                    f.Requests.Should().ContainSingle().Which.Method.Should().Be("GET");
                    secret.Text.Should().BeEmpty();
                    f.Saved!.Secret.Should().Be(ClaudeAccountBrokerTests.Fixture.Credential);
                    native.Main.IsClaudeSignedIn.Should().BeTrue();
                    native.Main.ClaudeAccountStatus.Should().Be("Signed in with an API key.");
                    (await broker.ObserveAsync(native.Token)).Models.Should().NotBeEmpty();
                }
                else { secret.Text = "synthetic-unsent-secret"; }
                Withdraw(shell, action);
                controller.PresentedView.Should().BeNull();
                secret.Text.Should().BeEmpty();
                view.Content.Should().BeNull();
                native.Main.CommandText.Should().NotContain("synthetic-unsent-secret").And.NotContain(ClaudeAccountBrokerTests.Fixture.Credential);
                native.Main.ResponseBody.Should().NotContain("synthetic-unsent-secret").And.NotContain(ClaudeAccountBrokerTests.Fixture.Credential);
                if (action is not "sign-in") { f.Requests.Should().BeEmpty(); f.Saved.Should().BeNull(); }
                windows.Distinct().Should().Equal(shell);
            }
            finally { shell.Close(); }
        });
    }
    [Theory]
    [InlineData("unavailable")]
    [InlineData("sign-in")]
    [InlineData("sign-out")]
    [InlineData("hide")]
    [InlineData("hold-authentication")]
    public async Task Copilot_sign_in_and_sign_out_are_native_clicks_and_withdrawal_joins_owned_authentication(string action)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = NativeUxTestFixture.Create(OwnedStorageFixture.ScratchParent());
            await using var admission = new AudioControlAdmission(native.Interactions, native.Interactions, new(native.Tasks));
            await native.InitializeAsync(null, providerProfileConfiguration: new ProviderProfileConfigurationService(
                new LocalProviderProfilePreferences(native), new SessionsProviderProfileTests.Catalogue(native.Time),
                admission, native.Audit, native.Time));
            var f = new CopilotAccountBrokerTests.Fixture { Approved = action is not "unavailable" };
            var pending = new TaskCompletionSource<Microsoft.Copilot.GetAuthStatusResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (action is "hold-authentication") { f.Client.Authenticate = _ => pending.Task; }
            await using var broker = f.Create();
            if (action is "sign-out")
            {
                using var setup = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
                await f.SignInAsync(broker);
            }
            using var paths = new OwnedStorageFixture();
            using var missing = action is "unavailable" ? new CopilotRuntimeLocator(paths, f.Time,
                NullLogger<CopilotRuntimeLocator>.Instance, () => [@"Q:\absent\copilot.exe"], _ => { }, _ => null) : null;
            using var controller = new CopilotAccountWindowController(native.Main, broker, admission,
                NullLogger<CopilotAccountWindowController>.Instance, missing);
            native.Main.IsCopilotSignedIn.Should().Be(action is "sign-out");
            if (action is "unavailable")
            {
                await controller.RuntimeObservation;
                Dispatcher.UIThread.RunJobs();
                native.Main.CopilotAccountStatus.Should().Be("GitHub is not signed in.");
                native.Main.CopilotCliSetupStatus.Should().Contain("Install GitHub Copilot CLI");
                native.Main.ShouldOfferCopilotCliSetup.Should().BeTrue();
                native.Main.IsCopilotAccountActionAvailable.Should().BeFalse();
            }
            native.Main.CopilotAccountAction.Should().Be(action is "sign-out" ? "Sign out" : "Sign in with GitHub");
            var shell = new ResponseWindow(native.Main);
            using var settings = new SettingsWindowController(native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => shell, view => shell.ShowHostedView(WorkbenchActivity.Settings, view));
            controller.BindSettingsHost(() => settings.CurrentView);
            var windows = new List<Window>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));
            try
            {
                var before = f.GitHub.Count;
                if (action is "sign-out")
                {
                    native.Main.OpenCopilotSignInSettings!().Should().BeFalse("a stale picker link must not present sign-out");
                    settings.CurrentView.Should().BeNull();
                    f.CredentialDeletes.Should().Be(0);
                }
                if (action is "sign-in") { native.Main.OpenCopilotSignInSettings!().Should().BeTrue(); }
                else
                {
                    using var request = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request);
                    native.Main.ConfigureCopilotAccount();
                }
                HeadlessSession.SetActivation(shell, true);
                var view = settings.CurrentView!;
                await view.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                shell.UpdateLayout();
                var details = view.FindControl<StackPanel>("CopilotDetails")!;
                details.IsEffectivelyVisible.Should().BeTrue("a generic request only navigates to the account");
                details.GetVisualDescendants().OfType<TextBox>().Should().BeEmpty("GitHub sign-in never asks for a pasted token");
                f.GitHub.Should().HaveCount(before);
                f.CredentialDeletes.Should().Be(0);
                controller.PresentedInline.Should().BeNull();
                var button = view.FindControl<Button>("CopilotAccountButton")!;
                button.IsEffectivelyVisible.Should().Be(action is not "unavailable");
                if (action is "sign-out")
                {
                    details.GetVisualDescendants().OfType<TextBlock>().Should().ContainSingle(block =>
                        block.IsEffectivelyVisible && string.Equals(block.Text, "Signed in to GitHub as selected-user.", StringComparison.Ordinal));
                    button.Content.Should().Be("Sign out");
                    f.FailWrite = entry =>
                    {
                        if (entry.ActionId is "model.copilot.sign-out" && entry.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Requested)
                        { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
                        return false;
                    };
                }
                if (action is not "unavailable" and not "hide")
                {
                    button.IsEffectivelyEnabled.Should().BeTrue();
                    button.BringIntoView();
                    PointerClick(button);
                }
                if (action is "sign-out")
                {
                    f.Saved.Should().BeNull();
                    f.CredentialDeletes.Should().Be(1);
                    f.GitHub.Should().HaveCount(before);
                    controller.PresentedInline.Should().BeNull();
                    native.Main.IsCopilotSignedIn.Should().BeFalse();
                    native.Main.CopilotAccountStatus.Should().Be("GitHub is not signed in.");
                    button.Content.Should().Be("Sign in with GitHub");
                    windows.Distinct().Should().Equal(shell);
                    return;
                }
                if (action is "sign-in" or "hold-authentication")
                {
                    if (action is "hold-authentication")
                    {
                        await f.Client.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), native.Token);
                        Dispatcher.UIThread.RunJobs();
                        var panel = controller.PresentedInline!;
                        panel.Parent.Should().BeSameAs(view.CopilotSignInPanel);
                        var buttons = panel.GetVisualDescendants().OfType<Button>().ToArray();
                        buttons.Select(item => item.Content as string).Should().NotContain(["Sign in with GitHub", "Get a new code"]);
                        panel.GetVisualDescendants().OfType<SelectableTextBlock>().Single().Text.Should().BeNullOrEmpty(
                            "the device code is cleared as soon as GitHub approves");
                        var clipboard = TopLevel.GetTopLevel(view)!.Clipboard!;
                        (await clipboard.TryGetTextAsync()).Should().Be("ABCD-1234", "the device code is copied for pasting on GitHub");
                        buttons.Single(button => button.Content is "Copy code").IsEffectivelyVisible.Should().BeFalse(
                            "after GitHub approves, the code is no longer needed while setup finishes");
                        native.Main.CopilotSignInPhase.Should().Be(CopilotSignInPhase.Finishing);
                        view.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text)
                            .Should().Contain("GitHub approved the registered Kora GitHub App. Finishing setup…");
                        Withdraw(shell, "hide");
                        controller.PresentedInline.Should().BeNull();
                        await f.Client.Stopped.Task.WaitAsync(TimeSpan.FromSeconds(10), native.Token);
                        broker.IsQuiescent.Should().BeFalse("the cancelled authentication still owns the runtime until it joins");
                        native.Main.ConfigureCopilotAccount();
                        controller.PresentedInline.Should().BeNull("owned sign-in work blocks a new flow until it joins");
                        pending.TrySetResult(f.Client.Auth);
                        Func<Task> joined = () => controller.Operation;
                        await joined.Should().ThrowAsync<OperationCanceledException>();
                        broker.IsQuiescent.Should().BeTrue();
                        f.Saved.Should().BeNull();
                        return;
                    }
                    for (var attempt = 0; f.Saved is null && attempt < 20; attempt++)
                    {
                        await controller.Operation;
                        Dispatcher.UIThread.RunJobs();
                    }
                    await controller.Operation;
                    Dispatcher.UIThread.RunJobs();
                    f.Saved!.Subject.Should().Be("selected-user");
                    f.Options!.GitHub.UseLoggedInUser.Should().BeFalse();
                    native.Main.IsCopilotSignedIn.Should().BeTrue();
                    native.Main.CopilotAccountStatus.Should().Be("Signed in to GitHub as selected-user.");
                    controller.PresentedInline.Should().BeNull("the account row replaces sign-in progress");
                    button.Content.Should().Be("Sign out");
                    (await broker.ObserveAsync(native.Token)).Models.Should().NotBeEmpty();
                }
                else { f.Starts.Should().Be(0); }
                Withdraw(shell, "hide");
                controller.PresentedInline.Should().BeNull();
                view.CopilotSignInPanel!.Children.Should().BeEmpty();
                native.Main.ResponseBody.Should().NotContain("ghu_").And.NotContain("ghr_");
                if (action is "unavailable") { f.GitHub.Should().BeEmpty(); f.Saved.Should().BeNull(); }
                windows.Distinct().Should().Equal(shell);
            }
            finally
            {
                pending.TrySetResult(f.Client.Auth);
                shell.Close();
            }
        });
    }
    [Fact]
    public async Task Stale_sign_in_click_cannot_sign_out_a_new_account_or_start_a_device_flow()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = NativeUxTestFixture.Create(OwnedStorageFixture.ScratchParent());
            await using var admission = new AudioControlAdmission(native.Interactions, native.Interactions, new(native.Tasks));
            await native.InitializeAsync(null, providerProfileConfiguration: new ProviderProfileConfigurationService(
                new LocalProviderProfilePreferences(native), new SessionsProviderProfileTests.Catalogue(native.Time),
                admission, native.Audit, native.Time));
            var f = new CopilotAccountBrokerTests.Fixture();
            await using var broker = f.Create();
            using var controller = new CopilotAccountWindowController(native.Main, broker, admission,
                NullLogger<CopilotAccountWindowController>.Instance);
            var settings = new SettingsWindow(native.Main);
            controller.BindSettingsHost(() => settings.View);
            try
            {
                settings.Show();
                settings.View.RefreshNativePresentation();
                native.Main.ConfigureCopilotAccount();
                await settings.View.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                var button = settings.FindControl<Button>("CopilotAccountButton")!;
                button.Content.Should().Be("Sign in with GitHub");
                button.IsEffectivelyEnabled.Should().BeTrue();
                var newer = f.Saved = new("ghu_newer", "new-account");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                button.Content.Should().Be("Sign out");
                f.Saved.Should().BeSameAs(newer);
                f.CredentialDeletes.Should().Be(0);
                f.GitHub.Should().BeEmpty();
                f.Audits.Should().BeEmpty();
                controller.PresentedInline.Should().BeNull();
            }
            finally { settings.Close(); }
        });
    }

    [Fact]
    public async Task Copilot_runtime_verification_runs_off_the_ui_thread_and_publishes_when_finished()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = NativeUxTestFixture.Create(OwnedStorageFixture.ScratchParent());
            await native.InitializeAsync();
            var f = new CopilotAccountBrokerTests.Fixture { Approved = true };
            await using var broker = f.Create();
            await using var admission = new AudioControlAdmission(native.Interactions, native.Interactions, new(native.Tasks));
            using var paths = new OwnedStorageFixture();
            using var release = new ManualResetEventSlim();
            var verifiedOnUiThread = true;
            using var untrusted = new CopilotRuntimeLocator(paths, f.Time, NullLogger<CopilotRuntimeLocator>.Instance,
                () => [typeof(AccountWorkbenchTests).Assembly.Location], _ =>
                {
                    verifiedOnUiThread = Dispatcher.UIThread.CheckAccess();
                    release.Wait(TimeSpan.FromSeconds(10));
                    throw new InvalidDataException("unsigned");
                }, _ => null);

            using var controller = new CopilotAccountWindowController(native.Main, broker, admission,
                NullLogger<CopilotAccountWindowController>.Instance, untrusted);

            controller.RuntimeObservation.IsCompleted.Should().BeFalse("startup does not wait for the signature check");
            native.Main.CopilotCliDependency.Should().BeNull("the CLI stays unobserved until verification finishes");
            native.Main.CopilotCliSetupStatus.Should().Be("Checking the GitHub Copilot CLI.");
            release.Set();
            await controller.RuntimeObservation;
            Dispatcher.UIThread.RunJobs();

            verifiedOnUiThread.Should().BeFalse();
            native.Main.CopilotCliDependency!.Readiness.Should().NotBe(Kora.Core.Dependencies.DependencyReadiness.Ready,
                "an unverified CLI stays unavailable once the check finishes");
            native.Main.IsCopilotAccountActionAvailable.Should().BeFalse();
        });
    }

    [Fact]
    public async Task Copilot_sign_in_from_Settings_runs_in_place_without_opening_a_pane()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = NativeUxTestFixture.Create(OwnedStorageFixture.ScratchParent());
            var f = new CopilotAccountBrokerTests.Fixture { Approved = true };
            await using var broker = f.Create();
            await using var admission = new AudioControlAdmission(native.Interactions, native.Interactions, new(native.Tasks));
            await native.InitializeAsync(null, providerProfileConfiguration: new ProviderProfileConfigurationService(
                new LocalProviderProfilePreferences(native), new SessionsProviderProfileTests.Catalogue(native.Time),
                admission, native.Audit, native.Time));
            using var controller = new CopilotAccountWindowController(native.Main, broker, admission,
                NullLogger<CopilotAccountWindowController>.Instance);
            var settings = new SettingsWindow(native.Main);
            controller.BindSettingsHost(() => settings.View);
            var windows = new List<Window>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));
            try
            {
                settings.Show();
                settings.View.RefreshNativePresentation();
                settings.View.IsNativePresented.Should().BeTrue();
                settings.View.ShowFilter("settings.providers.profile");
                Dispatcher.UIThread.RunJobs();
                settings.UpdateLayout();

                native.Main.ConfigureCopilotAccount();
                await settings.View.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();

                f.GitHub.Should().BeEmpty();
                var button = settings.FindControl<Button>("CopilotAccountButton")!;
                button.IsEffectivelyVisible.Should().BeTrue();
                button.IsEffectivelyEnabled.Should().BeTrue();
                button.BringIntoView();
                PointerClick(button);
                for (var attempt = 0; f.Saved is null && attempt < 20; attempt++)
                {
                    await controller.Operation;
                    Dispatcher.UIThread.RunJobs();
                }
                f.Saved!.Subject.Should().Be("selected-user");
                (await settings.Clipboard!.TryGetTextAsync()).Should().Be("ABCD-1234");
                native.Main.IsCopilotSignedIn.Should().BeTrue();
                windows.Should().Equal(settings);

                settings.Hide();
                Dispatcher.UIThread.RunJobs();
                controller.PresentedInline.Should().BeNull("hiding Settings retires the in-place sign-in");
                settings.View.CopilotSignInPanel!.Children.Should().BeEmpty();
            }
            finally { settings.Close(); }
        });
    }

    private static void PointerClick(Button button)
    {
        var top = TopLevel.GetTopLevel(button)!;
        top.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var point = button.TranslatePoint(new Avalonia.Point(button.Bounds.Width / 2, button.Bounds.Height / 2), top)!.Value;
        top.MouseDown(point, Avalonia.Input.MouseButton.Left);
        top.MouseUp(point, Avalonia.Input.MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Withdraw(ResponseWindow shell, string action)
    {
        if (action is "minimize")
        { shell.WindowState = WindowState.Minimized; shell.WindowState = WindowState.Normal; }
        else if (action is "tab")
        {
            var other = new TextBlock { Text = "Another private review" };
            shell.ShowNativeReview(other, "Another private review", other, static () => true, _ => { });
        }
        else { shell.Hide(); shell.Show(); shell.Activate(); }
    }
}
