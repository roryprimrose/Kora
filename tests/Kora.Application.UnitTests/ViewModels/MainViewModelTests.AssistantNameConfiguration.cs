using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.ViewModels;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Assistant_rename_refreshes_name_bearing_status_text()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await fixture.ViewModel.SetShowVisualTextDuringCallsAsync(true);
        var changed = new List<string?>();
        fixture.ViewModel.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        fixture.ViewModel.AssistantNameInput = "Nova";
        await fixture.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();

        changed.Should().Contain([nameof(MainViewModel.CallVisualOverrideStatus), nameof(MainViewModel.ResponseOutputStatus),
            nameof(MainViewModel.VoiceConsentDescription)]);
        fixture.ViewModel.CallVisualOverrideStatus.Should().StartWith("On · Nova stays quiet");
        fixture.ViewModel.VoiceConsentDescription.Should().Contain("Nova listens only").And.NotContain("Kora");
    }

    [Fact]
    public async Task Assistant_UI_typed_and_activated_voice_share_discovery_set_get_reset_without_inference()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var notified = new HashSet<string?>(StringComparer.Ordinal);
        fixture.ViewModel.PropertyChanged += (_, args) => notified.Add(args.PropertyName);
        await fixture.RunAsync("Kora, list assistant settings");
        fixture.ViewModel.ResponseBody.Should().Contain("schema 1").And.Contain("settings.speech-audio.input.name")
            .And.Contain("default Kora").And.Contain("1-3 words").And.Contain("1-32 UTF-16")
            .And.Contain("unsaved domain default").And.Contain("not authority or production wake");
        await fixture.RunAsync("set settings.speech-audio.input.name to Nova");
        fixture.NamePreferences.SavedName.Should().Be("Nova");
        await fixture.RunAsync("Nova, get assistant name");
        fixture.ViewModel.ResponseBody.Should().Contain("= Nova").And.Contain("source: saved device-local");
        await fixture.RaiseActivatedTranscriptAsync("Nova, list assistant settings", 1);
        fixture.ViewModel.ResponseBody.Should().Contain("settings.speech-audio.input.name");
        await fixture.RaiseActivatedTranscriptAsync("Nova, get assistant name", 1);
        fixture.ViewModel.ResponseBody.Should().Contain("= Nova");
        await fixture.RaiseActivatedTranscriptAsync("Nova, set assistant name to Atlas", 1);
        fixture.NamePreferences.SavedName.Should().Be("Atlas");
        fixture.ViewModel.IsVoiceEnabled.Should().BeTrue("listening that was on resumes after a rename");
        await fixture.RaiseActivatedTranscriptAsync("Atlas, reset settings.speech-audio.input.name", 1);
        fixture.ViewModel.AssistantName.Should().Be("Kora");
        fixture.ViewModel.AssistantNameInput = "ノヴァ";
        await fixture.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
        fixture.ViewModel.AssistantName.Should().Be("ノヴァ");
        fixture.ViewModel.AssistantNameConfigurationDescription.Should().StartWith("The name shown on screen");
        await fixture.ViewModel.ResetAssistantNameCommand.ExecuteAsync();
        fixture.ViewModel.AssistantName.Should().Be("Kora");
        notified.Should().Contain(nameof(fixture.ViewModel.AssistantNameConfigurationDescription));

        fixture.Audit.Events.Should().Contain(item => item.ActionId == "configuration.assistant-name"
            && item.Initiator == SecurityAuditInitiator.VoiceCommand
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        await fixture.RunAsync("set assistant.unknown to Nova");
        fixture.ViewModel.ResponseTitle.Should().Be("Clarify the assistant setting.");
        await fixture.RunAsync("set assistant name to Nova!");
        fixture.ViewModel.ResponseTitle.Should().Be("The assistant name is invalid.");
        fixture.ViewModel.AssistantName.Should().Be("Kora");
    }

    [Theory]
    [InlineData("set assistant name to Nova")]
    [InlineData("reset settings.speech-audio.input.name")]
    [InlineData("call yourself Nova")]
    [InlineData("change your name to Nova")]
    [InlineData("reset your name")]
    public async Task Protected_and_unknown_calls_deny_original_voice_but_allow_new_native_or_typed_name_requests(string command)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await fixture.ViewModel.SetAssistantNameAsync("Atlas");
        fixture.CallState.SetState(CallState.Unknown);
        await fixture.Dispatcher.LastInvocation;
        await fixture.RaiseActivatedTranscriptAsync("Atlas, " + command, 1);
        fixture.ViewModel.AssistantName.Should().Be("Atlas");
        fixture.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Denied);
        fixture.Audit.Events.Last().Initiator.Should().Be(SecurityAuditInitiator.VoiceCommand);
        await fixture.RunAsync(command);
        fixture.ViewModel.AssistantName.Should().Be(command.StartsWith("reset", StringComparison.Ordinal) ? "Kora" : "Nova");
    }

    [Theory]
    [InlineData("call yourself ", false)]
    [InlineData("change your name to ", false)]
    [InlineData("call yourself ", true)]
    [InlineData("change your name to ", true)]
    public async Task Natural_names_preserve_case_and_share_native_commit_and_current_prefix_only(
        string prefix, bool voice)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        async Task Run(string text)
        {
            if (voice) { await fixture.RaiseActivatedTranscriptAsync(text, 1); }
            else { await fixture.RunAsync(text); }
        }
        await Run("Kora, what is your name?");
        fixture.ViewModel.ResponseBody.Should().Contain("= Kora").And.Contain("call yourself <name>");
        await Run("Kora, " + prefix + "  ノヴァ\tPrImE  ");
        fixture.NamePreferences.SavedName.Should().Be("ノヴァ PrImE");
        fixture.ViewModel.AssistantName.Should().Be("ノヴァ PrImE");
        fixture.ViewModel.IsVoiceEnabled.Should().Be(voice, "a rename keeps listening on only if it was already on");
        fixture.ViewModel.IsListening.Should().BeFalse();
        fixture.Voice.StopCalls.Should().Be(voice ? 1 : 0);
        fixture.Voice.StartCalls.Should().Be(voice ? 2 : 0);
        fixture.Audit.Events.Where(item => string.Equals(item.ActionId, "configuration.assistant-name", StringComparison.Ordinal))
            .Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        fixture.Audit.Events.Last().Initiator.Should().Be(voice
            ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand);
        await Run("ノヴァ PrImE, what is your name");
        fixture.ViewModel.ResponseBody.Should().Contain("= ノヴァ PrImE");
        await Run("ノヴァ PrImE, " + prefix + "ノヴァ PrImE");
        fixture.Audit.Events.Last().ReasonCode.Should().Be("no-change");
        fixture.ViewModel.LocalModelsEnabled = false;
        var audits = fixture.Audit.Events.Count(item =>
            string.Equals(item.ActionId, "configuration.assistant-name", StringComparison.Ordinal));
        await Run("Aria, reset your name");
        fixture.ViewModel.AssistantName.Should().Be("ノヴァ PrImE");
        fixture.Audit.Events.Count(item =>
            string.Equals(item.ActionId, "configuration.assistant-name", StringComparison.Ordinal)).Should().Be(audits);
        await Run("ノヴァ PrImE, reset your name");
        fixture.ViewModel.AssistantName.Should().Be("Kora");
        fixture.ViewModel.IsVoiceEnabled.Should().Be(voice);
        await fixture.RunAsync("Kora, what can you do?");
        fixture.ViewModel.ResponseBody.Should().Contain("Kora, open documentation").And.Contain("choose Commands");

        if (voice) { fixture.Voice.StartedPhrases.Should().Contain("ノヴァ PrImE what is your name"); }
    }

    [Theory]
    [InlineData("Nova!")]
    [InlineData("No\u0001va")]
    [InlineData("e\u0301")]
    [InlineData("😀")]
    [InlineData("Supported Commands")]
    [InlineData("one two three four")]
    [InlineData("abcdefghijklmnopqrstuvwxyzABCDEFG")]
    public async Task Natural_invalid_names_use_authoritative_audited_validation_without_repair(string value)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await fixture.RunAsync("call yourself " + value);
        fixture.ViewModel.ResponseTitle.Should().Be("The assistant name is invalid.");
        fixture.ViewModel.AssistantName.Should().Be("Kora");
        fixture.NamePreferences.SavedName.Should().BeNull();
        fixture.Audit.Events.Last().ReasonCode.Should().Be("invalid-name");

        fixture.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Natural_name_failure_retains_old_prefix_without_reopening_capture(bool retirement)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        if (retirement) { fixture.Voice.PreventQuiescence = true; }
        else { fixture.NamePreferences.SaveException = new IOException("name storage unavailable"); }
        await fixture.RunAsync("Kora, change your name to Nova");
        fixture.ViewModel.AssistantName.Should().Be("Kora");
        fixture.NamePreferences.SavedName.Should().BeNull();
        fixture.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Failed);
        fixture.Audit.Events.Last().ReasonCode.Should().Be(retirement ? "capture-stop-failed" : "io-error");
        fixture.Voice.StartCalls.Should().Be(0);
        await fixture.RunAsync("Kora, what is your name");
        fixture.ViewModel.ResponseBody.Should().Contain("= Kora");

    }

    [Fact]
    public async Task Invalid_saved_name_disables_prefix_and_capture_with_visible_unprefixed_recovery()
    {
        var fixture = new Fixture();
        fixture.NamePreferences.Name = "Supported Commands";
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.IsVoiceActivationAvailable.Should().BeFalse();
        fixture.ViewModel.AssistantNameConfigurationDescription.Should().Contain("unavailable");
        fixture.ViewModel.AssistantNameInput = "Nova";
        fixture.ViewModel.AssistantNameSettingStatus.Should().Contain("because it is invalid, unreadable, or conflicts with a built-in command");
        await fixture.RunAsync("Kora, list assistant settings");
        fixture.ViewModel.ResponseTitle.Should().Be("Assistant prefix routing is unavailable.");
        await fixture.RunAsync("what is your name");
        fixture.ViewModel.ResponseBody.Should().Contain("unavailable");
        await fixture.RunAsync("session help");
        fixture.ViewModel.ResponseTitle.Should().Be("Assistant prefix routing is unavailable.");
        await fixture.RunAsync("stop speaking");
        await fixture.RunAsync("cancel task");
        var settingsOpened = false;
        fixture.ViewModel.SettingsRequested += (_, _) => settingsOpened = true;
        await fixture.RunAsync("open settings");
        settingsOpened.Should().BeTrue();
        await fixture.RunAsync("cancel shutdown");
        await fixture.RunAsync("open documentation");
        await fixture.RunAsync("reset your name");
        fixture.ViewModel.AssistantName.Should().Be("Kora");
        fixture.ViewModel.IsVoiceActivationAvailable.Should().BeTrue();
        fixture.ViewModel.IsVoiceEnabled.Should().BeFalse();
        fixture.NamePreferences.SavedName.Should().Be("Kora");

    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Assistant_change_or_host_generation_loss_during_speech_stop_discards_already_admitted_input(int transition)
    {
        var fixture = CreateVoicePrivacyFixture();
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.BeginPushToTalkAsync();
        await fixture.ViewModel.EndPushToTalkAsync();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var preview = fixture.ViewModel.PreviewVoiceCommand.ExecuteAsync();
        await fixture.TextToSpeech.SpeakStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        fixture.TextToSpeech.StopGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var transcript = fixture.Voice.RaiseTranscriptAsync("lock the machine", 1);
        await fixture.TextToSpeech.StopStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await preview;
        switch (transition)
        {
            case 0: await fixture.ViewModel.SetAssistantNameAsync("Nova"); break;
            case 1: fixture.Voice.AdvanceGeneration(); break;
            case 2: fixture.Session.IsUnlocked = false; break;
        }
        fixture.TextToSpeech.StopGate.SetResult();
        await transcript;
        fixture.Session.LockCalls.Should().Be(0);
    }

    [Fact]
    public async Task Assistant_invalid_saved_name_still_allows_exact_exit_recovery()
    {
        var fixture = new Fixture();
        fixture.NamePreferences.Name = "Supported Commands";
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("exit the application");
        fixture.WindowActions.Should().Contain(Kora.Application.ViewModels.WindowAction.Close);
    }

    [Fact]
    public async Task Queued_capture_completion_and_transcript_are_retired_before_a_new_name_is_published()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync();
        await fixture.ViewModel.BeginPushToTalkAsync();
        var old = fixture.Voice.Generation;
        fixture.Dispatcher.BeforeInvoke = () =>
        {
            fixture.ViewModel.AssistantNameInput = "Nova";
            fixture.ViewModel.ApplyAssistantNameCommand.ExecuteAsync().IsCompletedSuccessfully.Should().BeTrue();
        };
        await fixture.Voice.RaiseTranscriptAsync("Kora, lock the machine", 1);
        fixture.Session.LockCalls.Should().Be(0);
        fixture.ViewModel.AssistantName.Should().Be("Nova");
        var response = fixture.ViewModel.ResponseBody;
        fixture.Voice.PublishCompletion(new(old, VoiceRecognitionCompletionReason.EmptySpeechTimeout));
        fixture.Voice.PublishCaptureState(new(old, false));
        fixture.ViewModel.ResponseBody.Should().Be(response);
        fixture.ViewModel.IsVoiceEnabled.Should().BeTrue("listening resumes, but old-generation results stay retired");
        await fixture.ViewModel.BeginPushToTalkAsync();
        fixture.Voice.StartCalls.Should().Be(2);
        fixture.Voice.StartedPhrases.Should().Contain("Nova get assistant name")
            .And.Contain("Nova session help").And.Contain("Kora session help").And.NotContain("Aria session help");
    }

    [Fact]
    public async Task Failed_new_grammar_does_not_restore_old_prefix_or_reopen_input()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await fixture.ViewModel.SetAssistantNameAsync("Nova");
        await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync();
        fixture.Voice.StartException = new InvalidOperationException("grammar unavailable");
        await fixture.ViewModel.BeginPushToTalkAsync();
        fixture.ViewModel.AssistantName.Should().Be("Nova");
        fixture.NamePreferences.SavedName.Should().Be("Nova");
        fixture.ViewModel.IsVoiceEnabled.Should().BeFalse();
        fixture.ViewModel.IsListening.Should().BeFalse();
        fixture.ViewModel.ResponseBody.Should().Be("Speech recognition could not start for an unknown reason. Review the speech-input profile in Settings; typed commands remain available.");
        fixture.ViewModel.ResponseActions.Should().ContainSingle().Which.Should().Be(
            new ResponseAction(ResponseActionKind.OpenSettings, "Open automatic listening settings", "settings.speech-audio.input.automatic-listening"));
        await fixture.RunAsync("Nova, get settings.speech-audio.input.name");
        fixture.ViewModel.ResponseBody.Should().Contain("= Nova");
    }

    [Fact]
    public async Task Unconfirmed_capture_quiescence_prevents_persistence_and_disposed_notifications_do_not_reactivate()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.Voice.PreventQuiescence = true;
        await fixture.ViewModel.SetAssistantNameAsync("Nova");
        fixture.NamePreferences.SavedName.Should().BeNull();
        fixture.ViewModel.ResponseBody.Should().Be("Microphone shutdown could not be confirmed, so the assistant name was not changed. Review microphone recovery and the audit result before changing the name again.");
        fixture.ViewModel.Dispose();
        await fixture.ViewModel.SetAssistantNameAsync("Nova");
        fixture.NamePreferences.SavedName.Should().BeNull();
    }
}
