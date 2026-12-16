using System.ComponentModel;
using System.Reflection;
using System.Xml.Linq;

using Avalonia;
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
using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Voice;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class PushToTalkUiContractTests
{
    private static readonly string[] AutomaticListeningSettingIds =
    [
        "settings.speech-audio.input.automatic-listening",
    ];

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
    public async Task Settings_retains_voice_configuration_and_inline_microphone_choice_without_a_capture_entrypoint()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                window.ShowVoiceRecovery();
                window.UpdateLayout();
                window.FindControl<Button>("PushToTalkButton").Should().BeNull();
                window.FindControl<Button>("ChooseMicrophone").Should().BeNull("Settings chooses inline, never in a child window");
                var buttons = window.GetLogicalDescendants().OfType<Button>().ToArray();
                buttons.Should().NotContain(button =>
                    ReferenceEquals(button.Command, fixture.Main.BeginPushToTalkCommand)
                    || ReferenceEquals(button.Command, fixture.Main.EndPushToTalkCommand));
                var toggles = window.GetLogicalDescendants().OfType<CheckBox>().ToArray();
                foreach (var (on, off) in new[]
                {
                    (fixture.Main.EnableVoiceConsentCommand, fixture.Main.WithdrawVoiceConsentCommand),
                    (fixture.Main.TurnWakeWordOnCommand, fixture.Main.TurnWakeWordOffCommand),
                })
                {
                    toggles.Should().Contain(toggle => ReferenceEquals(SettingApply.GetOnCommand(toggle), on)
                        && ReferenceEquals(SettingApply.GetOffCommand(toggle), off));
                }
                buttons.Should().NotContain(button => ReferenceEquals(button.Command, fixture.Main.RefreshMicrophonesCommand));
                var choice = window.FindControl<ComboBox>("MicrophoneChoice")!;
                toggles.Should().NotContain(toggle =>
                    ReferenceEquals(SettingApply.GetOnCommand(toggle), fixture.Main.ToggleListeningCommand),
                    "readiness must not be presented as a second Listening switch");
                var automatic = window.FindControl<CheckBox>("AutomaticListeningToggle")!;
                toggles.Where(toggle => ReferenceEquals(SettingApply.GetOnCommand(toggle), fixture.Main.TurnWakeWordOnCommand))
                    .Should().ContainSingle().Which.Should().BeSameAs(automatic);
                var automaticCard = window.FindControl<Border>("AutomaticListeningSetting")!;
                var permissionCard = window.FindControl<CheckBox>("VoiceConsentToggle")!
                    .GetLogicalAncestors().OfType<Border>().First();
                var microphoneCard = choice.GetLogicalAncestors().OfType<Border>().First();
                var input = (StackPanel)automaticCard.Parent!;
                permissionCard.Parent.Should().BeSameAs(input);
                microphoneCard.Parent.Should().BeSameAs(input);
                input.Children.IndexOf(permissionCard).Should().Be(input.Children.IndexOf(microphoneCard) + 1);
                input.Children.IndexOf(automaticCard).Should().Be(input.Children.IndexOf(permissionCard) + 1);
                automatic.IsChecked.Should().Be(fixture.Main.IsWakeWordOn);
                foreach (var id in AutomaticListeningSettingIds)
                {
                    window.ShowFilter(id);
                    window.UpdateLayout();
                    automaticCard.IsEffectivelyVisible.Should().BeTrue("the row's canonical ID reaches its single control");
                }
                window.ShowVoiceRecovery();
                window.UpdateLayout();
                ((Grid)choice.Parent!).Children.OfType<Button>().Should().AllBeOfType<SettingActionsButton>("microphone actions live in the cog");
                choice.ItemsSource.Should().BeSameAs(fixture.Main.MicrophoneChoices);
                choice.SelectedItem.Should().BeSameAs(fixture.Main.MicrophoneChoice);
                var microphoneActions = window.GetVisualDescendants().OfType<SettingActionsButton>().Single(button =>
                    string.Equals(button.SettingName, "Microphone", StringComparison.Ordinal));
                var microphoneMenu = (MenuFlyout)microphoneActions.Flyout!;
                microphoneMenu.ShowAt(microphoneActions);
                window.UpdateLayout();
                var menuItems = microphoneMenu.Items.OfType<MenuItem>().ToArray();
                var refresh = menuItems.Single(item => ReferenceEquals(item.Command, fixture.Main.RefreshMicrophonesCommand));
                ControlAutomationPeer.CreatePeerForElement(refresh)!.GetName().Should().Be("Refresh microphones");
                menuItems.Should().ContainSingle(item =>
                    ReferenceEquals(item.Command, fixture.Main.OpenMicrophonePrivacySettingsCommand));
                microphoneMenu.Hide();
                fixture.Main.VoiceConsentDescription.Should().Contain("listens only while you hold push-to-talk");
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Settings_keeps_an_unplugged_saved_microphone_selected_and_flagged()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync();
            fixture.Main.BindVoiceOwnershipGate(static () => true);
            await fixture.Main.SetVoiceConsentAsync(true);
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                window.ShowVoiceRecovery();
                window.UpdateLayout();
                var choice = window.FindControl<ComboBox>("MicrophoneChoice")!;
                choice.SelectedItem = fixture.Main.MicrophoneChoices.Single(item =>
                    string.Equals(item.Device.Id, FixtureBoundaries.FixtureVoice.SyntheticMicrophone.Id, StringComparison.Ordinal));
                fixture.Main.SelectedMicrophone.Should().Be(FixtureBoundaries.FixtureVoice.SyntheticMicrophone);
                fixture.Main.IsMicrophoneUnavailable.Should().BeFalse();

                fixture.Voice.SyntheticMicrophoneRemoved = true;
                await fixture.Main.RefreshMicrophonesAsync();
                window.UpdateLayout();

                fixture.Main.IsMicrophoneUnavailable.Should().BeTrue();
                var pin = (MicrophoneChoice)choice.SelectedItem!;
                pin.Should().BeSameAs(fixture.Main.MicrophoneChoice);
                pin.Device.Id.Should().Be(FixtureBoundaries.FixtureVoice.SyntheticMicrophone.Id);
                pin.IsUnavailable.Should().BeTrue();

                fixture.Main.BindCallOwnershipGate(static () => false);
                choice.SelectedItem = fixture.Main.MicrophoneChoices.Single(item => item.Device.IsSystemDefault);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                fixture.Main.MicrophoneChoice.Should().BeSameAs(pin, "the denied choice is not saved");
                choice.SelectedItem.Should().BeSameAs(pin, "the dropdown returns to the saved choice");

                fixture.Main.BindCallOwnershipGate(static () => true);
                choice.SelectedItem = fixture.Main.MicrophoneChoices.Single(item => item.Device.IsSystemDefault);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                fixture.Main.SelectedMicrophone.Should().Be(SystemAudioDevices.Microphone);
                fixture.Main.MicrophoneChoices.Should().ContainSingle("the unselected unavailable pin is dropped after the commit");
                choice.SelectedItem.Should().BeSameAs(fixture.Main.MicrophoneChoice);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(299, false)]
    [InlineData(300, false)]
    [InlineData(1000, false)]
    [InlineData(299, true)]
    [InlineData(300, true)]
    public async Task ChatSupportsTapAndHoldAtTheExactGestureBoundary(int milliseconds, bool usePointer)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync();
            fixture.Main.BindVoiceOwnershipGate(static () => true);
            await fixture.Main.SetVoiceConsentAsync(true);
            fixture.Main.IsVoiceEnabled.Should().BeTrue();
            var clock = new PushToTalkClock();
            var response = new ResponseWindow(fixture.Main, timeProvider: clock);
            var chat = new SessionsViewModel(fixture.Sessions, fixture.Evidence, fixture.Access, NullLogger<SessionsViewModel>.Instance);
            var presentation = new SessionsPresentationOwner(chat);
            response.AttachSessions(chat, presentation, static () => { });
            try
            {
                response.Show();
                HeadlessSession.SetActivation(response, true);
                response.UpdateLayout();
                var button = response.SessionView.FindControl<Button>("SessionPushToTalk")!;
                button.IsVisible.Should().BeTrue();
                button.IsEnabled.Should().BeTrue("voice readiness is not an active automatic wake listener");
                button.Content.Should().BeOfType<Avalonia.Controls.Shapes.Path>("the glyph is a crisp stroked outline like the other icon buttons");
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
                using var frame = response.CaptureRenderedFrame();
                button.BringIntoView();
                response.UpdateLayout();
                var point = button.TranslatePoint(new Avalonia.Point(2, 2), response)!.Value;
                if (usePointer)
                {
                    var hit = response.InputHitTest(point) as Avalonia.Visual;
                    (ReferenceEquals(hit, button) || hit?.GetVisualAncestors().Contains(button) == true)
                        .Should().BeTrue("the real pointer gesture must reach the microphone button");
                    response.MouseDown(point, MouseButton.Left);
                }
                else
                {
                    response.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    handled.Should().BeTrue("the exact held button must admit Space before capture can start");
                }
                await fixture.Voice.Started.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
                fixture.Voice.StartCalls.Should().Be(1);
                fixture.Main.IsListening.Should().BeTrue();
                fixture.Main.CanPushToTalk.Should().BeFalse();
                button.IsVisible.Should().BeTrue("the button owns this capture and must retain release and tap-to-stop");
                button.IsEnabled.Should().BeTrue("the held control must still receive release");
                clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
                if (usePointer) { response.MouseUp(point, MouseButton.Left); }
                else { response.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " "); }
                if (milliseconds < 300)
                {
                    fixture.Voice.EndCalls.Should().Be(0);
                    fixture.Main.IsListening.Should().BeTrue();
                    button.IsEnabled.Should().BeTrue("the next press must be able to end tap capture");
                    if (usePointer)
                    {
                        response.MouseDown(point, MouseButton.Left);
                        response.MouseUp(point, MouseButton.Left);
                    }
                    else
                    {
                        response.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                        response.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    }
                    fixture.Voice.StartCalls.Should().Be(1, "the second tap ends the original capture");
                }
                fixture.Voice.EndCalls.Should().Be(1);
                fixture.Voice.IsCaptureQuiescent.Should().BeTrue();
                fixture.Main.IsListening.Should().BeFalse();
                button.IsVisible.Should().BeTrue("the idle fallback is restored after its own capture ends");
            }
            finally { response.Close(); }
        });
    }

    [Fact]
    public async Task Chat_hides_push_to_talk_during_independent_listening_and_restores_it_after_capture_ends()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync();
            fixture.Main.BindVoiceOwnershipGate(static () => true);
            await fixture.Main.SetVoiceConsentAsync(true);
            var response = new ResponseWindow(fixture.Main);
            try
            {
                response.ShowResponse();
                response.SessionView.IsVisible = true;
                var button = response.SessionView.FindControl<Button>("SessionPushToTalk")!;
                button.IsVisible.Should().BeTrue("permission and readiness alone do not hide PTT");
                fixture.Voice.StartCalls.Should().Be(0);

                await fixture.Main.BeginPushToTalkCommand.ExecuteAsync();

                fixture.Main.IsListening.Should().BeTrue();
                button.IsVisible.Should().BeFalse("another input owner already has the microphone");
                response.ShowSessions(true, activate: false);
                button.IsVisible.Should().BeFalse("expanding does not offer a second capture control");
                await fixture.Main.EndPushToTalkCommand.ExecuteAsync();

                fixture.Main.IsListening.Should().BeFalse();
                fixture.Voice.IsCaptureQuiescent.Should().BeTrue();
                button.IsVisible.Should().BeTrue();
                response.ShowSessions(false, activate: false);
                button.IsVisible.Should().BeTrue();
                fixture.Voice.StartCalls.Should().Be(1);
                fixture.Voice.EndCalls.Should().Be(1);
                fixture.Main.HasVoiceConsent.Should().BeTrue();
            }
            finally { response.Close(); }
        });
    }

    [Theory]
    [InlineData("focus")]
    [InlineData("hide")]
    [InlineData("close")]
    [InlineData("lock")]
    [InlineData("consent")]
    public async Task TapCaptureIsClosedOnLifecycleOrPrivacyLoss(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync();
            fixture.Main.BindVoiceOwnershipGate(static () => true);
            await fixture.Main.SetVoiceConsentAsync(true);
            var response = new ResponseWindow(fixture.Main, timeProvider: new PushToTalkClock());
            try
            {
                response.Show();
                response.SessionView.IsVisible = true;
                HeadlessSession.SetActivation(response, true);
                response.UpdateLayout();
                response.SessionView.FindControl<Button>("SessionPushToTalk")!.Focus().Should().BeTrue();
                response.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                await fixture.Voice.Started.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
                response.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                fixture.Voice.EndCalls.Should().Be(0);
                switch (boundary)
                {
                    case "focus": HeadlessSession.SetActivation(response, false); break;
                    case "hide": response.Hide(); break;
                    case "close": response.Close(); break;
                    case "lock": fixture.Access.SetLocked(); break;
                    case "consent": await fixture.Main.SetVoiceConsentAsync(false); break;
                }
                if (boundary is "lock" or "consent")
                { await fixture.Main.PrivacyClosureTask; }
                else
                {
                    await fixture.Voice.CommandEndStarted.Task.WaitAsync(TimeSpan.FromSeconds(20),
                        TestContext.Current.CancellationToken);
                }
                fixture.Voice.IsCaptureQuiescent.Should().BeTrue();
                fixture.Main.IsListening.Should().BeFalse();
                fixture.Voice.StartCalls.Should().Be(1);
            }
            finally { response.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TapDuringOpeningRetainsIntentButLifecycleCancellationStillJoins(bool cancel)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync();
            fixture.Main.BindVoiceOwnershipGate(static () => true);
            await fixture.Main.SetVoiceConsentAsync(true);
            var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var listening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Main.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(fixture.Main.IsListening), StringComparison.Ordinal)
                    && fixture.Main.IsListening)
                { listening.TrySetResult(); }
            };
            fixture.Voice.PendingLiteralOpen = pending;
            var button = new Button();
            var window = new Window { Content = button };
            using var binding = new PushToTalkButtonBinding(window, button, fixture.Main,
                tapToTalk: true, time: new PushToTalkClock());
            try
            {
                window.Show();
                HeadlessSession.SetActivation(window, true);
                button.Focus().Should().BeTrue();
                window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                await fixture.Voice.Started.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
                window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                fixture.Voice.EndCalls.Should().Be(0);
                if (cancel)
                {
                    binding.Release();
                    binding.Quiescence.IsCompleted.Should().BeFalse();
                }
                pending.TrySetResult();
                if (cancel) { await binding.Quiescence; }
                else
                {
                    await listening.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
                    fixture.Main.IsListening.Should().BeTrue();
                    window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    await binding.Quiescence;
                }
                fixture.Voice.StartCalls.Should().Be(1);
                fixture.Voice.IsCaptureQuiescent.Should().BeTrue();
                fixture.Main.IsListening.Should().BeFalse();
            }
            finally { pending.TrySetResult(); window.Close(); }
        });
    }

    internal sealed class PushToTalkClock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref timestamp);
        internal void Advance(TimeSpan amount) => Interlocked.Add(ref timestamp, amount.Ticks);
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