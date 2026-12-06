using System.Reflection;

using Avalonia.Controls;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SettingsChoiceLoadingTests
{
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
