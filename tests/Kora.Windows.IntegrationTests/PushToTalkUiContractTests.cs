using System.ComponentModel;
using System.Reflection;
using System.Xml.Linq;

using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Controls;
using Kora.Application;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class PushToTalkUiContractTests
{
    [Fact]
    public void Settings_has_no_push_to_talk_control_or_command_capture_handlers()
    {
        var root = SourceRoot();
        var settings = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml"));
        settings.Descendants().Attributes().Where(attribute =>
            string.Equals(attribute.Value, "PushToTalkButton", StringComparison.Ordinal)
            || attribute.Value.Contains("BeginPushToTalk", StringComparison.Ordinal)
            || attribute.Value.Contains("EndPushToTalk", StringComparison.Ordinal)
            || attribute.Value.Contains("OnPushToTalk", StringComparison.Ordinal))
            .Should().BeEmpty();
        var codeBehind = File.ReadAllText(Path.Combine(root, "src", "Kora", "SettingsView.axaml.cs"));
        codeBehind.Should().NotContain("pushToTalkButton")
            .And.NotContain("OnPushToTalk")
            .And.NotContain("BeginPushToTalk")
            .And.NotContain("EndPushToTalk")
            .And.NotContain("OnCaptureSurfaceUnavailable");
    }

    [Fact]
    public async Task Settings_retains_voice_configuration_and_recovery_without_a_capture_entrypoint()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var recoveryRequests = 0;
            var window = new SettingsWindow(fixture.Main, () => recoveryRequests++);
            try
            {
                window.Show();
                window.ShowVoiceRecovery();
                window.UpdateLayout();
                window.FindControl<Button>("PushToTalkButton").Should().BeNull();
                var buttons = window.GetLogicalDescendants().OfType<Button>().ToArray();
                buttons.Should().NotContain(button =>
                    ReferenceEquals(button.Command, fixture.Main.BeginPushToTalkCommand)
                    || ReferenceEquals(button.Command, fixture.Main.EndPushToTalkCommand));
                foreach (var command in new[]
                {
                    fixture.Main.EnableVoiceConsentCommand,
                    fixture.Main.WithdrawVoiceConsentCommand,
                    fixture.Main.ToggleListeningCommand,
                    fixture.Main.OpenMicrophonePrivacySettingsCommand,
                })
                {
                    buttons.Should().Contain(button => ReferenceEquals(button.Command, command));
                }
                buttons.Should().NotContain(button => ReferenceEquals(button.Command, fixture.Main.RefreshMicrophonesCommand));
                var microphoneActions = window.GetVisualDescendants().OfType<SettingActionsButton>().Single(button =>
                    string.Equals(button.SettingName, "Microphone", StringComparison.Ordinal));
                var microphoneMenu = (MenuFlyout)microphoneActions.Flyout!;
                microphoneMenu.ShowAt(microphoneActions);
                window.UpdateLayout();
                var refresh = microphoneMenu.Items.OfType<MenuItem>().Single(item =>
                    ReferenceEquals(item.Command, fixture.Main.RefreshMicrophonesCommand));
                refresh.Command.Should().BeSameAs(fixture.Main.RefreshMicrophonesCommand);
                ControlAutomationPeer.CreatePeerForElement(refresh)!.GetName().Should().Be("Refresh microphones");
                microphoneMenu.Hide();
                var recovery = window.FindControl<Button>("ChooseMicrophone")!;
                recovery.IsEnabled.Should().BeTrue();
                recovery.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                recoveryRequests.Should().Be(1);
                fixture.Main.VoiceConsentDescription.Should().Contain("Settings only manages listening permission and readiness");
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Chat_keeps_hold_to_talk_visible_with_voice_readiness_or_disabled_listening()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync();
            fixture.Main.BindVoiceOwnershipGate(static () => true);
            await fixture.Main.SetVoiceConsentAsync(true);
            fixture.Main.IsVoiceEnabled.Should().BeTrue();
            var response = new ResponseWindow(fixture.Main);
            try
            {
                response.Show();
                // Production attaches the chat before showing the window; the microphone lives in the chat.
                response.SessionView.IsVisible = true;
                HeadlessSession.SetActivation(response, true);
                response.UpdateLayout();
                var button = response.SessionView.FindControl<Button>("SessionPushToTalk")!;
                button.IsVisible.Should().BeTrue();
                button.IsEnabled.Should().BeTrue("voice readiness is not an active automatic wake listener");
                button.Content.Should().BeOfType<PathIcon>();
                fixture.Voice.StartCalls.Should().Be(0);
                await fixture.Main.ToggleListeningCommand.ExecuteAsync();
                response.UpdateLayout();
                fixture.Main.IsVoiceEnabled.Should().BeFalse();
                button.IsVisible.Should().BeTrue();
                button.IsEnabled.Should().BeTrue(fixture.Main.ListeningStatus);
                ControlAutomationPeer.CreatePeerForElement(button)!.GetName().Should().Be("Push to talk; hold while speaking");
                response.IsVisible.Should().BeTrue();
                response.IsActive.Should().BeTrue("the headless key event requires an active native input owner");
                button.Focus().Should().BeTrue();
                response.FocusManager!.GetFocusedElement().Should().BeSameAs(button);
                var handled = false;
                response.AddHandler(InputElement.KeyDownEvent, (_, args) => handled = args.Handled,
                    RoutingStrategies.Bubble, handledEventsToo: true);
                response.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                handled.Should().BeTrue("the exact held button must admit the Space key before capture can start");
                await fixture.Voice.Started.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
                fixture.Voice.StartCalls.Should().Be(1);
                fixture.Main.IsListening.Should().BeTrue();
                fixture.Main.CanPushToTalk.Should().BeFalse();
                button.IsEnabled.Should().BeTrue("the held control must still receive release");
                response.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                fixture.Voice.EndCalls.Should().Be(1);
                fixture.Voice.IsCaptureQuiescent.Should().BeTrue();
                fixture.Main.IsListening.Should().BeFalse();
            }
            finally { response.Close(); }
        });
    }

    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Kora.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Source root unavailable.");
    }
}
