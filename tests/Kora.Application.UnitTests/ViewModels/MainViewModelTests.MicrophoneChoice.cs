using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Settings_microphone_selection_retires_only_the_resolved_setup_notice_without_enabling_listening()
    {
        var f = CreateVoicePrivacyFixture();
        f.AudioPreferences.MicrophoneId = "missing";
        await f.ViewModel.InitializeAsync();
        f.ViewModel.ResponseTitle.Should().Be("The selected microphone is unavailable.");
        var speech = f.TextToSpeech.SpeakCalls;
        f.WindowActions.Clear();

        f.ViewModel.MicrophoneChoice = f.ViewModel.MicrophoneChoices.Single(choice =>
            string.Equals(choice.Device.Id, "mic", StringComparison.Ordinal));

        f.AudioPreferences.MicrophoneId.Should().Be("mic");
        f.ViewModel.IsMicrophoneUnavailable.Should().BeFalse();
        f.ViewModel.ResponseTitle.Should().BeEmpty();
        f.ViewModel.ResponseBody.Should().BeEmpty();
        f.ViewModel.ResponseActions.Should().BeEmpty();
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
        f.ViewModel.IsListening.Should().BeFalse();
        f.VoiceConsent.Consent.Should().BeTrue();
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(speech);
        f.WindowActions.Should().BeEmpty();
    }

    [Fact]
    public async Task Settings_microphone_selection_preserves_an_unrelated_current_failure()
    {
        var f = CreateVoicePrivacyFixture();
        f.AudioPreferences.MicrophoneId = "missing";
        await f.ViewModel.InitializeAsync();
        f.ViewModel.ReportHostInteractionFailure("Independent current failure");
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;

        f.ViewModel.MicrophoneChoice = f.ViewModel.MicrophoneChoices.Single(choice =>
            string.Equals(choice.Device.Id, "mic", StringComparison.Ordinal));

        f.AudioPreferences.MicrophoneId.Should().Be("mic");
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Settings_microphone_selection_keeps_unresolved_speech_setup_visible()
    {
        var f = CreateVoicePrivacyFixture();
        f.AudioPreferences.MicrophoneId = "missing";
        f.Preferences.VoiceId = "missing-voice";
        await f.ViewModel.InitializeAsync();
        f.ViewModel.ResponseBody.Should().Contain("Choose an available microphone");

        f.ViewModel.MicrophoneChoice = f.ViewModel.MicrophoneChoices.Single(choice =>
            string.Equals(choice.Device.Id, "mic", StringComparison.Ordinal));

        f.AudioPreferences.MicrophoneId.Should().Be("mic");
        f.ViewModel.ResponseTitle.Should().Be("Speech output is unavailable.");
        f.ViewModel.ResponseBody.Should().NotContain("Choose an available microphone");
        f.ViewModel.ResponseBody.Should().Contain("Open the affected speech provider or voice setting");
        f.ViewModel.ResponseActions.Should().ContainSingle().Which.SettingsPath.Should().Be("settings.speech-audio.output.voice");
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Fact]
    public async Task Settings_microphone_selection_save_failure_is_not_cleared_as_recovered()
    {
        var f = CreateVoicePrivacyFixture();
        f.AudioPreferences.MicrophoneId = "missing";
        await f.ViewModel.InitializeAsync();
        f.AudioPreferences.MicrophoneSaveException = new IOException("synthetic");

        f.ViewModel.MicrophoneChoice = f.ViewModel.MicrophoneChoices.Single(choice =>
            string.Equals(choice.Device.Id, "mic", StringComparison.Ordinal));

        f.AudioPreferences.MicrophoneId.Should().Be("missing");
        f.ViewModel.IsMicrophoneUnavailable.Should().BeTrue();
        f.ViewModel.ResponseTitle.Should().Be("The microphone preference could not be saved.");
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Settings_microphone_choices_describe_each_device_and_the_system_default()
    {
        var f = CreateVoicePrivacyFixture();
        f.Voice.Microphones =
        [
            new("headset", "Microphone (HyperX)", Kind: MicrophoneKind.Headset, Connection: AudioDeviceConnection.Usb),
            new("webcam", "Microphone (BRIO)", Kind: MicrophoneKind.Webcam, Connection: AudioDeviceConnection.Usb),
            new("bt", "Headphones", Connection: AudioDeviceConnection.Bluetooth),
            new("array", "Microphone Array", Kind: MicrophoneKind.BuiltIn),
        ];
        f.Voice.DefaultMicrophoneId = "headset";
        await f.ViewModel.InitializeAsync();

        f.ViewModel.MicrophoneChoices.Select(choice => (choice.Title, choice.Detail, choice.Kind, choice.IsAvailable))
            .Should().Equal(
                ("System default", "Uses Microphone (HyperX)", MicrophoneKind.Headset, true),
                ("Microphone (HyperX)", "Headset · USB", MicrophoneKind.Headset, true),
                ("Microphone (BRIO)", "Webcam · USB", MicrophoneKind.Webcam, true),
                ("Headphones", "Microphone · Bluetooth", MicrophoneKind.Microphone, true),
                ("Microphone Array", "Built-in microphone", MicrophoneKind.BuiltIn, true));
        f.ViewModel.MicrophoneChoice!.Device.Should().BeSameAs(SystemAudioDevices.Microphone);
        f.ViewModel.IsMicrophoneUnavailable.Should().BeFalse();

        f.ViewModel.SelectedMicrophone = null;
        f.ViewModel.MicrophoneChoice.Should().BeNull();
        f.ViewModel.IsMicrophoneUnavailable.Should().BeFalse("no selection is reported by the availability status instead");
    }

    [Fact]
    public async Task Choosing_a_settings_microphone_saves_it_and_a_cleared_list_selection_changes_nothing()
    {
        var f = CreateVoicePrivacyFixture();
        await f.ViewModel.InitializeAsync();
        var changed = new List<string?>();
        f.ViewModel.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        f.ViewModel.MicrophoneChoice = null;
        f.ViewModel.SelectedMicrophone.Should().BeSameAs(SystemAudioDevices.Microphone);
        f.AudioPreferences.MicrophoneId.Should().BeNull();
        changed.Should().BeEmpty("a cleared dropdown selection is resynchronized when the replacement items are published");

        f.ViewModel.MicrophoneChoice = f.ViewModel.MicrophoneChoices.Single(choice => string.Equals(choice.Device.Id, "mic", StringComparison.Ordinal));
        f.AudioPreferences.MicrophoneId.Should().Be("mic");
        f.ViewModel.MicrophoneChoice!.Device.Id.Should().Be("mic");
        var audits = f.Audit.Events.Count;
        f.ViewModel.MicrophoneChoice = f.ViewModel.MicrophoneChoice;
        f.Audit.Events.Should().HaveCount(audits, "reselecting the current item is not another preference change");
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Denied_settings_microphone_choice_resynchronizes_to_the_saved_device()
    {
        var f = CreateVoicePrivacyFixture();
        await f.ViewModel.InitializeAsync();
        f.MicrophoneAccess.Status = new(MicrophoneAccessState.Denied, "synthetic");
        await f.ViewModel.RefreshMicrophonesAsync();
        var raised = 0;
        f.ViewModel.PropertyChanged += (_, args) =>
        { if (string.Equals(args.PropertyName, nameof(MainViewModel.MicrophoneChoice), StringComparison.Ordinal)) { raised++; } };

        f.ViewModel.MicrophoneChoice = f.ViewModel.MicrophoneChoices.Single(choice => string.Equals(choice.Device.Id, "mic", StringComparison.Ordinal));

        f.AudioPreferences.MicrophoneId.Should().BeNull();
        f.ViewModel.MicrophoneChoice!.Device.Should().BeSameAs(SystemAudioDevices.Microphone);
        raised.Should().BePositive();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Removed_saved_microphone_is_flagged_unavailable_only_while_listening_is_permitted(bool consent)
    {
        var f = CreateVoicePrivacyFixture(consent);
        await f.ViewModel.InitializeAsync();
        f.ViewModel.MicrophoneChoice = f.ViewModel.MicrophoneChoices.Single(choice => string.Equals(choice.Device.Id, "mic", StringComparison.Ordinal));
        f.ViewModel.IsMicrophoneUnavailable.Should().BeFalse();
        var raised = false;
        MicrophoneChoice? readDuringReplacement = null;
        var replacementObserved = false;
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            raised |= string.Equals(args.PropertyName, nameof(MainViewModel.IsMicrophoneUnavailable), StringComparison.Ordinal);
            if (string.Equals(args.PropertyName, nameof(MainViewModel.MicrophoneChoices), StringComparison.Ordinal))
            {
                replacementObserved = true;
                readDuringReplacement = f.ViewModel.MicrophoneChoice;
            }
        };

        f.Voice.Microphones = [new("other", "Other")];
        f.Voice.DefaultMicrophoneId = "other";
        await f.ViewModel.RefreshMicrophonesAsync();

        replacementObserved.Should().BeTrue();
        readDuringReplacement.Should().BeNull("the selection is withheld until the replacement items are published");
        var pin = f.ViewModel.MicrophoneChoice!;
        pin.Device.Id.Should().Be("mic");
        pin.IsUnavailable.Should().BeTrue();
        pin.Detail.Should().Be("This microphone isn't connected or is disabled. Choose an available microphone in Settings > Speech & audio.");
        f.ViewModel.IsMicrophoneUnavailable.Should().Be(consent);
        raised.Should().BeTrue();

        f.Voice.Microphones = [new("mic", "Headset"), new("other", "Other")];
        await f.ViewModel.RefreshMicrophonesAsync();
        f.ViewModel.IsMicrophoneUnavailable.Should().BeFalse();
        f.ViewModel.MicrophoneChoice!.IsAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task System_choice_without_a_windows_default_is_unavailable()
    {
        var f = CreateVoicePrivacyFixture();
        await f.ViewModel.InitializeAsync();
        f.Voice.Microphones = [];
        f.Voice.DefaultMicrophoneId = null;
        await f.ViewModel.RefreshMicrophonesAsync();

        var system = f.ViewModel.MicrophoneChoice!;
        system.Device.Should().BeSameAs(SystemAudioDevices.Microphone);
        system.Detail.Should().Be("Windows has no default microphone. Choose a connected microphone in Settings > Speech & audio.");
        system.IsUnavailable.Should().BeTrue();
        f.ViewModel.IsMicrophoneUnavailable.Should().BeTrue();
    }

    [Fact]
    public async Task Choosing_away_from_an_unavailable_pin_replaces_the_items_only_after_the_selection_commits()
    {
        var f = CreateVoicePrivacyFixture();
        await f.ViewModel.InitializeAsync();
        f.ViewModel.MicrophoneChoice = f.ViewModel.MicrophoneChoices.Single(choice =>
            string.Equals(choice.Device.Id, "mic", StringComparison.Ordinal));
        f.Voice.Microphones = [new("other", "Other")];
        f.Voice.DefaultMicrophoneId = "other";
        await f.ViewModel.RefreshMicrophonesAsync();
        var committing = f.ViewModel.MicrophoneChoices;
        committing.Should().HaveCount(3);

        f.Dispatcher.DeferPosts = true;
        f.ViewModel.MicrophoneChoice = committing.Single(choice => choice.Device.IsSystemDefault);

        f.ViewModel.SelectedMicrophone.Should().BeSameAs(SystemAudioDevices.Microphone);
        f.ViewModel.MicrophoneChoices.Should().BeSameAs(committing, "a dropdown commit must not see its items replaced");
        f.ViewModel.MicrophoneChoice!.Device.Should().BeSameAs(SystemAudioDevices.Microphone);
        f.Dispatcher.FlushPosts();
        f.ViewModel.MicrophoneChoices.Select(choice => choice.Device.Id)
            .Should().Equal(SystemAudioDevices.Microphone.Id, "other");
    }
}