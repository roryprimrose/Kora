using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Commands;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Communication;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Pending_exact_approval_and_unbound_locked_disposed_hosts_cannot_mutate_volume()
    {
        var unbound = new Fixture();
        await using var unboundAdmission = unbound.OutputAdmission;
        unbound.ViewModel.PlaybackVolumeStatus.Should().Contain("unavailable");
        await unbound.ViewModel.RefreshPlaybackVolumeCommand.ExecuteAsync();
        unbound.ViewModel.Transcript.Should().Be("To change volume, finish the pending question or approval and use the unlocked window that owns the audio request.");
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var pendingDetails = new PendingDetailsQuestion(fixture);
        await using var admission = fixture.OutputAdmission;
        fixture.Probe.Status = new("local.inference", "Local model inference (Ollama)", Kora.Core.Dependencies.DependencyReadiness.Ready, "ready");
        await fixture.ViewModel.InitializeAsync();
        await pendingDetails.PresentAsync();
        var preview = fixture.ViewModel.ResponseBody;
        await fixture.RunAsync("reset settings.speech-audio.output.playback-volume");
        fixture.ViewModel.CanChangePlaybackVolume.Should().BeFalse();
        fixture.ViewModel.HasDetailsQuestion.Should().BeTrue();
        fixture.ViewModel.ResponseBody.Should().Be(preview);
        fixture.ViewModel.HostedModelsEnabled.Should().Be(false);
        fixture.Session.LockCalls.Should().Be(0);
        fixture.ViewModel.Dispose();
        await fixture.ViewModel.RefreshPlaybackVolumeCommand.ExecuteAsync();
        fixture.VolumeConfiguration!.HoldUnavailable();
        fixture.ViewModel.ResponseBody.Should().Be(preview);
    }

    [Fact]
    public async Task Native_volume_without_a_settings_surface_cannot_save()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindPlaybackVolumeNativeLifetime(static () => false);
        fixture.ViewModel.SelectedPlaybackVolume = 0;
        await fixture.ViewModel.SavePlaybackVolumeCommand.ExecuteAsync();
        fixture.VolumePreferences.Value.Should().BeNull("no native Settings surface admitted this action");
        fixture.VolumePreferences.Pending.Should().BeFalse();
        fixture.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId,
            "configuration.playback-volume", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("save", false)]
    [InlineData("reset", false)]
    [InlineData("refresh", false)]
    [InlineData("save", true)]
    [InlineData("reset", true)]
    [InlineData("refresh", true)]
    public async Task Native_volume_pending_admission_retires_on_close_or_replacement(string operation, bool replace)
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        fixture.VolumePreferences.Value = new PlaybackVolume(30);
        fixture.VolumeConfiguration!.Observe();
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        var visible = true;
        fixture.ViewModel.BindPlaybackVolumeNativeLifetime(() => visible);
        fixture.ViewModel.CanChangePlaybackVolumeNative.Should().BeTrue();
        fixture.ViewModel.SelectedPlaybackVolume = 0;
        var before = fixture.ViewModel.ResponseBody;
        var writes = fixture.Audit.Events.Count;
        var microphones = fixture.Voice.StartCalls;
        var creation = new TaskCompletionSource<Kora.Core.Authorization.WorkSessionAuthorization>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.ManualCallStore.PendingCreation = creation.Task;
        var pending = (operation switch
        {
            "save" => fixture.ViewModel.SavePlaybackVolumeCommand,
            "reset" => fixture.ViewModel.ResetPlaybackVolumeCommand,
            _ => fixture.ViewModel.RefreshPlaybackVolumeCommand,
        }).ExecuteAsync();
        try
        {
            pending.IsCompleted.Should().BeFalse();
            fixture.ViewModel.CanChangePlaybackVolumeNative.Should().BeFalse();
            if (replace) { fixture.ViewModel.BindPlaybackVolumeNativeLifetime(static () => true); }
            else { visible = false; }
        }
        finally { creation.TrySetResult(fixture.ManualCallStore.Authority!); }
        await pending;
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(30));
        fixture.VolumePreferences.Pending.Should().BeFalse();
        fixture.Audit.Events.Count.Should().Be(writes, "retired admission cannot reach the volume writer");
        fixture.ViewModel.ResponseBody.Should().Be(before, "a closed or replaced surface cannot publish a late result");
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.Voice.StartCalls.Should().Be(microphones);
        fixture.ManualCallStore.Tasks.GroupBy(task => task.Request.TaskId)
            .Select(tasks => tasks.Last()).Should().OnlyContain(task => task.IsTerminal);

        fixture.ManualCallStore.PendingCreation = null;
        fixture.ViewModel.BindPlaybackVolumeNativeLifetime(static () => true);
        await fixture.ViewModel.RefreshPlaybackVolumeCommand.ExecuteAsync();
        fixture.ViewModel.PlaybackVolumeStatus.Should().Contain("30%");
        fixture.ViewModel.SelectedPlaybackVolume = 0;
        await fixture.ViewModel.SavePlaybackVolumeCommand.ExecuteAsync();
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(0));
        fixture.VolumePreferences.Pending.Should().BeFalse();
        fixture.ViewModel.SavedPlaybackVolume.Should().Be(0);
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeFalse();
        await fixture.ViewModel.ResetPlaybackVolumeCommand.ExecuteAsync();
        fixture.VolumePreferences.Value.Should().BeNull();
        fixture.ViewModel.SavedPlaybackVolume.Should().Be(100);
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.Voice.StartCalls.Should().Be(microphones);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Native_volume_revalidates_its_surface_inside_the_final_audited_commit(bool reset, bool replace)
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 30");
        var visible = true;
        fixture.ViewModel.BindPlaybackVolumeNativeLifetime(() => visible);
        fixture.ViewModel.SelectedPlaybackVolume = 0;
        var before = fixture.ViewModel.ResponseBody;
        var writes = fixture.Audit.Events.Count;
        fixture.Audit.BeforeWrite = item =>
        {
            if (item.Outcome != SecurityAuditOutcome.Requested
                || !string.Equals(item.ActionId, "configuration.playback-volume", StringComparison.Ordinal)) { return; }
            if (replace) { fixture.ViewModel.BindPlaybackVolumeNativeLifetime(static () => true); }
            else { visible = false; }
        };
        await (reset ? fixture.ViewModel.ResetPlaybackVolumeCommand : fixture.ViewModel.SavePlaybackVolumeCommand).ExecuteAsync();
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(30));
        fixture.VolumePreferences.Pending.Should().BeFalse();
        fixture.Audit.Events.Skip(writes).Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Denied);
        fixture.ViewModel.ResponseBody.Should().Be(before);
        fixture.Audit.BeforeWrite = null;

        fixture.ViewModel.BindPlaybackVolumeNativeLifetime(static () => false);
        fixture.ViewModel.CanChangePlaybackVolumeNative.Should().BeFalse();
        await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 40");
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(40),
            "typed input has its own admission, not authority from a native Settings surface");
    }

    [Fact]
    public async Task Native_volume_close_after_persistence_keeps_unknown_commit_held_without_rollback_or_replay()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        var before = fixture.ViewModel.ResponseBody;
        var visible = true;
        fixture.ViewModel.BindPlaybackVolumeNativeLifetime(() => visible);
        fixture.VolumePreferences.AfterWrite = () => visible = false;
        fixture.ViewModel.SelectedPlaybackVolume = 0;
        await fixture.ViewModel.SavePlaybackVolumeCommand.ExecuteAsync();
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(0), "revocation cannot undo an actual write");
        fixture.VolumePreferences.Pending.Should().BeTrue("the apply receipt was not confirmed");
        fixture.ViewModel.SavedPlaybackVolume.Should().BeNull();
        fixture.ViewModel.PlaybackVolumeStatus.Should().Contain("unconfirmed");
        fixture.ViewModel.ResponseBody.Should().Be(before);
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.ViewModel.BindPlaybackVolumeNativeLifetime(static () => true);
        await fixture.ViewModel.RefreshPlaybackVolumeCommand.ExecuteAsync();
        fixture.VolumePreferences.Pending.Should().BeTrue("reopening and refresh are not saved-state/evidence recovery");
        fixture.ViewModel.SavedPlaybackVolume.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_volume_invalid_input_reports_only_to_its_current_surface(bool revoke)
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        var before = fixture.ViewModel.ResponseBody;
        var visible = true;
        fixture.ViewModel.BindPlaybackVolumeNativeLifetime(() => visible);
        if (revoke)
        {
            fixture.VolumePreferences.BeforeRead = () => visible = false;
            fixture.VolumePreferences.ReadFailure = new ArgumentOutOfRangeException(nameof(revoke), "Synthetic invalid persisted volume.");
        }
        await fixture.ViewModel.ExecutePlaybackVolumeCommandAsync(new(AppearanceCommandOperation.Set, "101"),
            SecurityAuditInitiator.LocalUser, TestContext.Current.CancellationToken);
        if (revoke) { fixture.ViewModel.ResponseBody.Should().Be(before); }
        else { fixture.ViewModel.ResponseTitle.Should().Be("Choose an exact playback percent from 0 through 100."); }
        fixture.VolumePreferences.Value.Should().BeNull();
        fixture.VolumePreferences.Pending.Should().BeFalse();
        fixture.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId,
            "configuration.playback-volume", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Native_volume_close_during_output_join_preserves_the_actual_write_without_late_result()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var speaking = fixture.RunAsync("what power action is pending");
        await fixture.TextToSpeech.SpeakStarted.Task;
        var before = fixture.ViewModel.ResponseBody;
        var visible = true;
        fixture.ViewModel.BindPlaybackVolumeNativeLifetime(() => visible);
        fixture.TextToSpeech.BeforeStop = () => visible = false;
        fixture.ViewModel.SelectedPlaybackVolume = 30;
        try { await fixture.ViewModel.SavePlaybackVolumeCommand.ExecuteAsync(); }
        finally { fixture.TextToSpeech.SpeakGate.TrySetResult(); }
        await speaking;
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(30));
        fixture.VolumePreferences.Pending.Should().BeFalse("the completed write is not rolled back by later output retirement");
        fixture.ViewModel.ResponseBody.Should().Be(before);
        fixture.ViewModel.IsSpeaking.Should().BeFalse();
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
    }

    private sealed class FakePlaybackVolumePreferences : IPlaybackVolumePreferences
    {
        public PlaybackVolume? Value { get; set; }
        public Exception? ReadFailure { get; set; }
        public Exception? WriteFailure { get; set; }
        public Action? BeforeRead { get; set; }
        public Action? AfterWrite { get; set; }
        public bool Pending { get; set; }
        public PlaybackVolume? Load()
        {
            if (Pending) { throw new InvalidDataException("Unconfirmed write"); }
            return ReadBack();
        }
        public PlaybackVolume? ReadBack() { BeforeRead?.Invoke(); if (ReadFailure is { } failure) { throw failure; } return Value; }
        public void BeginWrite() => Pending = true;
        public void ConfirmWrite() => Pending = false;
        public void Save(PlaybackVolume volume) { if (WriteFailure is { } failure) { throw failure; } Value = volume; AfterWrite?.Invoke(); }
        public void Reset() { Value = null; AfterWrite?.Invoke(); }
    }

    [Fact]
    public async Task Native_typed_and_current_name_activated_discovery_get_set_reset_share_audited_volume_without_synthesis()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        var microphones = fixture.Voice.StartCalls;
        await fixture.RunAsync("Kora, list volume settings");
        fixture.ViewModel.ResponseBody.Should().Contain("settings.speech-audio.output.playback-volume").And.Contain("\"minimum\":0").And.Contain("\"maximum\":100");
        await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 1");
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(1));
        await fixture.RunAsync("status settings.speech-audio.output.playback-volume");
        fixture.ViewModel.ResponseBody.Should().Contain("\"source\":\"saved\"");
        var reply = fixture.ViewModel.ResponseBody;
        fixture.ViewModel.SelectedPlaybackVolume = 0;
        fixture.ViewModel.SavedPlaybackVolume.Should().Be(1);
        await fixture.ViewModel.SavePlaybackVolumeCommand.ExecuteAsync();
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(0));
        fixture.ViewModel.SavedPlaybackVolume.Should().Be(0);
        fixture.ViewModel.ResponseBody.Should().Be(reply, "the volume control shows the saved change");
        fixture.ViewModel.PlaybackVolumeChoices.Should().HaveCount(101);
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeFalse();
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        await fixture.ViewModel.RefreshPlaybackVolumeCommand.ExecuteAsync();
        await fixture.ViewModel.ResetPlaybackVolumeCommand.ExecuteAsync();
        fixture.VolumePreferences.Value.Should().BeNull();
        fixture.ViewModel.SelectedPlaybackVolume.Should().Be(100);
        fixture.ViewModel.SavedPlaybackVolume.Should().Be(100);
        fixture.ViewModel.PlaybackVolumeStatus.Should().Contain("Using the default");
        fixture.Voice.StartCalls.Should().Be(microphones);
        await fixture.RunAsync("set settings.speech-audio.input.name to Nova");
        fixture.TextToSpeech.ClearSpokenResponse();
        await fixture.RaiseActivatedTranscriptAsync("Nova, set settings.speech-audio.output.playback-volume to 30", 1);
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(30));
        await fixture.RaiseActivatedTranscriptAsync("Nova, reset settings.speech-audio.output.playback-volume", 1);
        fixture.VolumePreferences.Value.Should().BeNull();
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.TextToSpeech.InstallProviderCalls.Should().Be(0);
        fixture.TextToSpeech.RemoveProviderCalls.Should().Be(0);

        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
        fixture.Preferences.SavedVoiceId.Should().BeNull();
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task Zero_blocks_ordinary_and_preview_synthesis_and_raise_reset_never_replays_output()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 0");
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.ViewModel.TaskResponseMode = ResponseOutputMode.VoiceOnly;
        await fixture.RunAsync("what power action is pending");
        fixture.ViewModel.ResponseTitle.Should().Be("No power action is pending.");
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        await fixture.ViewModel.PreviewVoiceCommand.ExecuteAsync();
        fixture.ViewModel.ResponseBody.Should().Be("Kora's playback volume is zero or could not be read. Review playback volume. Changing it will not replay stopped speech.");
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        await fixture.RunAsync("speak louder");
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(10));
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 100");
        await fixture.RunAsync("reset settings.speech-audio.output.playback-volume");
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeTrue();
        await fixture.RunAsync("what power action is pending");
        fixture.TextToSpeech.SpokenText.Should().Contain("No power action");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Saving_volume_retires_inflight_output_retains_complete_response_and_never_changes_capture(bool failure)
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var speaking = fixture.RunAsync("what power action is pending");
        await fixture.TextToSpeech.SpeakStarted.Task;
        var response = fixture.ViewModel.ResponseBody;
        var starts = fixture.Voice.StartCalls;
        fixture.ViewModel.SelectedPlaybackVolume = 0;
        if (failure) { fixture.VolumePreferences.WriteFailure = new IOException("owned persistence failure"); }
        await fixture.ViewModel.SavePlaybackVolumeCommand.ExecuteAsync();
        fixture.TextToSpeech.SpeakGate.TrySetResult();
        await speaking;
        fixture.ViewModel.ResponseBody.Should().Be(response);
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        fixture.Voice.StartCalls.Should().Be(starts);
        fixture.ViewModel.Transcript.Should().Contain(failure ? "not confirmed" : "settings.speech-audio.output.playback-volume");
        fixture.VolumePreferences.WriteFailure = null;
        fixture.VolumePreferences.Pending = false;
        await fixture.ViewModel.ResetPlaybackVolumeCommand.ExecuteAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.TextToSpeech.SpokenText.Should().BeNull();
    }

    [Fact]
    public async Task Invalid_saved_volume_and_failed_refresh_never_default_or_silently_activate_output()
    {
        var fixture = new Fixture(enablePlaybackVolume: true, volumeReadFailure: new InvalidDataException("corrupt gain"));
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeFalse();
        fixture.ViewModel.PlaybackVolumeStatus.Should().Contain("unconfirmed");
        fixture.VolumePreferences.ReadFailure = new UnauthorizedAccessException();
        await fixture.RunAsync("get settings.speech-audio.output.playback-volume");
        fixture.ViewModel.ResponseTitle.Should().Be("Volume preference not confirmed.");
        fixture.VolumePreferences.ReadFailure = null;
        await fixture.RunAsync("get settings.speech-audio.output.playback-volume");
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeTrue();
        await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 01");
        fixture.ViewModel.ResponseTitle.Should().Contain("exact playback percent");
        fixture.VolumePreferences.Value.Should().BeNull();
        await fixture.RunAsync("get settings.speech-audio.output.playback-volume trailing");
        fixture.ViewModel.ResponseTitle.Should().Be("Clarify the volume setting.");
        await fixture.ViewModel.ExecutePlaybackVolumeCommandAsync(new(AppearanceCommandOperation.Set),
            SecurityAuditInitiator.TypedCommand, TestContext.Current.CancellationToken);
        fixture.ViewModel.ResponseTitle.Should().Be("Volume preference not confirmed.");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await fixture.ViewModel.ExecutePlaybackVolumeCommandAsync(new(AppearanceCommandOperation.Get),
            SecurityAuditInitiator.TypedCommand, cancelled.Token);
        fixture.ViewModel.PlaybackVolumeStatus.Should().Be("This setting could not be used. Volume preference or admission/evidence is unconfirmed. Inspect saved state and explicitly refresh; no automatic retry.");
    }

    [Fact]
    public async Task Activated_origin_under_protected_unknown_call_or_relabelled_context_cannot_write()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        fixture.Voice.Microphones = [new("0", "Headset")];
        fixture.Voice.DefaultMicrophoneId = "0";
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.SetVoiceConsentAsync(true);
        await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync();
        await fixture.ViewModel.SetAllowVoiceActivationDuringCallsAsync(false);
        fixture.CallState.SetState(CallState.Unknown);
        await fixture.Dispatcher.LastInvocation;
        await fixture.ViewModel.ExecutePlaybackVolumeCommandAsync(new(AppearanceCommandOperation.Set, "0"),
            SecurityAuditInitiator.VoiceCommand, TestContext.Current.CancellationToken);
        fixture.VolumePreferences.Value.Should().BeNull();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
        {
            await fixture.ViewModel.ExecutePlaybackVolumeCommandAsync(new(AppearanceCommandOperation.Set, "0"),
                SecurityAuditInitiator.VoiceCommand, TestContext.Current.CancellationToken);
        }
        fixture.VolumePreferences.Value.Should().BeNull();
        await fixture.RunAsync("reset settings.speech-audio.output.playback-volume");
        fixture.VolumePreferences.Value.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_volume_failure_keeps_independent_voice_and_output_selection(bool preview)
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        var voice = fixture.ViewModel.SelectedVoice;
        var output = fixture.ViewModel.SelectedOutputDevice;
        fixture.TextToSpeech.SpeakException = new PlaybackVolumeUnavailableException("owned unavailable gain");
        if (preview) { await fixture.ViewModel.PreviewVoiceCommand.ExecuteAsync(); }
        else { await fixture.RunAsync("what power action is pending"); }
        fixture.ViewModel.SelectedVoice.Should().Be(voice);
        fixture.ViewModel.SelectedOutputDevice.Should().Be(output);
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
    }

    [Fact]
    public async Task Audit_changed_host_or_disposal_and_busy_native_request_never_publish_late_success()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.Audit.BeforeWrite = item =>
        {
            if (item.Outcome == SecurityAuditOutcome.Requested && string.Equals(item.ActionId, "configuration.playback-volume", StringComparison.Ordinal))
            {
                fixture.ViewModel.RefreshPlaybackVolumeCommand.ExecuteAsync().IsCompletedSuccessfully.Should().BeTrue();
            }
        };
        await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 1");
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(1));
        fixture.Audit.BeforeWrite = item =>
        {
            if (item.Outcome == SecurityAuditOutcome.Succeeded && string.Equals(item.ActionId, "configuration.playback-volume", StringComparison.Ordinal)) { fixture.ViewModel.Dispose(); }
        };
        var before = fixture.ViewModel.ResponseBody;
        await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 0");
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(0));
        fixture.ViewModel.ResponseBody.Should().Be(before);
        fixture.ViewModel.CanChangePlaybackVolume.Should().BeFalse();
    }

    [Fact]
    public async Task Confirmed_notification_call_change_does_not_publish_stale_command_success()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        var original = fixture.ViewModel.ResponseBody;
        fixture.VolumeConfiguration!.Changed += (_, _) =>
        {
            if (fixture.VolumePreferences.Value is not null) { fixture.CallState.SetState(CallState.Active); }
        };
        await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 1");
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(1));
        fixture.ViewModel.ResponseBody.Should().Be(original);
    }

    [Fact]
    public async Task Invalid_volume_while_speaking_retains_the_original_complete_visual_response()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var speaking = fixture.RunAsync("what power action is pending");
        await fixture.TextToSpeech.SpeakStarted.Task;
        var original = fixture.ViewModel.ResponseBody;
        await fixture.ViewModel.ExecutePlaybackVolumeCommandAsync(new(AppearanceCommandOperation.Set, "101"),
            SecurityAuditInitiator.TypedCommand, TestContext.Current.CancellationToken);
        fixture.TextToSpeech.SpeakGate.TrySetResult();
        await speaking;
        fixture.ViewModel.ResponseBody.Should().Be(original);
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        fixture.VolumePreferences.Value.Should().BeNull();
    }

    [Fact]
    public async Task Protected_call_denies_volume_mutation_even_when_activated_input_itself_remains_eligible()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        fixture.Voice.Microphones = [new("0", "Headset")];
        fixture.Voice.DefaultMicrophoneId = "0";
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.SetVoiceConsentAsync(true);
        if (!fixture.ViewModel.IsVoiceEnabled) { await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync(); }
        fixture.CallState.SetState(CallState.Active);
        await fixture.Dispatcher.LastInvocation;
        await fixture.ViewModel.ExecutePlaybackVolumeCommandAsync(new(AppearanceCommandOperation.Set, "0"),
            SecurityAuditInitiator.VoiceCommand, TestContext.Current.CancellationToken);
        fixture.VolumePreferences.Value.Should().BeNull();
        fixture.ViewModel.ResponseBody.Should().Contain("\"outcome\":\"denied\"");
        fixture.ViewModel.SelectedPlaybackVolume.Should().Be(100);
    }

    [Fact]
    public async Task Call_revision_change_during_output_cleanup_preserves_original_response_without_late_success()
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var speaking = fixture.RunAsync("what power action is pending");
        await fixture.TextToSpeech.SpeakStarted.Task;
        var original = fixture.ViewModel.ResponseBody;
        fixture.TextToSpeech.BeforeStop = () => fixture.CallState.SetState(CallState.Active);
        await fixture.ViewModel.ExecutePlaybackVolumeCommandAsync(new(AppearanceCommandOperation.Set, "0"),
            SecurityAuditInitiator.TypedCommand, TestContext.Current.CancellationToken);
        fixture.TextToSpeech.SpeakGate.TrySetResult();
        await speaking;
        fixture.VolumePreferences.Value.Should().Be(new PlaybackVolume(0));
        fixture.ViewModel.ResponseBody.Should().Be(original);
    }

    [Theory]
    [InlineData("locked")]
    [InlineData("owner")]
    [InlineData("topology")]
    public async Task Original_native_host_privacy_and_topology_are_revalidated_after_requested_audit(string changed)
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.Audit.BeforeWrite = item =>
        {
            if (item.Outcome != SecurityAuditOutcome.Requested || !string.Equals(item.ActionId, "configuration.playback-volume", StringComparison.Ordinal)) { return; }
            if (changed is "locked") { fixture.Session.IsUnlocked = false; }
            if (changed is "owner") { fixture.ViewModel.BindCallOwnershipGate(static () => false); }
            if (changed is "topology") { fixture.PrivacyObservation.Current = fixture.PrivacyObservation.Current with { TopologyRevision = 100 }; }
        };
        await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 0");
        fixture.VolumePreferences.Value.Should().BeNull();
        fixture.TextToSpeech.Volume.Should().Be(PlaybackVolume.Default);
    }
}
