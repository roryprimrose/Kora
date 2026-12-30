using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static async Task<Fixture> CallSettingsVoiceFixture(
        Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store? enablementStore = null, bool bindEnablement = true)
    {
        var f = new Fixture(enableInCallFeedback: true);
        f.CallPreferences.Settings = new(false, true);
        f.FeedbackPreferences.Value = InCallFeedbackMode.Inherit;
        await f.ViewModel.InitializeAsync();
        f.ViewModel.BindInCallFeedbackNativeLifetime(static () => true);
        await f.RunAsync("get settings.calls.output.feedback-mode");
        f.ViewModel.BindCallVoiceActivationNativeLifetime(true);
        if (bindEnablement) { BindCallVoiceEnablement(f, store: enablementStore); }
        f.ViewModel.BindSpokenAlwaysApprovalsNativeLifetime(static () => true);
        await f.RaiseActivatedTranscriptAsync("Kora, get settings.calls.input.spoken-approvals", 1);
        f.PrivacyObservation.Current = f.PrivacyObservation.Current;
        f.TextToSpeech.ClearSpokenResponse();
        return f;
    }

    private static Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store BindCallVoiceEnablement(
        Fixture f, bool enabled = true, Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store? store = null)
    {
        store ??= new Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store();
        if (enabled) { store.Values[Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store.FileName] = "v1:On"; }
        f.ViewModel.BindCallVoiceActivationVoiceEnablementPreferences(new(store));
        return store;
    }

    private static async Task RunCallSettingVoice(Fixture f, string command,
        RequestOrigin origin = RequestOrigin.ActivatedVoice, SecurityAuditInitiator initiator = SecurityAuditInitiator.VoiceCommand)
    {
        using var input = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Request);
        await f.ViewModel.ExecuteInCallFeedbackCommandAsync(InCallFeedbackCommand.Parse(command, "Kora")!, initiator);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Default_off_refuses_voice_on_even_with_native_calls_open_but_voice_off_remains_available(bool nativeOpen)
    {
        var store = new Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store();
        var f = await CallSettingsVoiceFixture(store);
        store.Values.Clear();
        f.ViewModel.BindCallVoiceActivationNativeLifetime(nativeOpen);
        await RunCallSettingVoice(f, "set settings.calls.input.voice-activation to On");
        f.TextToSpeech.SpokenText.Should().Contain("Voice enabling refused").And.Contain("Allow voice to enable call voice activation");
        await RunCallSettingVoice(f, "confirm settings.calls.input.voice-activation");
        f.CallPreferences.SaveCalls.Should().Be(0);
        await RunCallSettingVoice(f, "set settings.calls.input.voice-activation to Off");
        f.TextToSpeech.SpokenText.Should().Contain("Proposed Off");
        await RunCallSettingVoice(f, "confirm settings.calls.input.voice-activation");
        f.ViewModel.AllowVoiceActivationDuringCalls.Should().BeFalse();
        f.Audit.Events.Should().Contain(e => e.ActionId == "call.setting.voice-readback"
            && e.Initiator == SecurityAuditInitiator.VoiceCommand && e.Outcome == SecurityAuditOutcome.Denied);
    }

    [Fact]
    public async Task Opt_in_allows_voice_on_without_native_surface_with_call_audio_warning_and_separate_confirm()
    {
        var f = await CallSettingsVoiceFixture();
        await f.ViewModel.SetAllowVoiceActivationDuringCallsAsync(false);
        f.ViewModel.BindCallVoiceActivationNativeLifetime(false);
        var saves = f.CallPreferences.SaveCalls;
        await RunCallSettingVoice(f, "set settings.calls.input.voice-activation to On");
        f.TextToSpeech.SpokenText.Should().Contain("Call audio may be captured").And.Contain("confirm settings.calls.input.voice-activation");
        f.CallPreferences.SaveCalls.Should().Be(saves);
        await RunCallSettingVoice(f, "confirm settings.calls.input.voice-activation");
        f.ViewModel.AllowVoiceActivationDuringCalls.Should().BeTrue();
        f.CallPreferences.SaveCalls.Should().Be(saves + 1);
    }

    [Fact]
    public async Task Unbound_opt_in_cannot_authorize_voice_on()
    {
        var f = await CallSettingsVoiceFixture(bindEnablement: false);
        await RunCallSettingVoice(f, "set settings.calls.input.voice-activation to On");
        f.TextToSpeech.SpokenText.Should().Contain("Voice enabling refused");
        f.CallPreferences.SaveCalls.Should().Be(0);
    }

    [Fact]
    public async Task In_flight_native_opt_in_inspection_cannot_authorize_voice_on()
    {
        var store = new Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store();
        var f = await CallSettingsVoiceFixture(store);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var token = TestContext.Current.CancellationToken;
        store.BeforeRead = file =>
        {
            if (!string.Equals(file, Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store.FileName, StringComparison.Ordinal)) { return; }
            entered.TrySetResult();
            release.Wait(token);
        };
        var inspection = f.ViewModel.ControlCallVoiceActivationVoiceEnablementAsync(false, static () => true);
        try
        {
            await entered.Task;
            await RunCallSettingVoice(f, "set settings.calls.input.voice-activation to On");
            f.TextToSpeech.SpokenText.Should().Contain("Voice enabling refused");
            f.CallPreferences.SaveCalls.Should().Be(0);
        }
        finally { release.Set(); }
        await inspection;
    }

    [Theory]
    [InlineData("v1:Off")]
    [InlineData("invalid")]
    [InlineData("pending")]
    public async Task Revoked_or_unknown_opt_in_cannot_confirm_a_previous_voice_on_review(string value)
    {
        var store = new Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store();
        var f = await CallSettingsVoiceFixture(store);
        await f.ViewModel.SetAllowVoiceActivationDuringCallsAsync(false);
        var saves = f.CallPreferences.SaveCalls;
        await RunCallSettingVoice(f, "set settings.calls.input.voice-activation to On");
        if (value is "pending") { new LocalCallVoiceActivationVoiceEnablementPreferences(store).BeginWrite(); }
        else { store.Values[Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store.FileName] = value; }
        await RunCallSettingVoice(f, "confirm settings.calls.input.voice-activation");
        f.CallPreferences.SaveCalls.Should().Be(saves);
        f.ViewModel.Transcript.Should().NotStartWith("Saved");
    }

    [Theory]
    [InlineData(InCallFeedbackCommand.SpokenApprovalsId)]
    [InlineData(InCallFeedbackCommand.SpokenAlwaysApprovalsId)]
    [InlineData(InCallFeedbackCommand.VoiceActivationId)]
    public async Task VoiceCallSettingRequiresCompleteReadbackAndSeparateExactConfirmation(string id)
    {
        var f = await CallSettingsVoiceFixture();
        if (id is InCallFeedbackCommand.VoiceActivationId)
        {
            await f.ViewModel.SetAllowVoiceActivationDuringCallsAsync(false);
        }
        var saves = f.CallPreferences.SaveCalls;
        await RunCallSettingVoice(f, "get " + id);
        f.TextToSpeech.SpokenText.Should().Contain("currently Off");
        await RunCallSettingVoice(f, "set " + id + " to On");
        f.TextToSpeech.SpokenText.Should().Contain("currently Off").And.Contain("Proposed On")
            .And.Contain("reduces call protection").And.Contain("confirm " + id);
        f.CallPreferences.SaveCalls.Should().Be(saves);
        await RunCallSettingVoice(f, "confirm " + id);
        f.CallPreferences.SaveCalls.Should().Be(saves + 1);
        f.ViewModel.Transcript.Should().StartWith("Saved " + id);
        f.Audit.Events.Should().Contain(e => e.ActionId == "configuration.call-aware-policy"
            && e.Initiator == SecurityAuditInitiator.VoiceCommand && e.Outcome == SecurityAuditOutcome.Succeeded);
        await RunCallSettingVoice(f, "confirm " + id);
        f.CallPreferences.SaveCalls.Should().Be(saves + 1);
        await RunCallSettingVoice(f, "set " + id + " to Off");
        f.TextToSpeech.SpokenText.Should().Contain("Proposed Off").And.Contain("Protection is not reduced");
        await RunCallSettingVoice(f, "cancel " + id);
        await RunCallSettingVoice(f, "confirm " + id);
        f.CallPreferences.SaveCalls.Should().Be(saves + 1);
    }

    [Theory]
    [InlineData("call")]
    [InlineData("privacy")]
    [InlineData("owner")]
    [InlineData("name")]
    [InlineData("saved")]
    [InlineData("requested-audit")]
    [InlineData("readback")]
    [InlineData("mute")]
    [InlineData("native")]
    [InlineData("wrong-target")]
    public async Task VoiceCallSettingCannotCommitStaleOrUnreadProposals(string change)
    {
        var f = await CallSettingsVoiceFixture();
        if (change is "readback") { f.TextToSpeech.SpeakException = new IOException("synthetic"); }
        if (change is "mute") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (change is "native") { f.ViewModel.BindSpokenAlwaysApprovalsNativeLifetime(static () => false); }
        await RunCallSettingVoice(f, "set settings.calls.input.spoken-always-approvals to On");
        if (change is "call") { f.CallState.SetState(CallState.Suspected); await f.ViewModel.CallClosureTask; }
        if (change is "privacy") { f.Session.IsUnlocked = false; }
        if (change is "owner") { f.ViewModel.BindCallOwnershipGate(static () => false); }
        if (change is "name") { await f.RunAsync("set settings.speech-audio.input.name to Nova"); }
        if (change is "saved") { f.CallPreferences.Settings = new(false, false); }
        if (change is "requested-audit")
        {
            f.Audit.BeforeWrite = e =>
            {
                if (e.ActionId is "configuration.call-aware-policy" && e.Outcome == SecurityAuditOutcome.Requested)
                { f.ViewModel.BindCallOwnershipGate(static () => false); }
            };
        }
        await RunCallSettingVoice(f, change is "wrong-target" ? "confirm settings.calls.input.spoken-approvals" : "confirm settings.calls.input.spoken-always-approvals");
        f.CallPreferences.SaveCalls.Should().Be(0);
        f.Audit.Events.Should().NotContain(e => e.ActionId == "configuration.call-aware-policy" && e.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(InCallFeedbackCommand.SpokenApprovalsId)]
    [InlineData(InCallFeedbackCommand.SpokenAlwaysApprovalsId)]
    [InlineData(InCallFeedbackCommand.VoiceActivationId)]
    public async Task ProtectedCallCannotBootstrapItsOwnRelaxationAndNativeDisableRemainsAvailable(string id)
    {
        var f = await CallSettingsVoiceFixture();
        await f.ViewModel.SetAllowVoiceActivationDuringCallsAsync(false);
        f.CallState.SetState(CallState.Active);
        await f.ViewModel.CallClosureTask;
        var saves = f.CallPreferences.SaveCalls;
        await RunCallSettingVoice(f, "set " + id + " to On");
        await RunCallSettingVoice(f, "confirm " + id);
        f.CallPreferences.SaveCalls.Should().Be(saves);
        await f.ViewModel.SetAllowVoiceActivationDuringCallsAsync(false);
        f.ViewModel.AllowVoiceActivationDuringCalls.Should().BeFalse();
    }

    [Fact]
    public async Task VoiceCallSettingActivatedTranscriptsUseTheRegisteredSharedDispatch()
    {
        var f = await CallSettingsVoiceFixture();
        await f.RaiseActivatedTranscriptAsync("Kora, set settings.calls.input.spoken-approvals to On", 0.9f);
        f.CallPreferences.SaveCalls.Should().Be(0);
        f.TextToSpeech.SpokenText.Should().Contain("confirm settings.calls.input.spoken-approvals");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm settings.calls.input.spoken-approvals", 0.9f);
        f.CallPreferences.SaveCalls.Should().Be(1, f.ViewModel.Transcript);
        f.CallPreferences.Settings!.AllowSpokenApprovalsDuringCalls.Should().BeTrue();
    }

    [Theory]
    [InlineData("native")]
    [InlineData("typed-audit")]
    [InlineData("unknown-target")]
    [InlineData("missing-operation")]
    [InlineData("unknown-operation")]
    [InlineData("missing-value")]
    [InlineData("speech-off")]
    public async Task VoiceCallSettingRejectsUnadmittedInputAndMalformedInternalCommands(string failure)
    {
        var f = await CallSettingsVoiceFixture();
        var command = InCallFeedbackCommand.Parse("set settings.calls.input.spoken-approvals to On", "Kora")!;
        command = failure switch
        {
            "unknown-target" => command with { SettingId = "calls.unknown" },
            "missing-operation" => command with { SettingOperation = null },
            "unknown-operation" => command with { SettingOperation = (InCallFeedbackCommand.CallSettingOperation)999 },
            "missing-value" => command with { Enabled = null },
            "speech-off" => command with { SettingId = InCallFeedbackCommand.SpeechOnceId, Enabled = false },
            _ => command,
        };
        using var input = HostActivity.BeginRoot(HostRequest.Create(failure is "native" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        await f.ViewModel.ExecuteInCallFeedbackCommandAsync(command,
            failure is "typed-audit" ? SecurityAuditInitiator.TypedCommand : SecurityAuditInitiator.VoiceCommand,
            cancellationToken: TestContext.Current.CancellationToken);
        f.CallPreferences.SaveCalls.Should().Be(0);
        f.ViewModel.Transcript.Should().Contain("refused");
    }

    [Fact]
    public async Task VoiceCallSettingCancelDuringReadbackRetiresProposalAndRejectsConcurrentGet()
    {
        var f = await CallSettingsVoiceFixture();
        f.TextToSpeech.SpeakStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = f.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var review = RunCallSettingVoice(f, "set settings.calls.input.spoken-approvals to On");
        await f.TextToSpeech.SpeakStarted.Task;
        await RunCallSettingVoice(f, "get settings.calls.input.voice-activation");
        f.ViewModel.Transcript.Should().Contain("refused");
        await RunCallSettingVoice(f, "cancel settings.calls.input.spoken-approvals");
        release.SetResult();
        await review;
        await RunCallSettingVoice(f, "confirm settings.calls.input.spoken-approvals");
        f.CallPreferences.SaveCalls.Should().Be(0);
        await RunCallSettingVoice(f, "cancel settings.calls.input.spoken-always-approvals");
        f.ViewModel.Transcript.Should().Contain("Cancelled");
    }

    [Theory]
    [InlineData("activation-gate-off")]
    [InlineData("activation-gate-malformed")]
    [InlineData("always-replaced")]
    [InlineData("readback-audit")]
    public async Task VoiceCallSettingCannotPublishAfterNativeLifetimeOrTerminalReadbackChanges(string failure)
    {
        var store = new Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store();
        var f = await CallSettingsVoiceFixture(store);
        var activation = failure.StartsWith("activation", StringComparison.Ordinal);
        if (activation) { await f.ViewModel.SetAllowVoiceActivationDuringCallsAsync(false); }
        f.Audit.BeforeWrite = e =>
        {
            if (e.ActionId is not "call.setting.voice-readback" || e.Outcome != SecurityAuditOutcome.Succeeded) { return; }
            if (failure is "activation-gate-off" or "activation-gate-malformed")
            {
                store.Values[Configuration.LocalCallVoiceActivationVoiceEnablementPreferencesTests.Store.FileName] =
                    failure is "activation-gate-off" ? "v1:Off" : "invalid";
            }
            if (failure is "always-replaced") { f.ViewModel.BindSpokenAlwaysApprovalsNativeLifetime(static () => true); }
            if (failure is "readback-audit") { f.ViewModel.BindCallOwnershipGate(static () => false); }
        };
        var id = activation ? InCallFeedbackCommand.VoiceActivationId : InCallFeedbackCommand.SpokenAlwaysApprovalsId;
        var saves = f.CallPreferences.SaveCalls;
        await RunCallSettingVoice(f, "set " + id + " to On");
        await RunCallSettingVoice(f, "confirm " + id);
        f.CallPreferences.SaveCalls.Should().Be(saves);
    }

    [Fact]
    public async Task VoiceCallSettingUnchangedOnAndCancelledAuditFailureDoNotMintNewAuthority()
    {
        var f = await CallSettingsVoiceFixture();
        await RunCallSettingVoice(f, "set settings.calls.input.spoken-approvals to On");
        await RunCallSettingVoice(f, "confirm settings.calls.input.spoken-approvals");
        var saves = f.CallPreferences.SaveCalls;
        BindSpeechSuggestions(f);
        await RunCallSettingVoice(f, "set settings.calls.input.spoken-approvals to On");
        f.TextToSpeech.SpokenText.Should().Contain("Protection is not reduced");
        f.Audit.BeforeWrite = e =>
        {
            if (e.ActionId is "call.setting.voice-cancel") { throw new IOException("synthetic"); }
        };
        await RunCallSettingVoice(f, "cancel settings.calls.input.spoken-approvals");
        f.ViewModel.Transcript.Should().Contain("audit is unconfirmed");
        f.Audit.BeforeWrite = null;
        await RunCallSettingVoice(f, "confirm settings.calls.input.spoken-approvals");
        f.CallPreferences.SaveCalls.Should().Be(saves);
    }

    [Theory]
    [InlineData(InCallFeedbackCommand.SpokenApprovalsId, false, false, false)]
    [InlineData(InCallFeedbackCommand.SpokenAlwaysApprovalsId, false, true, false)]
    [InlineData(InCallFeedbackCommand.SpokenAlwaysApprovalsId, true, true, true)]
    [InlineData(InCallFeedbackCommand.VoiceActivationId, false, false, true)]
    public async Task VoiceCallSettingProtectionRequiresPreexistingAdmissionEvenWithActiveListening(
        string id, bool approvals, bool always, bool admitted)
    {
        var f = await CallSettingsVoiceFixture();
        if (approvals)
        {
            await RunCallSettingVoice(f, "set settings.calls.input.spoken-approvals to On");
            await RunCallSettingVoice(f, "confirm settings.calls.input.spoken-approvals");
        }
        if (always)
        {
            await RunCallSettingVoice(f, "set settings.calls.input.spoken-always-approvals to On");
            await RunCallSettingVoice(f, "confirm settings.calls.input.spoken-always-approvals");
        }
        f.CallState.SetState(CallState.Active);
        await f.ViewModel.CallClosureTask;
        f.ViewModel.IsVoiceEnabled.Should().BeTrue();
        var saves = f.CallPreferences.SaveCalls;
        await RunCallSettingVoice(f, "set " + id + " to On");
        if (admitted) { f.TextToSpeech.SpokenText.Should().Contain("Protection is not reduced"); }
        else { f.ViewModel.Transcript.Should().Contain("refused"); }
        await RunCallSettingVoice(f, "confirm " + id);
        f.CallPreferences.SaveCalls.Should().Be(saves, "an admitted unchanged preference does not write again");
        if (admitted) { f.ViewModel.Transcript.Should().StartWith("Saved"); }
        else { f.ViewModel.Transcript.Should().Contain("refused"); }
    }

    [Fact]
    public async Task VoiceCallSettingPlaybackCompletionCannotPublishAfterOwnershipRetires()
    {
        var f = await CallSettingsVoiceFixture();
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(f.ViewModel.IsSpeaking) && !f.ViewModel.IsSpeaking)
            { f.ViewModel.BindCallOwnershipGate(static () => false); }
        };
        await RunCallSettingVoice(f, "set settings.calls.input.spoken-approvals to On");
        f.ViewModel.Transcript.Should().Contain("unconfirmed");
        f.CallPreferences.SaveCalls.Should().Be(0);
        f.Audit.Events.Should().Contain(e => e.ActionId == "call.setting.voice-readback"
            && e.Outcome == SecurityAuditOutcome.Failed);
    }

    private sealed class FakeInCallFeedbackPreferences : IInCallFeedbackPreferences
    {
        public InCallFeedbackMode? Value { get; set; }
        public Exception? ReadFailure { get; set; }
        public Exception? WriteFailure { get; set; }
        public Action? AfterWrite { get; set; }
        public bool Pending { get; set; }
        public InCallFeedbackMode? Load() => Pending ? throw new InvalidDataException("Unconfirmed feedback") : ReadBack();
        public InCallFeedbackMode? ReadBack() { if (ReadFailure is { } failure) { throw failure; } return Value; }
        public void BeginWrite() => Pending = true;
        public void ConfirmWrite() => Pending = false;
        public void Save(InCallFeedbackMode mode) { if (WriteFailure is { } failure) { throw failure; } Value = mode; AfterWrite?.Invoke(); }
        public void Reset() { Value = null; AfterWrite?.Invoke(); }
    }

    [Fact]
    public async Task Pending_exact_question_or_approval_cannot_be_answered_or_hidden_by_feedback()
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var details = new PendingDetailsQuestion(fixture);
        await using var admission = fixture.OutputAdmission;
        fixture.Probe.Status = new("local.inference", "Local model inference (Ollama)", Kora.Core.Dependencies.DependencyReadiness.Ready, "ready");
        await fixture.ViewModel.InitializeAsync();
        await details.PresentAsync();
        var preview = fixture.ViewModel.ResponseBody;
        await fixture.RunAsync("set settings.calls.output.feedback-mode to Voice");
        await fixture.ViewModel.ResetInCallFeedbackCommand.ExecuteAsync();
        fixture.ViewModel.ResponseBody.Should().Be(preview);
        fixture.FeedbackPreferences.Value.Should().BeNull();
        fixture.ViewModel.IsResponseInteractionPending.Should().BeTrue();
        fixture.ViewModel.HostedModelsEnabled.Should().Be(false);
        fixture.Session.LockCalls.Should().Be(0);
    }

    [Fact]
    public async Task Native_exact_and_current_activation_name_routes_share_authority_without_implicit_capture_consent_or_grants()
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.ViewModel.CanInspectInCallFeedbackNative.Should().BeTrue();
        fixture.ViewModel.CanChangeInCallFeedbackNative.Should().BeTrue();
        var starts = fixture.Voice.StartCalls;
        var consent = fixture.VoiceConsent.Consent;
        await fixture.RunAsync("Kora, list call feedback settings");
        fixture.ViewModel.ResponseBody.Should().Contain("\"default\":\"UI\"").And.Contain("\"source\":\"default\"")
            .And.Contain("\"saved\":null").And.Contain("\"applied\":false");
        await fixture.RunAsync("set settings.calls.output.feedback-mode to Both");
        fixture.FeedbackPreferences.Value.Should().Be(InCallFeedbackMode.Both);
        await fixture.RunAsync("status settings.calls.output.feedback-mode");
        fixture.ViewModel.ResponseBody.Should().Contain("\"source\":\"saved\"").And.Contain("\"desired\":\"Both\"");
        await fixture.ViewModel.RefreshInCallFeedbackCommand.ExecuteAsync();
        fixture.ViewModel.SelectedInCallFeedbackChoice = fixture.ViewModel.InCallFeedbackChoices.Single(choice => choice.Mode == InCallFeedbackMode.Voice);
        await fixture.ViewModel.SaveInCallFeedbackCommand.ExecuteAsync();
        fixture.FeedbackPreferences.Value.Should().Be(InCallFeedbackMode.Voice);
        await fixture.ViewModel.ResetInCallFeedbackCommand.ExecuteAsync();
        fixture.FeedbackPreferences.Value.Should().BeNull();
        fixture.ViewModel.InCallFeedbackStatus.Should().Contain("Not currently applied.").And.NotContain("Using the default");
        fixture.Voice.StartCalls.Should().Be(starts);
        await fixture.RunAsync("set settings.speech-audio.input.name to Nova");
        fixture.TextToSpeech.ClearSpokenResponse();
        await fixture.RaiseActivatedTranscriptAsync("Nova, set settings.calls.output.feedback-mode to Inherit", 1);
        fixture.FeedbackPreferences.Value.Should().Be(InCallFeedbackMode.Inherit);
        fixture.Voice.StartedPhrases.Should().Contain("Nova set settings.calls.output.feedback-mode to Inherit");
        await fixture.RaiseActivatedTranscriptAsync("Nova, reset settings.calls.output.feedback-mode", 1);
        fixture.FeedbackPreferences.Value.Should().BeNull();
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.AudioPreferences.SavedMicrophoneId.Should().BeNull();
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
        fixture.OutputPreferences.SavedMode.Should().BeNull();
        fixture.CallPreferences.SavedSettings.Should().BeNull();
        fixture.Preferences.SavedVoiceId.Should().BeNull();
        fixture.VoiceConsent.Consent.Should().Be(consent);
        fixture.ViewModel.Dispose();
        fixture.FeedbackConfiguration!.HoldUnavailable();
    }

    [Theory]
    [InlineData(CallState.Active, InCallFeedbackMode.Voice, ResponseOutputMode.VoiceOnly, true)]
    [InlineData(CallState.Suspected, InCallFeedbackMode.Both, ResponseOutputMode.Hybrid, true)]
    [InlineData(CallState.Active, InCallFeedbackMode.UI, ResponseOutputMode.VisualOnly, true)]
    [InlineData(CallState.Active, InCallFeedbackMode.Inherit, ResponseOutputMode.Hybrid, false)]
    [InlineData(CallState.Clear, InCallFeedbackMode.UI, ResponseOutputMode.Hybrid, false)]
    [InlineData(CallState.Unavailable, InCallFeedbackMode.UI, ResponseOutputMode.Hybrid, false)]
    [InlineData(CallState.Unknown, InCallFeedbackMode.Voice, ResponseOutputMode.Hybrid, false)]
    public async Task Configured_precedence_is_distinct_from_mandatory_call_speech_and_visual_policy(
        CallState state, InCallFeedbackMode mode, ResponseOutputMode expected, bool applied)
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        fixture.FeedbackPreferences.Value = mode;
        fixture.FeedbackConfiguration!.Observe();
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.DefaultResponseMode = ResponseOutputMode.VoiceOnly;
        fixture.ViewModel.QueueResponseMode = ResponseOutputMode.VisualOnly;
        fixture.ViewModel.TaskResponseMode = ResponseOutputMode.Hybrid;
        fixture.CallState.SetState(state);
        await fixture.ViewModel.CallClosureTask;
        fixture.ViewModel.EffectiveResponseMode.Should().Be(expected);
        fixture.ViewModel.IsInCallFeedbackOverrideApplied.Should().Be(applied);
        if (state is CallState.Active or CallState.Suspected or CallState.Unknown)
        {
            fixture.ViewModel.IsSpeechResponseEnabled.Should().BeFalse();
            fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        }
        await fixture.RunAsync("get settings.calls.output.feedback-mode");
        fixture.ViewModel.ResponseBody.Should().Contain("\"effective\":\"" + expected + "\"");
        fixture.ViewModel.QueueResponseMode.Should().Be(ResponseOutputMode.VisualOnly);
        fixture.ViewModel.TaskResponseMode.Should().Be(ResponseOutputMode.Hybrid);
        fixture.ViewModel.AllowVoiceActivationDuringCalls.Should().BeTrue();
        fixture.CallPreferences.SavedSettings.Should().BeNull();
    }

    [Theory]
    [InlineData(CallState.Active)]
    [InlineData(CallState.Suspected)]
    [InlineData(CallState.Unknown)]
    public async Task Original_voice_cannot_be_relabelled_as_ui_and_manual_active_has_same_override(CallState state)
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        fixture.Voice.Microphones = [new MicrophoneDevice("fixture", "Synthetic microphone")];
        fixture.Voice.DefaultMicrophoneId = "fixture";
        await fixture.ViewModel.InitializeAsync();
        fixture.CallState.SetState(state);
        await fixture.ViewModel.CallClosureTask;
        using (var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request))
        {
            await fixture.ViewModel.ExecuteInCallFeedbackCommandAsync(new(AppearanceCommandOperation.Set, InCallFeedbackMode.Both),
                SecurityAuditInitiator.LocalUser, cancellationToken: TestContext.Current.CancellationToken);
        }
        fixture.FeedbackPreferences.Value.Should().BeNull();
        fixture.ViewModel.ResponseBody.Should().Contain("\"outcome\":\"denied\"");
        fixture.Audit.Events.Should().Contain(item => item.ActionId == "configuration.in-call-feedback"
            && item.Initiator == SecurityAuditInitiator.VoiceCommand && item.Outcome == SecurityAuditOutcome.Denied);
        await fixture.RunAsync("set settings.calls.output.feedback-mode to Voice");
        fixture.FeedbackPreferences.Value.Should().Be(InCallFeedbackMode.Voice);
        fixture.ViewModel.AreReusableGrantsIgnored.Should().BeFalse();
        fixture.CallState.SetState(CallState.Unavailable);
        await fixture.ViewModel.CallClosureTask;
        await fixture.ViewModel.EnableManualCallCommand.ExecuteAsync();
        fixture.ViewModel.IsManualCallActive.Should().BeTrue();
        fixture.ViewModel.EffectiveResponseMode.Should().Be(ResponseOutputMode.VoiceOnly);
        fixture.ViewModel.IsSpeechResponseEnabled.Should().BeFalse();
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
    }

    [Fact]
    public async Task Legacy_relaxed_speech_does_not_relax_ui_feedback_or_unknown_state_and_clearing_never_replays()
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        fixture.CallPreferences.Settings = new(false, true);
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var speaking = fixture.RunAsync("what power action is pending");
        await fixture.TextToSpeech.SpeakStarted.Task;
        var original = fixture.ViewModel.ResponseBody;
        fixture.CallState.SetState(CallState.Suspected);
        await fixture.ViewModel.CallClosureTask;
        fixture.TextToSpeech.SpeakGate.TrySetResult();
        await speaking;
        fixture.ViewModel.EffectiveResponseMode.Should().Be(ResponseOutputMode.VisualOnly);
        fixture.ViewModel.IsSpeaking.Should().BeFalse();
        fixture.ViewModel.ResponseBody.Should().Be(original);
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        await fixture.RunAsync("set settings.calls.output.feedback-mode to Voice");
        fixture.ViewModel.IsSpeechResponseEnabled.Should().BeTrue();
        fixture.CallState.SetState(CallState.Unknown);
        await fixture.ViewModel.CallClosureTask;
        fixture.ViewModel.IsSpeechResponseEnabled.Should().BeFalse();
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        fixture.CallState.SetState(CallState.Clear);
        await fixture.ViewModel.CallClosureTask;
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("native")]
    [InlineData("name")]
    [InlineData("call")]
    [InlineData("session")]
    [InlineData("generation")]
    public async Task Native_choice_from_old_lifetime_name_call_or_session_is_not_revived(string stage)
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.RefreshInCallFeedbackCommand.ExecuteAsync();
        var choice = fixture.ViewModel.InCallFeedbackChoices[0];
        if (stage is "native") { fixture.ViewModel.BindInCallFeedbackNativeLifetime(static () => true); }
        if (stage is "name") { await fixture.RunAsync("set settings.speech-audio.input.name to Nova"); }
        if (stage is "call") { fixture.CallState.SetState(CallState.Active); await fixture.ViewModel.CallClosureTask; }
        if (stage is "session") { fixture.ManualCallStore.Authority = fixture.ManualCallStore.Authority! with { SessionId = new(Guid.NewGuid()) }; }
        if (stage is "generation") { fixture.ManualCallStore.Authority = fixture.ManualCallStore.Authority! with { Generation = new(2) }; }
        fixture.ViewModel.SelectedInCallFeedbackChoice = choice;
        await fixture.ViewModel.SaveInCallFeedbackCommand.ExecuteAsync();
        fixture.FeedbackPreferences.Value.Should().BeNull();
        fixture.ViewModel.InCallFeedbackStatus.Should().Be("This setting could not be used. Call feedback or admission/evidence is unconfirmed. Inspect saved state and audit/intent receipts before explicit repair and refresh; full visual remains, no automatic retry.");

    }

    [Theory]
    [InlineData("save")]
    [InlineData("write-failure")]
    public async Task Inflight_configuration_keeps_full_original_response_and_cannot_replay(string outcome)
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var speaking = fixture.RunAsync("what power action is pending");
        await fixture.TextToSpeech.SpeakStarted.Task;
        var original = fixture.ViewModel.ResponseBody;
        if (outcome is "write-failure") { fixture.FeedbackPreferences.WriteFailure = new IOException(); }
        await fixture.ViewModel.ExecuteInCallFeedbackCommandAsync(new(AppearanceCommandOperation.Set, InCallFeedbackMode.Voice),
            SecurityAuditInitiator.TypedCommand, cancellationToken: TestContext.Current.CancellationToken);
        fixture.TextToSpeech.SpeakGate.TrySetResult();
        await speaking;
        fixture.ViewModel.ResponseBody.Should().Be(original);
        fixture.ViewModel.Transcript.Should().Contain(outcome is "save" ? "\"outcome\":\"saved\"" : "not confirmed");
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        fixture.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Missing_corrupt_cancellation_invalid_hidden_and_disposed_controls_fail_explicitly()
    {
        var missing = new Fixture();
        missing.ViewModel.InCallFeedbackChoices.Should().BeEmpty();
        missing.ViewModel.InCallFeedbackStatus.Should().Contain("unavailable");
        missing.ViewModel.CanInspectInCallFeedback.Should().BeFalse();
        await missing.RunAsync("reset settings.calls.output.feedback-mode");
        var fixture = new Fixture(enableInCallFeedback: true, feedbackReadFailure: new InvalidDataException("corrupt"));
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.IsSpeechOutputAvailable.Should().BeFalse();
        fixture.ViewModel.CanChangeInCallFeedbackNative.Should().BeFalse();
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        await fixture.RunAsync("get settings.calls.output.feedback-mode");
        fixture.ViewModel.State.Should().Be(AssistantState.Failure);
        fixture.FeedbackPreferences.ReadFailure = null;
        await fixture.RunAsync("set settings.calls.output.feedback-mode to 0");
        fixture.ViewModel.ResponseTitle.Should().Be("Clarify the call feedback setting.");
        await fixture.ViewModel.RefreshInCallFeedbackCommand.ExecuteAsync();
        fixture.ViewModel.BindInCallFeedbackNativeLifetime(static () => false);
        fixture.ViewModel.CanInspectInCallFeedbackNative.Should().BeFalse();
        await fixture.ViewModel.ResetInCallFeedbackCommand.ExecuteAsync();
        fixture.FeedbackPreferences.Value.Should().BeNull();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await fixture.ViewModel.ExecuteInCallFeedbackCommandAsync(new(AppearanceCommandOperation.Reset),
            SecurityAuditInitiator.TypedCommand, cancellationToken: cancelled.Token);
        fixture.ViewModel.State.Should().Be(AssistantState.Failure);
        fixture.ViewModel.InCallFeedbackStatus.Should().Be("This setting could not be used. Call feedback or admission/evidence is unconfirmed. Inspect saved state and audit/intent receipts before explicit repair and refresh; full visual remains, no automatic retry.");
        fixture.ViewModel.Dispose();
        await fixture.ViewModel.ResetInCallFeedbackCommand.ExecuteAsync();
        fixture.ViewModel.CanInspectInCallFeedback.Should().BeFalse();
        fixture.ViewModel.CanInspectInCallFeedbackNative.Should().BeFalse();
        fixture.ViewModel.CanChangeInCallFeedbackNative.Should().BeFalse();
    }

    [Fact]
    public async Task Invalid_name_refuses_prefixed_feedback_but_exact_unprefixed_inspection_remains_available()
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        fixture.NamePreferences.Name = "Supported Commands";
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("Kora, get settings.calls.output.feedback-mode");
        fixture.ViewModel.Transcript.Should().Be("The assistant's name cannot be used for commands right now; no call feedback changed. Type the command without the name, or review the assistant name.");
        await fixture.RunAsync("get settings.calls.output.feedback-mode");
        fixture.ViewModel.ResponseBody.Should().Contain("\"desired\":\"UI\"");
        fixture.FeedbackPreferences.Value.Should().BeNull();
    }

    [Theory]
    [InlineData("discovery")]
    [InlineData("stop")]
    [InlineData("disposed")]
    [InlineData("presentation")]
    [InlineData("no-subscriber")]
    public async Task Late_feedback_callbacks_revalidate_presentation_and_do_not_replay(string stage)
    {
        var fixture = new Fixture(subscribeToWindowActions: stage is not "no-subscriber", enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        Task? speaking = null;
        if (stage is "stop")
        {
            fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            speaking = fixture.RunAsync("what power action is pending");
            await fixture.TextToSpeech.SpeakStarted.Task;
            fixture.TextToSpeech.BeforeStop = () => fixture.CallState.SetState(CallState.Active);
        }
        if (stage is "discovery")
        {
            fixture.FeedbackConfiguration!.Changed += (_, _) => fixture.ViewModel.BindCallOwnershipGate(static () => false);
        }
        if (stage is "disposed")
        {
            fixture.Audit.BeforeWrite = item =>
            {
                if (item.Outcome == SecurityAuditOutcome.Succeeded && string.Equals(item.ActionId, "configuration.in-call-feedback", StringComparison.Ordinal))
                {
                    fixture.ViewModel.Dispose();
                }
            };
        }
        if (stage is "presentation")
        {
            fixture.ViewModel.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(fixture.ViewModel.ResponseBody), StringComparison.Ordinal)) { fixture.Session.IsUnlocked = false; }
            };
        }
        await fixture.ViewModel.ExecuteInCallFeedbackCommandAsync(
            new(stage is "discovery" or "presentation" or "no-subscriber" ? AppearanceCommandOperation.Get : AppearanceCommandOperation.Set,
                InCallFeedbackMode.Voice), SecurityAuditInitiator.TypedCommand, cancellationToken: TestContext.Current.CancellationToken);
        if (speaking is not null)
        {
            fixture.TextToSpeech.SpeakGate!.TrySetResult();
            await speaking;
        }
        if (stage is "discovery" or "stop" or "disposed") { fixture.ViewModel.InCallFeedbackStatus.Should().Be("This setting could not be used. Call feedback or admission/evidence is unconfirmed. Inspect saved state and audit/intent receipts before explicit repair and refresh; full visual remains, no automatic retry."); }
        if (stage is "disposed") { fixture.FeedbackPreferences.Pending.Should().BeTrue(); }
        fixture.Voice.StartCalls.Should().Be(0);
    }
}
