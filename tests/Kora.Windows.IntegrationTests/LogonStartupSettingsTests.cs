using System.Reflection;
using Avalonia.Controls;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Controls;
using Kora.NativeUxFixture;
using Kora.Windows.Startup;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class LogonStartupSettingsTests
{
    [Fact]
    public async Task UnavailableStartupToggleIsDisabledWithAPlainReason()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                window.UpdateLayout();
                window.FindControl<CheckBox>("LogonStartupToggle")!.IsEffectivelyEnabled.Should().BeFalse();
                window.FindControl<SettingActionsButton>("LogonStartupActions")!.IsEffectivelyEnabled.Should().BeFalse();
                var note = window.FindControl<TextBlock>("LogonStartupNote")!;
                note.IsEffectivelyVisible.Should().BeTrue();
                note.Text.Should().Be("Starting automatically isn't available in this app instance. There is no available setup action here.");
                fixture.Main.HasVoiceConsent.Should().BeFalse();
                fixture.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task SettingsToggleUsesTheAdmittedSqliteWorkflowOnlyWhileVisibleWithoutRealRegistryAccess()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await using var admission = new LogonStartupAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var native = new WindowsLogonStartupRegistrationTests.Native();
            var preferences = new LocalLogonStartupPreferences(f);
            var configuration = new LogonStartupConfigurationService(preferences,
                new WindowsLogonStartupRegistration(native), admission, f.Audit, TimeProvider.System);
            await f.InitializeAsync(null, logonStartupConfiguration: configuration);
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            f.Main.ShowSettings();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await f.Main.LogonStartupUpdate;
            var window = (SettingsWindow)typeof(SettingsWindowController).GetField("window", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
            var toggle = window.FindControl<CheckBox>("LogonStartupToggle")!;
            toggle.IsEffectivelyEnabled.Should().BeTrue();
            toggle.IsChecked.Should().BeFalse();
            window.FindControl<TextBlock>("LogonStartupNote")!.IsEffectivelyVisible.Should().BeFalse();
            var actions = window.FindControl<SettingActionsButton>("LogonStartupActions")!;
            actions.ResetCommand.Should().BeSameAs(f.Main.ResetLogonStartupCommand);
            actions.IsEffectivelyEnabled.Should().BeTrue();

            window.Hide();
            f.Main.IsLogonStartupEnabled = true;
            await f.Main.LogonStartupUpdate;
            native.Writes.Should().Be(0);
            f.Main.ShowSettings();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await f.Main.LogonStartupUpdate;

            toggle.IsChecked = true;
            await f.Main.LogonStartupUpdate;
            preferences.Load().Should().BeTrue();
            native.Writes.Should().Be(1);
            toggle.IsChecked.Should().BeTrue();
            await f.Main.ResetLogonStartupCommand.ExecuteAsync();
            preferences.Load().Should().BeNull();
            native.User.Should().BeNull();
            toggle.IsChecked.Should().BeFalse();
            f.Main.HasVoiceConsent.Should().BeFalse();
            f.Main.IsVoiceEnabled.Should().BeFalse();
            f.Access.SetOpen(false);
            f.Main.IsLogonStartupEnabled = true;
            await f.Main.LogonStartupUpdate;
            native.Writes.Should().Be(2);
        });
    }
}