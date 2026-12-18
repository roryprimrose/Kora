using System.Reflection;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.Voice;
using Kora.Core.Voice;
using Kora.NativeUxFixture;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class VoiceCaptureTimingUiTests
{
    [Fact]
    public async Task NativeTimingFieldAppliesResetsAndReloadsWithoutOpeningAudio()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var source = new DirectoryInfo(AppContext.BaseDirectory);
            while (source is not null && !File.Exists(Path.Combine(source.FullName, "Kora.slnx"))) { source = source.Parent; }
            var root = Path.Combine(source?.FullName ?? throw new InvalidOperationException("Owning source root unavailable."),
                ".scratch", "orchestration", "capture-timing");
            Directory.CreateDirectory(root);
            using var fixture = new NativeUxFixtureSession(root, syntheticVoice: true);
            await using var admission = new AudioControlAdmission(fixture.Interactions, fixture.Interactions, new(fixture.Tasks));
            var preferences = new LocalVoiceCaptureTimingPreferences(fixture);
            var timing = new VoiceCaptureTimingConfigurationService(preferences, admission, fixture.Audit,
                NullLogger<VoiceCaptureTimingConfigurationService>.Instance);
            await fixture.InitializeAsync(null, voiceCaptureTimingConfiguration: timing);
            using var controller = new SettingsWindowController(fixture.Main, NullLogger<SettingsWindowController>.Instance);
            fixture.Main.ShowSettings();
            // Read only the controller's existing window handle; exercise its real lifetime and bindings.
            var window = (SettingsWindow)typeof(SettingsWindowController).GetField("window",
                BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
            try
            {
                window.ShowVoiceRecovery();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var descendants = window.GetVisualDescendants().ToArray();
                var editor = descendants.OfType<TextBox>().Single(control =>
                    string.Equals(ControlAutomationPeer.CreatePeerForElement(control)!.GetName(), "Longest speech in seconds", StringComparison.Ordinal));
                editor.IsEnabled.Should().BeTrue();
                editor.Text = "40";
                fixture.Main.MaximumCaptureSecondsInput.Should().Be("40");
                preferences.Load().Should().BeNull("typing alone does not save");
                var apply = (AsyncCommand)Kora.Controls.SettingApply.GetCommand(editor)!;
                apply.Should().BeSameAs(fixture.Main.ApplyMaximumCaptureCommand);
                await apply.ExecuteAsync();
                Dispatcher.UIThread.RunJobs();
                preferences.Load().Should().Be(new VoiceCaptureTiming(5, 15, 1, 40), fixture.Main.ResponseBody);
                new LocalVoiceCaptureTimingPreferences(fixture).Load().Should().Be(preferences.Load());
                var actions = descendants.OfType<Kora.Controls.SettingActionsButton>().Single(button =>
                    string.Equals(button.SettingName, "Longest speech", StringComparison.Ordinal));
                actions.ResetCommand.Should().BeSameAs(fixture.Main.ResetMaximumCaptureCommand);
                actions.Focus().Should().BeTrue();
                window.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None,
                    Avalonia.Input.PhysicalKey.Enter, "\r");
                var resetMenu = (MenuFlyout)actions.Flyout!;
                resetMenu.IsOpen.Should().BeTrue();
                var reset = resetMenu.Items.OfType<MenuItem>().Single(item =>
                    ReferenceEquals(item.Command, fixture.Main.ResetMaximumCaptureCommand));
                reset.Header.Should().Be("Reset setting");
                var resetCommand = reset.Command.Should().BeOfType<AsyncCommand>().Which;
                resetMenu.Hide();
                await resetCommand.ExecuteAsync();
                preferences.Load().Should().Be(VoiceCaptureTiming.Default);
                fixture.Main.MaximumCaptureSecondsInput.Should().Be(VoiceCaptureTiming.Format(VoiceCaptureTiming.Default.MaximumCaptureSeconds));
                fixture.Voice.StartCalls.Should().Be(0);
                fixture.Main.HasVoiceConsent.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }
}
