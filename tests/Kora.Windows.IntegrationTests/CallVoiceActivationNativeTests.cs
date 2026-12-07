using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.Interactivity;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Communication;
using Kora.NativeUxFixture;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class CallVoiceActivationNativeTests
{
    [Fact]
    public async Task Native_voice_enablement_click_persists_default_off_choice_without_enabling_capture_or_call_activation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            await f.Main.SetAllowVoiceActivationDuringCallsAsync(false);
            f.Main.BindCallVoiceActivationVoiceEnablementPreferences(new(f));
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var toggle = window.FindControl<CheckBox>("CallVoiceActivationVoiceEnablement")!;
                async Task Click()
                {
                    window.UpdateLayout();
                    toggle.IsEffectivelyVisible.Should().BeTrue();
                    toggle.IsEffectivelyEnabled.Should().BeTrue();
                    toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await window.View.CallVoiceActivationVoiceEnablementWork;
                }
                // Showing Calls reads the saved choice without changing it.
                await window.View.CallVoiceActivationVoiceEnablementWork;
                f.Main.CallVoiceActivationVoiceEnablementStatus.Should().Contain("Off");
                toggle.IsChecked.Should().BeFalse();
                await Click();
                new LocalCallVoiceActivationVoiceEnablementPreferences(f).Load().Should().Be(CallVoiceActivationVoiceEnablement.On);
                f.Main.CallVoiceActivationVoiceEnablementStatus.Should().Contain("On");
                toggle.IsChecked.Should().BeTrue();
                await Click();
                new LocalCallVoiceActivationVoiceEnablementPreferences(f).Load().Should().Be(CallVoiceActivationVoiceEnablement.Off);
                toggle.IsChecked.Should().BeFalse();
                f.Main.AllowVoiceActivationDuringCalls.Should().BeFalse();
                f.Main.HasVoiceConsent.Should().BeFalse();
                f.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Calls_voice_activation_checkbox_turns_on_and_off_without_listening()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            await f.Main.SetAllowVoiceActivationDuringCallsAsync(false);
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            try
            {
                window.UpdateLayout();
                var box = window.FindControl<CheckBox>("CallVoiceActivation")!;
                box.IsEffectivelyVisible.Should().BeTrue();
                box.IsEffectivelyEnabled.Should().BeTrue();
                box.IsChecked.Should().BeFalse();
                var turnOn = (AsyncCommand)Kora.Controls.SettingApply.GetOnCommand(box)!;
                turnOn.Should().BeSameAs(f.Main.TurnCallVoiceActivationOnCommand);
                Kora.Controls.SettingApply.GetOffCommand(box).Should().BeSameAs(f.Main.ToggleCallVoiceActivationCommand);
                await turnOn.ExecuteAsync();
                CallAwareSettings? Stored() => new LocalCallAwarePreferences(f, NullLogger<LocalCallAwarePreferences>.Instance).Load();
                Stored().Should().Be(new CallAwareSettings(true, true));
                f.Main.AllowVoiceActivationDuringCalls.Should().BeTrue();
                await f.Main.ToggleCallVoiceActivationCommand.ExecuteAsync();
                Stored().Should().Be(new CallAwareSettings(true, false));
                f.Main.IsVoiceEnabled.Should().BeFalse();
                f.Main.HasVoiceConsent.Should().BeFalse();
                f.Main.IsManualCallActive.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData("hide")]
    [InlineData("deactivate")]
    [InlineData("tab")]
    [InlineData("close")]
    [InlineData("filter")]
    public async Task Native_lifetime_changes_cannot_revive_a_review(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            await f.Main.SetAllowVoiceActivationDuringCallsAsync(false);
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            try
            {
                await f.Main.ReviewCallVoiceActivationCommand.ExecuteAsync();
                switch (change)
                {
                    case "hide": window.Hide(); window.Show(); break;
                    case "deactivate": HeadlessSession.SetActivation(window, false); break;
                    case "tab": window.ShowSection(SettingsSection.Appearance); window.ShowSection(SettingsSection.Calls); break;
                    case "close": window.Close(); break;
                    case "filter":
                        var browser = window.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!;
                        browser.ShowFilter("settings.appearance.theme-and-reading.theme");
                        browser.ShowFilter("settings.calls.input.voice-activation");
                        break;
                }
                if (!string.Equals(change, "close", StringComparison.Ordinal))
                { HeadlessSession.SetActivation(window, true); Dispatcher.UIThread.RunJobs(); }
                await FluentActions.Awaiting(() => f.Main.ConfirmCallVoiceActivationCommand.ExecuteAsync())
                    .Should().ThrowAsync<InvalidOperationException>();
                new LocalCallAwarePreferences(f, NullLogger<LocalCallAwarePreferences>.Instance).Load()
                    .Should().Be(new CallAwareSettings(true, false));
                f.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }
}
