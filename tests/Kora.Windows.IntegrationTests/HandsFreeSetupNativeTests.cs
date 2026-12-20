using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class HandsFreeSetupNativeTests
{
    [Fact]
    public async Task SpeechSettingsShowOneWakeWordCardWithoutASeparateSpeechDataPanel()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var assets = new HandsFreeSetupTests.Fixture();
            using var native = new NativeUxFixtureSession(Path.GetDirectoryName(assets.Files.Root)!);
            await native.InitializeAsync(null, speechComponentSetup: assets.Setup());
            var window = new SettingsWindow(native.Main);
            try
            {
                window.Show();
                window.ShowVoiceRecovery();
                window.UpdateLayout();
                window.FindControl<StackPanel>("SpeechComponentsPanel").Should().BeNull();
                var toggle = window.GetVisualDescendants().OfType<CheckBox>()
                    .Single(box => Equals(box.Content, "Listen for \"Kora\""));
                ControlAutomationPeer.CreatePeerForElement(toggle)!.GetName().Should().Be("Listen for Kora");
                toggle.IsChecked.Should().BeFalse();
                toggle.IsEnabled.Should().BeFalse("this fixture's speech input runtime offers no wake profile");
                native.Main.WakeWordStatus.Should().Be(
                    "Kora cannot confirm that its wake speech data is ready. Turn Listen for \"Kora\" off and on to check its data, or open Readiness. Push-to-talk remains available.");
                native.Main.WakeWordDescription.Should().Contain("may download about").And.Contain("stays on this PC")
                    .And.Contain("Permission alone does not start automatic listening");
                window.GetVisualDescendants().OfType<Kora.Controls.SettingActionsButton>()
                    .Should().ContainSingle(cog => cog.SettingName == "Listen for Kora");
                window.GetVisualDescendants().OfType<Button>()
                    .Should().NotContain(button => Equals(button.Content, "Prepare / retry") || Equals(button.Content, "Inspect"));
                assets.Acquisition.Calls.Should().Be(0);
                native.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }
}
