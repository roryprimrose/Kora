using AwesomeAssertions;
using Kora.Core.Commands;
using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Platform;
using Kora.Core.Communication;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static async Task LoadSavedOutputAsync(Fixture fixture, string outputId)
    {
        await fixture.ViewModel.DependencyStartupCheck.WaitAsync(TestContext.Current.CancellationToken);
        fixture.AudioPreferences.OutputDeviceId = outputId;
        await fixture.ViewModel.RefreshCommand.ExecuteAsync();
        await fixture.ViewModel.ResponseOutputUpdate;
    }

    [Fact]
    public async Task Saved_output_refresh_waits_for_startup_instead_of_ignoring_the_pinned_device()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        fixture.Probe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await fixture.ViewModel.InitializeAsync();

        var loading = LoadSavedOutputAsync(fixture, "0");
        loading.IsCompleted.Should().BeFalse();
        fixture.ViewModel.RefreshCommand.CanExecute(null).Should().BeFalse();
        fixture.ViewModel.SelectedOutputDevice.Should().Be(SystemAudioDevices.Output);

        fixture.Probe.Gate.SetResult();
        await loading.WaitAsync(TestContext.Current.CancellationToken);

        fixture.ViewModel.SelectedOutputDevice!.Id.Should().Be("0");
    }

    [Fact]
    public async Task Showing_settings_loads_speaker_choices_like_microphones_without_refresh_or_technical_ids()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        fixture.TextToSpeech.OutputDevices =
        [
            new("{0.0.0.00000000}.{display}", "LS49A950U (AMD High Definition Audio Device)", Kind: AudioOutputKind.Display),
            new("{0.0.0.00000000}.{headset}", "Headphones (HyperX Cloud Alpha Wireless)", Kind: AudioOutputKind.Headset,
                Connection: AudioDeviceConnection.Usb),
            new("{0.0.0.00000000}.{realtek}", "Speakers (Realtek(R) Audio)", Kind: AudioOutputKind.BuiltIn),
        ];
        fixture.TextToSpeech.DefaultOutputDeviceId = "{0.0.0.00000000}.{headset}";
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.OutputDeviceChoices.Should().BeEmpty("startup only observes the speakers");
        var title = fixture.ViewModel.ResponseTitle;

        await fixture.ViewModel.PrepareOutputDeviceChoicesCommand.ExecuteAsync();

        var choices = fixture.ViewModel.OutputDeviceChoices;
        choices[0].Should().BeSameAs(fixture.ViewModel.SelectedOutputChoice, "the closed dropdown shows the saved choice");
        choices.Select(choice => (choice.Title, choice.Detail, choice.Icon)).Should().BeEquivalentTo(new[]
        {
            ("System default", "Uses Headphones (HyperX Cloud Alpha Wireless)", AudioDeviceIcon.Headset),
            ("LS49A950U (AMD High Definition Audio Device)", "Monitor or TV audio", AudioDeviceIcon.Display),
            ("Headphones (HyperX Cloud Alpha Wireless)", "Headset · USB", AudioDeviceIcon.Headset),
            ("Speakers (Realtek(R) Audio)", "Built-in speakers", AudioDeviceIcon.Computer),
        });
        choices.Should().AllSatisfy(choice =>
        {
            choice.ToString().Should().NotContain("{0.0.0").And.NotContain("system-default").And.NotContain("[");
            choice.IsUnavailable.Should().BeFalse();
        });
        fixture.ViewModel.ResponseTitle.Should().Be(title, "loading the choices shows no result");
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull("loading the choices saves nothing");

        var enumerations = fixture.TextToSpeech.OutputEnumerationCalls;
        await fixture.ViewModel.PrepareOutputDeviceChoicesCommand.ExecuteAsync();
        fixture.TextToSpeech.OutputEnumerationCalls.Should().Be(enumerations, "loaded choices are not reloaded");
    }

    [Fact]
    public async Task Showing_settings_while_speaking_or_after_a_failed_check_leaves_speech_and_preferences_alone()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.SpeakGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var preview = fixture.ViewModel.PreviewVoiceCommand.ExecuteAsync();
        await fixture.TextToSpeech.SpeakStarted.Task;
        var enumerations = fixture.TextToSpeech.OutputEnumerationCalls;

        await fixture.ViewModel.PrepareOutputDeviceChoicesCommand.ExecuteAsync();

        fixture.ViewModel.IsSpeaking.Should().BeTrue("showing Settings never interrupts playback");
        fixture.TextToSpeech.OutputEnumerationCalls.Should().Be(enumerations);
        fixture.ViewModel.OutputDeviceChoices.Should().BeEmpty("the choices load on the next request");
        fixture.TextToSpeech.SpeakGate.SetResult();
        await preview;

        var title = fixture.ViewModel.ResponseTitle;
        fixture.TextToSpeech.OutputEnumerationException = new InvalidOperationException("Enumeration failed.");
        await fixture.ViewModel.PrepareOutputDeviceChoicesCommand.ExecuteAsync();
        fixture.ViewModel.OutputDeviceChoices.Should().BeEmpty();
        fixture.ViewModel.ResponseTitle.Should().Be(title, "a background load failure is logged, not shown as a result");
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
        fixture.ViewModel.CanChangeAudioOutputDevice.Should().BeTrue("the user can still refresh from the actions menu");
    }

    [Fact]
    public async Task Output_command_does_not_answer_or_overwrite_exact_pending_approval()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var pendingDetails = new PendingDetailsQuestion(fixture);
        await using var admission = fixture.OutputAdmission;
        fixture.Probe.Status = new("local.inference", "Local model inference (Ollama)", Kora.Core.Dependencies.DependencyReadiness.Ready, "ready");
        await fixture.ViewModel.InitializeAsync();
        await pendingDetails.PresentAsync();
        var preview = fixture.ViewModel.ResponseBody;
        fixture.ViewModel.CanChangeAudioOutputDevice.Should().BeFalse();
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        await fixture.RunAsync("reset settings.speech-audio.output.device");
        fixture.ViewModel.HasDetailsQuestion.Should().BeTrue();
        fixture.ViewModel.ResponseBody.Should().Be(preview);
        fixture.ViewModel.HostedModelsEnabled.Should().Be(false);
        fixture.Session.LockCalls.Should().Be(0);
    }

    [Fact]
    public async Task New_question_during_metadata_enumeration_preserves_its_complete_exact_preview()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var pendingDetails = new PendingDetailsQuestion(fixture);
        await using var admission = fixture.OutputAdmission;
        fixture.Probe.Status = new("local.inference", "Local model inference (Ollama)",
            Kora.Core.Dependencies.DependencyReadiness.Ready, "ready");
        await fixture.ViewModel.InitializeAsync();
        Task? question = null;
        fixture.TextToSpeech.BeforeOutputEnumeration = () => question = pendingDetails.PresentAsync();
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        await question!;
        fixture.ViewModel.HasDetailsQuestion.Should().BeTrue();
        fixture.ViewModel.ResponseTitle.Should().NotBe("Output preference not confirmed.");
        fixture.ViewModel.DetailsQuestionText.Should().Contain("exact completed answer");
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
        fixture.ViewModel.HostedModelsEnabled.Should().Be(false);
        fixture.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("environment")]
    [InlineData("topology")]
    [InlineData("native")]
    public async Task Removed_saved_output_reports_unavailable_before_speech_without_default_substitution(string refresh)
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        fixture.AudioPreferences.OutputDeviceId = "0";
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.TaskResponseMode = ResponseOutputMode.VoiceOnly;
        var speechCalls = fixture.TextToSpeech.SpeakCalls;
        fixture.TextToSpeech.OutputDevices = [new("other", "Other speakers")];
        fixture.TextToSpeech.DefaultOutputDeviceId = "other";

        if (refresh is "environment") { await fixture.ViewModel.RefreshCommand.ExecuteAsync(); }
        else if (refresh is "topology") { await PublishTopologyAsync(fixture, 1); }
        else { await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync(); }

        var state = fixture.OutputConfiguration!.Get(0);
        state.Desired.Should().Be("0");
        state.Effective.Should().BeNull();
        state.SystemDefault.Should().Be("other");
        state.Available.Should().BeFalse();
        fixture.ViewModel.SelectedOutputDevice!.Id.Should().Be("0");
        fixture.ViewModel.AudioOutputConfigurationStatus.Should().Contain("Speaker unavailable");
        fixture.ViewModel.OutputDeviceAvailabilityMessage.Should().Contain("unavailable").And.Contain("no endpoint");
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeFalse();
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        await fixture.RunAsync("what power action is pending");
        await fixture.ViewModel.ResponseOutputUpdate;
        fixture.ViewModel.ResponseTitle.Should().Be("No power action is pending.");
        fixture.ViewModel.ResponseBody.Should().Be("This route cannot send a Windows power request; use Windows power controls to shut down or restart.");
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        await fixture.ViewModel.PreviewVoiceCommand.ExecuteAsync();
        fixture.TextToSpeech.SpeakCalls.Should().Be(speechCalls);
        fixture.TextToSpeech.SpokenOutputDevice.Should().BeNull();
        fixture.AudioPreferences.OutputDeviceId.Should().Be("0");
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
        fixture.AudioPreferences.ClearedOutputDeviceCount.Should().Be(0);
    }

    [Fact]
    public async Task Refresh_and_explicit_reselection_recover_saved_output_without_replaying_visual_results()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        fixture.AudioPreferences.OutputDeviceId = "0";
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.OutputDevices = [new("other", "Other speakers")];
        fixture.TextToSpeech.DefaultOutputDeviceId = "other";
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        await fixture.RunAsync("what power action is pending");
        var body = fixture.ViewModel.ResponseBody;
        var speechCalls = fixture.TextToSpeech.SpeakCalls;

        fixture.TextToSpeech.OutputDevices = [new("0", "Returned speakers"), new("other", "Other speakers")];
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeTrue();
        fixture.OutputConfiguration!.Get(0).Effective.Should().Be("0");
        fixture.AudioPreferences.OutputDeviceId.Should().Be("0");
        fixture.TextToSpeech.SpeakCalls.Should().Be(speechCalls);
        fixture.ViewModel.ResponseBody.Should().Be(body);

        fixture.TextToSpeech.OutputDevices = [new("other", "Other speakers")];
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        fixture.ViewModel.SelectedOutputChoice = fixture.ViewModel.OutputDeviceChoices.Single(choice =>
            string.Equals(choice.Id, "other", StringComparison.Ordinal));
        await fixture.ViewModel.SaveOutputDeviceCommand.ExecuteAsync();
        fixture.AudioPreferences.SavedOutputDeviceId.Should().Be("other");
        fixture.OutputConfiguration.Get(0).Effective.Should().Be("other");
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeTrue();
        fixture.ViewModel.ResponseBody.Should().Be(body);
        fixture.TextToSpeech.SpeakCalls.Should().Be(speechCalls);
        await fixture.RunAsync("what power action is pending");
        fixture.TextToSpeech.SpeakCalls.Should().Be(speechCalls + 1);
        fixture.TextToSpeech.SpokenOutputDevice!.Id.Should().Be("other");
    }

    [Theory]
    [InlineData(ResponseOutputMode.VisualOnly, CallState.Clear)]
    [InlineData(ResponseOutputMode.VoiceOnly, CallState.Active)]
    [InlineData(ResponseOutputMode.VoiceOnly, CallState.Suspected)]
    [InlineData(ResponseOutputMode.VoiceOnly, CallState.Unknown)]
    public async Task Recovered_output_does_not_override_visual_only_or_protected_call_policy(ResponseOutputMode mode, CallState call)
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        fixture.AudioPreferences.OutputDeviceId = "0";
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.OutputDevices = [];
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        fixture.ViewModel.TaskResponseMode = mode;
        fixture.CallState.SetState(call);
        await fixture.Dispatcher.LastInvocation;
        fixture.TextToSpeech.OutputDevices = [new("0", "Returned speakers")];
        var speechCalls = fixture.TextToSpeech.SpeakCalls;
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeTrue();
        await fixture.RunAsync("what power action is pending");
        await fixture.ViewModel.ResponseOutputUpdate;
        fixture.ViewModel.IsSpeechResponseEnabled.Should().BeFalse();
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        fixture.ViewModel.ResponseTitle.Should().Be("No power action is pending.");
        fixture.ViewModel.ResponseBody.Should().Be("This route cannot send a Windows power request; use Windows power controls to shut down or restart.");
        fixture.TextToSpeech.SpeakCalls.Should().Be(speechCalls);
        fixture.AudioPreferences.OutputDeviceId.Should().Be("0");
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
    }

    [Fact]
    public async Task Explicit_system_selection_follows_default_changes_without_synthesizing_or_saving_an_endpoint()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        var speechCalls = fixture.TextToSpeech.SpeakCalls;
        fixture.TextToSpeech.OutputDevices = [new("other", "Other speakers")];
        fixture.TextToSpeech.DefaultOutputDeviceId = "other";
        await PublishTopologyAsync(fixture, 1, WindowsPrivacyChangeReason.DefaultSpeaker);
        fixture.ViewModel.SelectedOutputDevice.Should().Be(SystemAudioDevices.Output);
        fixture.OutputConfiguration!.Get(0).Effective.Should().Be("other");
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeTrue();
        fixture.ViewModel.OutputDeviceAvailabilityMessage.Should().Contain("follows the Windows default");
        fixture.ViewModel.AudioOutputConfigurationStatus.Should().Be(fixture.ViewModel.OutputDeviceAvailabilityMessage);
        fixture.TextToSpeech.OutputDevices = [];
        await PublishTopologyAsync(fixture, 2);
        fixture.OutputConfiguration.Get(0).Effective.Should().BeNull();
        fixture.ViewModel.OutputDeviceAvailabilityMessage.Should().Contain("unavailable");
        fixture.ViewModel.AudioOutputConfigurationStatus.Should().Contain("Speaker unavailable").And.Contain("no endpoint");
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeFalse();
        fixture.TextToSpeech.SpeakCalls.Should().Be(speechCalls);
        fixture.AudioPreferences.OutputDeviceId.Should().BeNull();
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
    }

    [Fact]
    public async Task Output_exact_commands_and_native_choice_save_reset_share_real_admission_without_autoplay()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        var microphones = fixture.Voice.StartCalls;
        await fixture.RunAsync("Kora, list output settings");
        fixture.ViewModel.ResponseBody.Should().Contain("settings.speech-audio.output.device").And.Contain("exact-endpoint-choice");
        await fixture.RunAsync("set settings.speech-audio.output.device to 0");
        fixture.AudioPreferences.SavedOutputDeviceId.Should().Be("0");
        fixture.ViewModel.SelectedOutputDevice!.Id.Should().Be("0");
        await fixture.RunAsync("status settings.speech-audio.output.device");
        fixture.ViewModel.ResponseBody.Should().Contain("\"source\":\"saved\"").And.Contain("\"effective\":\"0\"");
        fixture.ViewModel.SelectedOutputChoice = fixture.ViewModel.OutputDeviceChoices.Single(item => item.Device.IsSystemDefault);
        await fixture.ViewModel.SaveOutputDeviceCommand.ExecuteAsync();
        fixture.AudioPreferences.OutputDeviceId.Should().BeNull();
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        fixture.ViewModel.SelectedOutputChoice = fixture.ViewModel.OutputDeviceChoices.Single(item => !item.Device.IsSystemDefault);
        await fixture.ViewModel.SaveOutputDeviceCommand.ExecuteAsync();
        await fixture.ViewModel.ResetOutputDeviceCommand.ExecuteAsync();
        fixture.ViewModel.SelectedOutputDevice.Should().Be(SystemAudioDevices.Output);
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.Voice.StartCalls.Should().Be(microphones);

        fixture.Preferences.SavedVoiceId.Should().BeNull();
    }

    [Fact]
    public async Task Activated_output_mutation_preserves_original_channel_and_protected_call_refusal()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RaiseActivatedTranscriptAsync("Kora, list output settings", 1);
        await fixture.RaiseActivatedTranscriptAsync("Kora, set settings.speech-audio.output.device to 0", 1);
        fixture.AudioPreferences.SavedOutputDeviceId.Should().Be("0");
        fixture.CallState.SetState(CallState.Active);
        await fixture.ViewModel.SetAllowVoiceActivationDuringCallsAsync(false);
        await fixture.Dispatcher.LastInvocation;
        await fixture.RaiseActivatedTranscriptAsync("Kora, reset settings.speech-audio.output.device", 1);
        fixture.AudioPreferences.OutputDeviceId.Should().Be("0");
        await fixture.RunAsync("reset settings.speech-audio.output.device");
        fixture.AudioPreferences.OutputDeviceId.Should().BeNull();

    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_output_change_retires_active_response_without_capture_or_replay(bool fail)
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var speaking = fixture.RunAsync("what power action is pending");
        await fixture.TextToSpeech.SpeakStarted.Task;
        var body = fixture.ViewModel.ResponseBody;
        var starts = fixture.Voice.StartCalls;
        if (fail) { fixture.AudioPreferences.OutputDeviceSaveException = new IOException("owned storage failure"); }
        fixture.ViewModel.SelectedOutputChoice = fixture.ViewModel.OutputDeviceChoices.Single(item => !item.Device.IsSystemDefault);
        await fixture.ViewModel.SaveOutputDeviceCommand.ExecuteAsync();
        fixture.TextToSpeech.SpeakGate.TrySetResult();
        await speaking;
        fixture.ViewModel.ResponseBody.Should().Be(body);
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        fixture.Voice.StartCalls.Should().Be(starts);
        fixture.AudioPreferences.SavedOutputDeviceId.Should().Be(fail ? null : "0");
        if (fail) { fixture.ViewModel.Transcript.Should().Contain("not confirmed"); }
    }

    [Fact]
    public async Task Native_metadata_missing_saved_pin_and_default_refresh_remain_truthful_with_no_implicit_choice()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        fixture.AudioPreferences.OutputDeviceId = "missing";
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.CanChangeAudioOutputDevice.Should().BeTrue();
        fixture.ViewModel.AudioOutputConfigurationStatus.Should().Contain("Saved on this device").And.Contain("Speaker unavailable");
        fixture.ViewModel.SelectedOutputChoice.Should().BeNull();
        fixture.ViewModel.SelectedOutputDevice!.Id.Should().Be("missing");
        var notifications = 0;
        fixture.ViewModel.PropertyChanged += (_, args) =>
        {
            if (string.Equals(args.PropertyName, nameof(fixture.ViewModel.SelectedOutputDevice), StringComparison.Ordinal))
            {
                notifications++;
                fixture.ViewModel.SelectedOutputDevice = new("forged", "Fake");
            }
        };
        await fixture.RunAsync("set settings.speech-audio.output.device to default output");
        fixture.ViewModel.State.Should().Be(Kora.Core.AssistantState.Failure);
        fixture.AudioPreferences.OutputDeviceId.Should().Be("missing");
        await fixture.RunAsync("reset settings.speech-audio.output.device");
        fixture.ViewModel.SelectedOutputDevice.Should().Be(SystemAudioDevices.Output);
        fixture.TextToSpeech.OutputDevices = [];
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        fixture.ViewModel.AudioOutputConfigurationStatus.Should().Contain("Speaker unavailable");
        fixture.ViewModel.CanChangeAudioOutputDevice.Should().BeTrue();
        fixture.ViewModel.SelectedOutputDevice = fixture.ViewModel.SelectedOutputDevice;
        notifications.Should().BeGreaterThan(0);
        fixture.ViewModel.Dispose();
        fixture.ViewModel.CanChangeAudioOutputDevice.Should().BeFalse();
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
    }

    [Fact]
    public async Task Unbound_or_unknown_host_and_pending_controls_never_acquire_configuration_authority()
    {
        var unbound = new Fixture();
        await using var unboundAdmission = unbound.OutputAdmission;
        unbound.ViewModel.CanChangeAudioOutputDevice.Should().BeFalse();
        unbound.ViewModel.OutputDeviceChoices.Should().BeEmpty();
        unbound.ViewModel.AudioOutputConfigurationStatus.Should().Contain("unavailable");
        await unbound.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        await unbound.ViewModel.ExecuteOutputDeviceCommandAsync(new(AppearanceCommandOperation.List), SecurityAuditInitiator.LocalUser, TestContext.Current.CancellationToken);
        unbound.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        fixture.Session.IsUnlocked = false;
        fixture.ViewModel.CanChangeAudioOutputDevice.Should().BeFalse();
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        await fixture.ViewModel.ExecuteOutputDeviceCommandAsync(new(AppearanceCommandOperation.Get), SecurityAuditInitiator.TypedCommand, TestContext.Current.CancellationToken);
        fixture.ViewModel.Dispose();
        fixture.OutputConfiguration!.Observe(new([], null));
    }

    [Fact]
    public async Task Native_detection_failure_before_first_snapshot_exposes_recovery_and_never_defaults_corrupt_state()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        fixture.TextToSpeech.OutputEnumerationException = new IOException("owned metadata unavailable");
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        fixture.ViewModel.State.Should().Be(Kora.Core.AssistantState.Failure);
        fixture.ViewModel.SelectedOutputDevice.Should().BeNull();
        fixture.ViewModel.AudioOutputConfigurationStatus.Should().Contain("Speaker unavailable");
        fixture.ViewModel.AudioOutputConfigurationStatus.Should().Contain("not confirmed");
        var privacy = fixture.PrivacyObservation.Current;
        fixture.PrivacyObservation.Publish(new(privacy, privacy, WindowsPrivacyChangeReason.DefaultSpeaker));
        await fixture.ViewModel.TopologyRefresh;
        await fixture.ViewModel.ExecuteOutputDeviceCommandAsync(new(AppearanceCommandOperation.Clarify, Error: "Exact output syntax"), SecurityAuditInitiator.TypedCommand, TestContext.Current.CancellationToken);
        fixture.ViewModel.ResponseBody.Should().Be("Exact output syntax");
        fixture.TextToSpeech.OutputEnumerationException = null;
        await fixture.ViewModel.SaveOutputDeviceCommand.ExecuteAsync();
        fixture.ViewModel.ResponseBody.Should().Be("The speaker choice or its saved result could not be confirmed. Use Refresh from the speaker setting's menu, then check the saved choice and audit result before making another change.");
        await fixture.RunAsync("list output settings");
        fixture.ViewModel.ResponseTitle.Should().Be("Output configuration.");
    }

    [Fact]
    public async Task Protected_voice_control_denial_and_host_changes_during_detection_cannot_save_or_reveal()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        fixture.Voice.Microphones = [new("0", "Headset")];
        fixture.Voice.DefaultMicrophoneId = "0";
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.SetVoiceConsentAsync(true);
        await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync();
        await fixture.ViewModel.SetAllowVoiceActivationDuringCallsAsync(false);
        fixture.CallState.SetState(CallState.Unknown);
        await fixture.Dispatcher.LastInvocation;
        await fixture.ViewModel.ExecuteOutputDeviceCommandAsync(new(AppearanceCommandOperation.Reset), SecurityAuditInitiator.VoiceCommand, TestContext.Current.CancellationToken);
        fixture.ViewModel.ResponseTitle.Should().Be("Output preference not confirmed.");
        fixture.OutputConfiguration!.Get(0).Source.Should().Be("default");
        fixture.ViewModel.AudioOutputConfigurationStatus.Should().Contain("Using the default")
            .And.Contain("not confirmed").And.Contain("Refresh and inspect saved state");
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
        {
            await fixture.ViewModel.ExecuteOutputDeviceCommandAsync(new(AppearanceCommandOperation.Set, "0"), SecurityAuditInitiator.VoiceCommand, TestContext.Current.CancellationToken);
        }
        fixture.ViewModel.ResponseTitle.Should().Be("Output preference not confirmed.");
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
        fixture.Audit.BeforeWrite = item =>
        {
            if (string.Equals(item.ActionId, "configuration.audio-output", StringComparison.Ordinal)
                && item.Outcome == SecurityAuditOutcome.Requested) { fixture.CallState.SetState(CallState.Active); }
        };
        await fixture.ViewModel.ExecuteOutputDeviceCommandAsync(new(AppearanceCommandOperation.Reset), SecurityAuditInitiator.LocalUser, TestContext.Current.CancellationToken);
        fixture.ViewModel.ResponseTitle.Should().Be("Output preference denied.");
    }

    [Fact]
    public async Task Disposed_host_during_committed_choice_does_not_publish_late_success()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("list output settings");
        var before = fixture.ViewModel.ResponseBody;
        fixture.Audit.BeforeWrite = item =>
        {
            if (string.Equals(item.ActionId, "configuration.audio-output", StringComparison.Ordinal) && item.Outcome == SecurityAuditOutcome.Succeeded)
            {
                fixture.ViewModel.Dispose();
            }
        };
        await fixture.RunAsync("set settings.speech-audio.output.device to 0");
        fixture.AudioPreferences.SavedOutputDeviceId.Should().Be("0");
        fixture.ViewModel.ResponseBody.Should().Be(before);
        fixture.ViewModel.CanChangeAudioOutputDevice.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public async Task Output_cancelled_or_failed_playback_preserves_full_response_behind_locked_privacy(
        bool cancellation, bool pinned, bool locked)
    {
        var fixture = new Fixture(subscribeToWindowActions: locked, enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        if (pinned) { await LoadSavedOutputAsync(fixture, "0"); }
        fixture.ViewModel.TaskResponseMode = ResponseOutputMode.VoiceOnly;
        fixture.WindowActions.Clear();
        fixture.TextToSpeech.BeforeSpeak = () => fixture.Session.IsUnlocked = !locked;
        fixture.TextToSpeech.SpeakException = cancellation ? new OperationCanceledException()
            : new AudioOutputDeviceUnavailableException(AudioOutputFailureReason.Unavailable, "owned output open failure");
        await fixture.RunAsync("what power action is pending");
        fixture.ViewModel.ResponseTitle.Should().Be("No power action is pending.");
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        fixture.ViewModel.CanRevealPrivatePresentation.Should().BeTrue("a Windows lock keeps presented content");
        fixture.WindowActions.Should().NotContain(WindowAction.Show);
    }

    [Fact]
    public async Task Native_single_control_and_disposed_metadata_callback_never_publish_stale_choices()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        Task? denied = null;
        fixture.TextToSpeech.BeforeOutputEnumeration = () =>
        {
            fixture.ViewModel.CanChangeAudioOutputDevice.Should().BeFalse();
            denied = fixture.ViewModel.SaveOutputDeviceCommand.ExecuteAsync();
        };
        await fixture.ViewModel.RefreshOutputDevicesCommand.ExecuteAsync();
        await denied!;
        fixture.Dispatcher.BeforePost = fixture.ViewModel.Dispose;
        fixture.OutputConfiguration!.Observe(new([], null));
        fixture.ViewModel.CanChangeAudioOutputDevice.Should().BeFalse();
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
    }

    [Theory]
    [InlineData(typeof(IOException), false)]
    [InlineData(typeof(InvalidDataException), false)]
    [InlineData(typeof(UnauthorizedAccessException), false)]
    [InlineData(typeof(InvalidOperationException), false)]
    [InlineData(typeof(OperationCanceledException), false)]
    [InlineData(typeof(TimeoutException), false)]
    [InlineData(typeof(IOException), true)]
    public async Task Exact_command_detection_failure_or_disposal_is_not_success_shaped(Type exceptionType, bool dispose)
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.OutputEnumerationException = (Exception)Activator.CreateInstance(exceptionType)!;
        if (dispose) { fixture.TextToSpeech.BeforeOutputEnumeration = fixture.ViewModel.Dispose; }
        await fixture.RunAsync("list output settings");
        if (!dispose) { fixture.ViewModel.ResponseTitle.Should().Be("Output preference not confirmed."); }
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();

    }

    [Fact]
    public async Task Exact_output_save_during_spoken_response_stops_retired_playback_and_keeps_full_visual_result()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("list output settings");
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = fixture.RunAsync("what power action is pending");
        await fixture.TextToSpeech.SpeakStarted.Task;
        var body = fixture.ViewModel.ResponseBody;
        await fixture.ViewModel.ExecuteOutputDeviceCommandAsync(new(AppearanceCommandOperation.Reset), SecurityAuditInitiator.LocalUser, TestContext.Current.CancellationToken);
        fixture.TextToSpeech.SpeakGate.TrySetResult();
        await pending;
        fixture.ViewModel.ResponseBody.Should().Be(body);
        fixture.ViewModel.Transcript.Should().Contain("\"outcome\":\"saved\"");
        fixture.AudioPreferences.OutputDeviceId.Should().BeNull();
        fixture.TextToSpeech.StopCalls.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Synthetic_pinned_preview_failure_has_explicit_recovery_without_endpoint_substitution()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await using var admission = fixture.OutputAdmission;
        await LoadSavedOutputAsync(fixture, "0");
        fixture.TextToSpeech.SpeakException = new AudioOutputDeviceUnavailableException(AudioOutputFailureReason.PlaybackFailed, "owned synthetic failure");
        await fixture.ViewModel.PreviewVoiceCommand.ExecuteAsync();
        fixture.ViewModel.SelectedOutputDevice.Should().BeNull();
        fixture.AudioPreferences.OutputDeviceId.Should().Be("0");
        fixture.ViewModel.ResponseTitle.Should().Be("The selected speakers or headphones could not be used. Choose an available audio output, then choose Preview if you want to hear a sample. Selecting it does not replay speech.");
    }

    [Fact]
    public async Task Call_change_during_confirmed_native_notification_does_not_publish_a_stale_typed_success()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("list output settings");
        var original = fixture.ViewModel.ResponseBody;
        fixture.OutputConfiguration!.Changed += (_, _) =>
        {
            if (fixture.AudioPreferences.SavedOutputDeviceId is not null) { fixture.CallState.SetState(CallState.Active); }
        };
        await fixture.RunAsync("set settings.speech-audio.output.device to 0");
        fixture.AudioPreferences.SavedOutputDeviceId.Should().Be("0");
        fixture.ViewModel.ResponseBody.Should().Be(original);
    }

    [Fact]
    public async Task Unknown_current_voice_activation_readiness_cannot_authorize_output_from_captured_voice_provenance()
    {
        var fixture = new Fixture(enableOutputConfiguration: true);
        await using var admission = fixture.OutputAdmission;
        fixture.Voice.Microphones = [new("0", "Headset")];
        fixture.Voice.DefaultMicrophoneId = "0";
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.SetVoiceConsentAsync(true);
        if (!fixture.ViewModel.IsVoiceEnabled) { await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync(); }
        fixture.ViewModel.IsVoiceEnabled.Should().BeTrue();
        fixture.PrivacyObservation.Current = fixture.PrivacyObservation.Current with { MicrophoneAccess = MicrophoneAccessState.Unknown };
        await fixture.ViewModel.ExecuteOutputDeviceCommandAsync(new(AppearanceCommandOperation.Reset),
            SecurityAuditInitiator.VoiceCommand, TestContext.Current.CancellationToken);
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
        fixture.ViewModel.ResponseTitle.Should().Be("Output preference not confirmed.");
        fixture.Voice.StartCalls.Should().Be(0);
    }


}
