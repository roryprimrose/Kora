using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Voice;
using Kora.Core.Configuration;
using Kora.Controls;
using Kora.NativeUxFixture;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class QuietHoursSettingsTests
{
    [Fact]
    public async Task InlineFieldsApplyAndResetTurnsOffThroughTheActualAdmittedSqliteWorkflow()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Environment.CurrentDirectory);
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var preferences = new LocalQuietHoursPreferences(f);
            var configuration = new QuietHoursConfigurationService(preferences, admission, f.Audit, f.Time,
                NullLogger<QuietHoursConfigurationService>.Instance);
            await f.InitializeAsync(null, quietHoursConfiguration: configuration);
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            f.Main.ShowSettings();
            var window = (SettingsWindow)typeof(SettingsWindowController).GetField("window", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
            window.FindControl<TextBox>("QuietHoursDays")!.Text = "Mon,Fri";
            window.FindControl<TextBox>("QuietHoursStart")!.Text = "22:00";
            window.FindControl<TextBox>("QuietHoursEnd")!.Text = "06:00";
            f.Main.QuietHoursZone = "UTC";
            window.FindControl<ComboBox>("QuietHoursZone")!.SelectedItem.Should().Be("UTC");
            var on = window.FindControl<CheckBox>("QuietHoursOn")!;
            SettingApply.GetOnCommand(on).Should().BeSameAs(f.Main.ApplyQuietHoursCommand);
            SettingApply.GetOffCommand(on).Should().BeSameAs(f.Main.TurnQuietHoursOffCommand);
            window.FindControl<SettingActionsButton>("QuietHoursActions")!.ResetCommand.Should().BeSameAs(f.Main.TurnQuietHoursOffCommand);

            await f.Main.ApplyQuietHoursCommand.ExecuteAsync();
            var schedule = QuietHoursSchedule.Weekly("Mon,Fri", "22:00", "06:00", "UTC");
            new LocalQuietHoursPreferences(f).Load().Should().Be(schedule);
            configuration.Get().Effective.Should().Be(schedule);
            f.Main.IsQuietHoursOn.Should().BeTrue();

            await f.Main.TurnQuietHoursOffCommand.ExecuteAsync();
            preferences.Load().Should().BeNull();
            configuration.Get().Effective.Should().Be(QuietHoursSchedule.Off);
            f.Main.HasVoiceConsent.Should().BeFalse();
            f.Main.IsVoiceEnabled.Should().BeFalse();
            f.Access.SetOpen(false);
            await f.Main.ApplyQuietHoursCommand.ExecuteAsync();
            preferences.Load().Should().BeNull("a locked host saves nothing");
        });
    }

    [Fact]
    public async Task ScheduleFieldsAreDisabledWhileOffAndOnlyHoldCharactersTheScheduleAccepts()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Environment.CurrentDirectory);
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var preferences = new LocalQuietHoursPreferences(f);
            var configuration = new QuietHoursConfigurationService(preferences, admission, f.Audit, f.Time,
                NullLogger<QuietHoursConfigurationService>.Instance);
            await f.InitializeAsync(null, quietHoursConfiguration: configuration);
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            f.Main.ShowSettings();
            var window = (SettingsWindow)typeof(SettingsWindowController).GetField("window", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
            var days = window.FindControl<TextBox>("QuietHoursDays")!;
            var start = window.FindControl<TextBox>("QuietHoursStart")!;
            var validation = window.FindControl<TextBlock>("QuietHoursValidation")!;
            window.FindControl<CheckBox>("QuietHoursOn")!.IsEffectivelyEnabled.Should().BeTrue();
            days.IsEffectivelyEnabled.Should().BeFalse("the schedule can't be edited while quiet hours are off");
            start.IsEffectivelyEnabled.Should().BeFalse();
            window.FindControl<ComboBox>("QuietHoursZone")!.IsEffectivelyEnabled.Should().BeFalse();

            f.Main.QuietHoursZone = "UTC";
            await f.Main.ApplyQuietHoursCommand.ExecuteAsync();
            f.Main.IsQuietHoursOn.Should().BeTrue();
            days.IsEffectivelyEnabled.Should().BeTrue();
            start.IsEffectivelyEnabled.Should().BeTrue();
            var saved = preferences.Load();

            var typed = new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "X" };
            start.RaiseEvent(typed);
            typed.Handled.Should().BeTrue("a time can't contain letters");
            start.Text = "0X:0s";
            start.Text.Should().Be("09:00", "a paste with characters a time can't contain is undone");
            days.Text = "Mon,Tue,Wed,Thu,Fri,1";
            days.Text.Should().Be("Mon,Tue,Wed,Thu,Fri");
            validation.IsVisible.Should().BeFalse();

            start.Text = "9:00";
            start.Classes.Should().Contain("invalid");
            validation.IsVisible.Should().BeTrue();
            validation.Text.Should().Be("Times: enter 24-hour times like 07:30 or 22:00.");
            await f.Main.ApplyQuietHoursIfOnCommand.ExecuteAsync();
            preferences.Load().Should().Be(saved, "an invalid entry is never applied");
            start.Text = "09:00";
            start.Classes.Should().NotContain("invalid");
            validation.IsVisible.Should().BeFalse();
        });
    }

    [Fact]
    public async Task UnavailableNativeControlsCannotOfferAWorkingSchedule()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Environment.CurrentDirectory);
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                window.UpdateLayout();
                window.FindControl<CheckBox>("QuietHoursOn")!.IsEffectivelyEnabled.Should().BeFalse();
                window.FindControl<TextBox>("QuietHoursDays")!.IsEffectivelyEnabled.Should().BeFalse();
                window.FindControl<ComboBox>("QuietHoursZone")!.IsEffectivelyEnabled.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }
}
