using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Core;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Voice;
using Kora.Core.Platform;
using Kora.Application.ViewModels;

using Microsoft.Extensions.Logging;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task WithoutSpeechTextSettingsCaptionControlsOfferNothingToChange()
    {
        var fixture = new Fixture();
        using var model = fixture.ViewModel;
        await model.InitializeAsync();
        model.SpeechTextChoices.Should().BeEmpty();
        model.HasSavedCaptionEmphasis.Should().BeFalse();
        model.CanChangeSpeechText.Should().BeFalse();
        model.CanChooseSpeechCaptionDisplay.Should().BeFalse();
    }

    [Fact]
    public async Task IndependentCaptionRowsSaveAndResetOnlyTheirOwnValuesAndPreserveDrafts()
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        using var model = fixture.ViewModel;
        fixture.CaptionPreferences.Options = new(SpeechCaptionPlacement.BottomRight, 5, true);
        await model.InitializeAsync();
        await model.RefreshSpeechTextCommand.ExecuteAsync();
        model.CaptionEmphasisChoices.Select(choice => choice.Label).Should().Equal("Off");
        model.CaptionEmphasisChoices.Select(choice => choice.ToString()).Should().Equal("Off");
        model.SelectedCaptionEmphasisChoice.Should().BeNull();
        model.SelectedCaptionPlacementChoice = model.CaptionPlacementChoices.Single(
            choice => choice.CaptionValue == new SpeechCaptionValue.Placement(SpeechCaptionPlacement.TopLeft));
        model.CaptionRowDelaySeconds = 12;
        await model.SaveCaptionPlacementCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options.Should().Be(new SpeechCaptionOptions(SpeechCaptionPlacement.TopLeft, 5, true));
        model.CaptionPlacementChoices.Should().NotBeEmpty();
        model.CaptionEmphasisChoices.Should().NotBeEmpty();
        model.CaptionRowDelaySeconds.Should().Be(12);
        model.HasSavedCaptionEmphasis.Should().BeTrue();
        await model.SaveCaptionDelayCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options.Should().Be(new SpeechCaptionOptions(SpeechCaptionPlacement.TopLeft, 12, true));
        model.HasSavedCaptionEmphasis.Should().BeTrue();
        model.CaptionRowDelaySeconds = 21;
        model.SelectedSpeechTextChoice = model.SpeechTextChoices.Single(choice => choice.Mode == SpeechTextMode.CurrentUtterance);
        await model.SaveSpeechTextCommand.ExecuteAsync();
        fixture.CaptionPreferences.Mode.Should().Be(SpeechTextMode.CurrentUtterance);
        model.CaptionPlacementChoices.Should().NotBeEmpty();
        model.CaptionEmphasisChoices.Should().NotBeEmpty();
        model.CaptionRowDelaySeconds.Should().Be(21);

        model.CaptionRowDelaySeconds = 21;
        await model.ResetCaptionPlacementCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options.Should().Be(new SpeechCaptionOptions(SpeechCaptionPlacement.BottomRight, 12, true));
        model.CaptionRowDelaySeconds.Should().Be(21);
        await model.ResetCaptionEmphasisCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options.Should().Be(new SpeechCaptionOptions(SpeechCaptionPlacement.BottomRight, 12));
        model.SelectedCaptionEmphasisChoice!.CaptionValue.Should().Be(new SpeechCaptionValue.WordEmphasis(false));
        model.SelectedCaptionEmphasisChoice.Label.Should().Be("Off");
        model.SelectedCaptionEmphasisChoice.CaptionValue!.Label.Should().Be("false");
        await model.ResetCaptionDelayCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options.Should().Be(SpeechCaptionOptions.Default);
        model.CaptionRowDelaySeconds.Should().Be(5);
        model.CaptionRowDelaySeconds = null;
        await FluentActions.Awaiting(() => model.SaveCaptionDelayCommand.ExecuteAsync()).Should().ThrowAsync<InvalidOperationException>();
        fixture.CaptionPreferences.Options.Should().Be(SpeechCaptionOptions.Default);
        FluentActions.Invoking(() => model.SelectedCaptionPlacementChoice = model.SelectedCaptionEmphasisChoice)
            .Should().Throw<ArgumentException>();
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task CaptionRowsHaveNoValuesWithoutConfigurationAndIgnoreTheirOwnRefreshEcho()
    {
        var missing = new Fixture();
        await using (missing.OutputAdmission)
        {
            missing.ViewModel.CaptionPlacementChoices.Should().BeEmpty();
            missing.ViewModel.SelectedCaptionPlacementChoice.Should().BeNull();
            missing.ViewModel.CaptionRowDelaySeconds.Should().BeNull();
            missing.ViewModel.Dispose();
        }

        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        using var model = fixture.ViewModel;
        await model.InitializeAsync();
        await model.RefreshSpeechTextCommand.ExecuteAsync();
        model.SelectedCaptionPlacementChoice!.CaptionValue.Should().Be(
            new SpeechCaptionValue.Placement(SpeechCaptionOptions.Default.Placement));
        model.SelectedCaptionPlacementChoice = null;
        model.SelectedCaptionPlacementChoice.Should().BeNull();
        model.CaptionRowDelaySeconds = null;
        model.CaptionRowDelaySeconds.Should().BeNull();
        var echoed = false;
        model.PropertyChanged += (_, args) =>
        {
            if (echoed || !string.Equals(args.PropertyName, nameof(model.CaptionPlacementChoices), StringComparison.Ordinal)) { return; }
            echoed = true;
            model.CaptionRowDelaySeconds = 30;
        };

        model.CaptionRowDelaySeconds = 12;

        echoed.Should().BeTrue();
        model.CaptionRowDelaySeconds.Should().Be(12, "a row refresh notification never becomes a draft edit");
        model.SelectedSpeechTextChoice = null;
        await FluentActions.Awaiting(() => model.SaveSpeechTextCommand.ExecuteAsync()).Should().ThrowAsync<InvalidOperationException>();
        fixture.CaptionPreferences.Options.Should().BeNull();
        fixture.CaptionPreferences.Mode.Should().BeNull();
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("owner")]
    [InlineData("draft")]
    public async Task CaptionRowRefreshCannotWriteFromUnavailableOrRetiredContext(string loss)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        using var model = fixture.ViewModel;
        await model.InitializeAsync();
        await model.RefreshSpeechTextCommand.ExecuteAsync();
        model.CaptionRowDelaySeconds = 12;
        if (loss is "unavailable") { fixture.CaptionPreferences.LoadFailure = new InvalidDataException("Synthetic unavailable preference"); }
        else
        {
            model.PropertyChanged += (_, args) =>
            {
                if (!string.Equals(args.PropertyName, nameof(model.SpeechTextChoices), StringComparison.Ordinal)) { return; }
                if (loss is "owner") { fixture.Session.IsUnlocked = false; }
                else { model.CaptionRowDelaySeconds = 21; }
            };
        }

        await model.SaveCaptionDelayCommand.ExecuteAsync();

        fixture.CaptionPreferences.Options.Should().BeNull();
        fixture.Audit.Events.Should().NotContain(item => item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
        model.CaptionRowDelaySeconds.Should().Be(loss is "draft" ? 21 : 12);
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public async Task CaptionSecondsDraftUsesTheExistingAdmittedChoiceAndRequiresSave(int seconds)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.RefreshSpeechTextCommand.ExecuteAsync();
        fixture.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.DismissalDelay;
        fixture.ViewModel.IsCaptionDelaySelected.Should().BeTrue();
        fixture.ViewModel.CaptionDelaySeconds.Should().Be(SpeechCaptionOptions.DefaultDelaySeconds, "the saved delay is shown");
        fixture.ViewModel.CaptionDelaySeconds = seconds;
        fixture.ViewModel.SelectedSpeechCaptionChoice!.CaptionValue.Should().Be(new SpeechCaptionValue.Delay(seconds));
        fixture.ViewModel.CaptionDelaySeconds.Should().Be(seconds);
        fixture.CaptionPreferences.Options.Should().BeNull();
        await fixture.ViewModel.SaveSpeechCaptionOptionCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options!.DismissalDelaySeconds.Should().Be(seconds);
        fixture.ViewModel.CaptionDelaySeconds = null;
        fixture.ViewModel.SelectedSpeechCaptionChoice.Should().BeNull();
        fixture.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.Placement;
        fixture.ViewModel.IsCaptionDelaySelected.Should().BeFalse();
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("prefixed")]
    [InlineData("voice")]
    public async Task NaturalSentenceAndNumberWordDelayUseOriginalRouteAndNativeReadback(string route)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        await Run("show speech captions");
        fixture.CaptionPreferences.Mode.Should().Be(SpeechTextMode.CurrentUtterance);
        fixture.ViewModel.ResponseBody.Should().Contain("\"outcome\":\"saved\"");
        await Run("show the current sentence");
        fixture.ViewModel.Transcript.Should().Contain("unavailable").And.Contain("No settings changed");
        fixture.CaptionPreferences.Mode.Should().Be(SpeechTextMode.CurrentUtterance);
        await Run("keep speech text visible for ten seconds");
        fixture.CaptionPreferences.Options!.DismissalDelaySeconds.Should().Be(10);
        await Run("status speech caption dismissal delay");
        fixture.ViewModel.ResponseBody.Should().Contain("\"source\":\"saved\"");
        await fixture.ViewModel.RefreshSpeechTextCommand.ExecuteAsync();
        fixture.ViewModel.SelectedSpeechTextChoice!.Mode.Should().Be(SpeechTextMode.CurrentUtterance);
        fixture.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.DismissalDelay;
        fixture.ViewModel.SelectedSpeechCaptionChoice = fixture.ViewModel.SpeechCaptionOptionChoices.Single(
            choice => choice.CaptionValue == new SpeechCaptionValue.Delay(1));
        await fixture.ViewModel.SaveSpeechCaptionOptionCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options!.DismissalDelaySeconds.Should().Be(1);
        await fixture.ViewModel.ResetSpeechCaptionOptionCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options!.DismissalDelaySeconds.Should().Be(5);
        fixture.CaptionPreferences.Mode.Should().Be(SpeechTextMode.CurrentUtterance);
        await fixture.ViewModel.ResetSpeechTextCommand.ExecuteAsync();
        fixture.CaptionPreferences.Mode.Should().Be(SpeechTextMode.Off);
        fixture.CaptionPreferences.Options!.DismissalDelaySeconds.Should().Be(5);
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();

        var writes = fixture.Audit.Events.Where(item => item.ActionId.StartsWith("configuration.speech-", StringComparison.Ordinal)).ToArray();
        writes.Should().HaveCount(10);
        writes.Chunk(2).Should().OnlyContain(pair =>
            pair[0].Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Requested
            && pair[1].Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded
            && pair[0].CorrelationId == pair[1].CorrelationId);
        var expectedInitiator = route is "voice"
            ? Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand
            : Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand;
        writes.Take(4).Should().OnlyContain(item => item.Initiator == expectedInitiator);
        if (route is "voice")
        {
            fixture.Voice.StartedPhrases.Should().Contain(SpeechTextCommand.FixedPhrases);
            fixture.Voice.StartedPhrases.Should().Contain("Kora show the current sentence")
                .And.Contain("Kora keep speech text visible for twenty one seconds");
        }

        Task Run(string command) => route is "voice"
            ? fixture.RaiseActivatedTranscriptAsync("Kora, " + command, 1)
            : fixture.RunAsync((route is "prefixed" ? "Kora, " : "") + command);
    }

    [Theory]
    [InlineData("show speech captions", false)]
    [InlineData("keep speech text visible for ten seconds", false)]
    [InlineData("show speech captions", true)]
    [InlineData("keep speech text visible for ten seconds", true)]
    public async Task NaturalCaptionsAndDelayFailureAndCancellationHaveNoSuccessfulWrite(string input, bool cancelled)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        if (!cancelled) { fixture.CaptionPreferences.Failure = new IOException(); }
        await fixture.ViewModel.ExecuteSpeechTextCommandAsync(SpeechTextCommand.Parse(input, "Kora")!,
            Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand,
            cancellationToken: cancelled ? new CancellationToken(true) : TestContext.Current.CancellationToken);
        fixture.CaptionPreferences.Mode.Should().BeNull();
        fixture.CaptionPreferences.Options.Should().BeNull();
        fixture.Audit.Events.Should().NotContain(item => item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
        fixture.ViewModel.SpeechTextConfigurationStatus.Should().Be("This setting could not be used. Speech-text preference or admission/evidence is unconfirmed. Captions remain off; inspect saved state and audit receipts before explicit repair.");
        fixture.ViewModel.HasSavedCaptionEmphasis.Should().BeFalse("an unconfirmed caption setting offers no emphasis reset");
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();

    }

    [Theory]
    [InlineData("show speech captions")]
    [InlineData("keep speech text visible for ten seconds")]
    public async Task NaturalCaptionsAndDelayRespectProtectedVoiceAndConfirmedActivationName(string input)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        fixture.NamePreferences.Name = "Supported Commands";
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("Kora, " + input);
        fixture.ViewModel.Transcript.Should().Be("The assistant's name cannot be used for commands right now; no speech captions changed. Type the command without the name, or review the assistant name.");
        fixture.CaptionPreferences.Mode.Should().BeNull();
        fixture.CaptionPreferences.Options.Should().BeNull();


        var protectedFixture = new Fixture(enableSpeechText: true);
        await using var protectedAdmission = protectedFixture.OutputAdmission;
        protectedFixture.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        protectedFixture.Voice.DefaultMicrophoneId = "voice-fixture";
        await protectedFixture.ViewModel.InitializeAsync();
        protectedFixture.CallState.SetState(CallState.Unknown);
        await protectedFixture.Dispatcher.LastInvocation;
        await protectedFixture.ViewModel.ExecuteSpeechTextCommandAsync(SpeechTextCommand.Parse(input, "Kora")!,
            Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand, cancellationToken: TestContext.Current.CancellationToken);
        protectedFixture.CaptionPreferences.Mode.Should().BeNull();
        protectedFixture.CaptionPreferences.Options.Should().BeNull();
        protectedFixture.ViewModel.ResponseBody.Should().Contain("\"outcome\":\"denied\"");
        protectedFixture.Audit.Events.Last().Initiator.Should().Be(Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand);

    }

    [Fact]
    public async Task NaturalSentenceAndDelayVocabularyTracksConfirmedNameChanges()
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("set assistant name to Nova");
        await fixture.RaiseActivatedTranscriptAsync("Nova, show the current sentence", 1);
        fixture.ViewModel.Transcript.Should().Contain("unavailable");
        await fixture.RaiseActivatedTranscriptAsync("Nova, keep speech text visible for twenty-nine seconds", 1);
        fixture.CaptionPreferences.Mode.Should().BeNull();
        fixture.CaptionPreferences.Options!.DismissalDelaySeconds.Should().Be(29);
        fixture.Voice.StartedPhrases.Should().Contain("Nova show the current sentence")
            .And.Contain("Nova keep speech text visible for twenty-nine seconds")
            .And.Contain("Kora show the current sentence").And.NotContain("Aria show the current sentence");

    }

    [Theory]
    [InlineData(false, SpeechTextMode.CurrentUtterance)]
    [InlineData(true, SpeechTextMode.CurrentUtterance)]
    [InlineData(false, SpeechTextMode.CurrentSentence)]
    [InlineData(true, SpeechTextMode.CurrentSentence)]
    public async Task DisplayRecoveryRetiresObservedPinnedSourceWithoutPreferenceRepairOrReplay(bool disposed, SpeechTextMode mode)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        fixture.CaptionPreferences.Mode = mode;
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.RefreshSpeechTextCommand.ExecuteAsync();
        fixture.ViewModel.CanChooseSpeechCaptionDisplay.Should().BeTrue();
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = fixture.RunAsync("show your window");
        await fixture.TextToSpeech.SpeakStarted.Task;
        fixture.TextToSpeech.PlaybackFrame = CaptionFrame(fixture, mode, 4);
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        await fixture.ViewModel.ToggleSpeechCaptionPinCommand.ExecuteAsync();
        fixture.ViewModel.IsSpeechCaptionPinned.Should().BeTrue();
        fixture.ViewModel.ReportSpeechCaptionDisplayUnavailable();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.ViewModel.IsSpeechCaptionPinned.Should().BeFalse();
        fixture.ViewModel.Transcript.Should().Be("The caption display is unavailable. In Settings > Responses, choose a current display or Return to primary. Earlier text is not restored; required panels and caption-setting recovery are unchanged.");
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.TextToSpeech.SpeakGate.SetResult();
        await response;
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.CaptionPreferences.Mode.Should().Be(mode);
        if (disposed) { fixture.ViewModel.Dispose(); }
        else { fixture.Session.IsUnlocked = false; }
        fixture.ViewModel.CanChooseSpeechCaptionDisplay.Should().BeFalse();
        fixture.ViewModel.ReportSpeechCaptionDisplayUnavailable();

    }

    private sealed class CaptionPreferences : ISpeechTextPreferences
    {
        public SpeechCaptionOptions? Options { get; set; }
        public SpeechCaptionOptions? LoadOptions() => Pending ? throw new InvalidDataException() : ReadBackOptions();
        public SpeechCaptionOptions? ReadBackOptions() => Options;
        public void SaveOptions(SpeechCaptionOptions options)
        {
            AfterSave?.Invoke();
            if (Failure is { } failure) { throw failure; }
            Options = options;
        }
        public SpeechTextMode? Mode { get; set; }
        public bool Pending { get; set; }
        public Exception? Failure { get; set; }
        public Exception? LoadFailure { get; set; }
        public Action? AfterSave { get; set; }
        public SpeechTextMode? Load() => Pending ? throw new InvalidDataException() : ReadBack();
        public SpeechTextMode? ReadBack() { if (LoadFailure is { } failure) { throw failure; } return Mode; }
        public void BeginWrite() => Pending = true;
        public void Save(SpeechTextMode mode)
        {
            AfterSave?.Invoke();
            if (Failure is { } failure) { throw failure; }
            Mode = mode;
        }
        public void ConfirmWrite() => Pending = false;
    }

    [Fact]
    public async Task Corrupt_caption_preference_does_not_disable_speech_or_create_a_caption()
    {
        var fixture = new Fixture(enableSpeechText: true, captionReadFailure: new InvalidDataException());
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        await fixture.RunAsync("show your window");
        fixture.ViewModel.SpeechTextConfigurationStatus.Should().Be("This setting could not be used. Speech-text preference or admission/evidence is unconfirmed. Captions remain off; inspect saved state and audit receipts before explicit repair.");
        fixture.ViewModel.SpeechCaptionPlacement.Should().BeNull();
        fixture.ViewModel.CaptionRowDelaySeconds.Should().BeNull("an unconfirmed preference has no saved row value");
        fixture.TextToSpeech.SpokenText.Should().NotBeNull();
        fixture.TextToSpeech.CaptionPlaybackId.Should().BeNull();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
    }

    [Fact]
    public async Task Missing_disposed_and_malformed_configuration_fail_without_replacing_required_panels()
    {
        var missing = new Fixture();
        await using var missingAdmission = missing.OutputAdmission;
        missing.ViewModel.SpeechTextChoices.Should().BeEmpty();
        missing.ViewModel.SpeechCaptionPlacement.Should().BeNull();
        missing.ViewModel.SpeechCaptionOptionChoices.Should().BeEmpty();
        missing.ViewModel.SpeechCaptionOptionsList.Select(choice => choice.Option)
            .Should().Equal(SpeechCaptionOption.Placement, SpeechCaptionOption.DismissalDelay, SpeechCaptionOption.WordEmphasis);
        missing.ViewModel.SelectedSpeechCaptionOptionChoice = missing.ViewModel.SpeechCaptionOptionsList[1];
        missing.ViewModel.SelectedSpeechCaptionOption.Should().Be(SpeechCaptionOption.DismissalDelay);
        missing.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.Placement;
        missing.ViewModel.SelectedSpeechCaptionOptionChoice.Label.Should().Be("Position on screen");
        missing.ViewModel.SpeechCaptionLabel.Should().Be("CURRENT PLAYBACK - UTTERANCE");
        missing.ViewModel.SpeechTextConfigurationStatus.Should().Be("Caption settings aren't available in this app instance, so captions remain off. There is no available setup action here.");
        await missing.ViewModel.ResetSpeechTextCommand.ExecuteAsync();
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("set settings.responses.presentation.speech-text to bad");
        fixture.ViewModel.Transcript.Should().Contain(SpeechTextCommand.Syntax);
        await fixture.ViewModel.ExecuteSpeechTextCommandAsync(new(AppearanceCommandOperation.Reset),
            Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand, cancellationToken: new CancellationToken(true));
        fixture.ViewModel.ResponseTitle.Should().Be("Speech-text preference not confirmed.");
        fixture.ViewModel.SpeechTextConfigurationStatus.Should().Be("This setting could not be used. Speech-text preference or admission/evidence is unconfirmed. Captions remain off; inspect saved state and audit receipts before explicit repair.");
        fixture.ViewModel.Dispose();
        await fixture.ViewModel.ResetSpeechTextCommand.ExecuteAsync();
        fixture.ViewModel.CanChangeSpeechText.Should().BeFalse();
        fixture.ViewModel.SelectedSpeechTextChoice = null;
        fixture.ViewModel.ReportSpeechCaptionPresentationFailure("SyntheticNativeFailure");
    }

    [Theory]
    [InlineData("save")]
    [InlineData("disposed")]
    [InlineData("late-host")]
    [InlineData("late-complete")]
    [InlineData("presentation")]
    [InlineData("no-subscriber")]
    [InlineData("call-denied")]
    public async Task Caption_configuration_failures_and_late_privacy_are_visible_without_automatic_replay(string stage)
    {
        var fixture = new Fixture(enableSpeechText: true, subscribeToWindowActions: stage is not "no-subscriber");
        await using var admission = fixture.OutputAdmission;
        if (stage is "call-denied")
        {
            fixture.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
            fixture.Voice.DefaultMicrophoneId = "voice-fixture";
        }
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        if (stage is "save" or "disposed") { fixture.CaptionPreferences.Failure = new IOException(); }
        if (stage is "disposed") { fixture.CaptionPreferences.AfterSave = fixture.ViewModel.Dispose; }
        if (stage is "late-host" or "late-complete")
        {
            fixture.ViewModel.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(fixture.ViewModel.SpeechTextChoices), StringComparison.Ordinal)
                    && (stage is "late-host" || fixture.ViewModel.SpeechCaptionPlacement is not null))
                {
                    fixture.Session.IsUnlocked = false;
                }

            };
        }
        if (stage is "presentation")
        {
            fixture.ViewModel.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(fixture.ViewModel.ResponseBody), StringComparison.Ordinal))
                {
                    fixture.Session.IsUnlocked = false;
                }
            };
        }
        if (stage is "call-denied")
        {
            fixture.CallState.SetState(CallState.Unknown);
            await fixture.Dispatcher.LastInvocation;
            await fixture.ViewModel.ExecuteSpeechTextCommandAsync(new(AppearanceCommandOperation.Reset),
                Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand, cancellationToken: TestContext.Current.CancellationToken);
            fixture.ViewModel.ResponseBody.Should().Contain("\"outcome\":\"denied\"");
        }
        else { await fixture.RunAsync(stage is "late-complete" ? "get settings.responses.presentation.speech-text" : "set settings.responses.presentation.speech-text to CurrentUtterance"); }
        if (stage is "late-host" or "late-complete") { fixture.Session.IsUnlocked.Should().BeFalse(); }
        fixture.TextToSpeech.SpokenText.Should().BeNull();

        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
    }

    [Fact]
    public async Task Activated_caption_binds_original_capture_generation_and_does_not_reopen_capture()
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        fixture.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        fixture.Voice.DefaultMicrophoneId = "voice-fixture";
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("set settings.responses.presentation.speech-text to CurrentUtterance");
        await fixture.RaiseActivatedTranscriptAsync("get settings.responses.presentation.speech-text", 1);
        await fixture.ViewModel.BeginPushToTalkAsync();
        await fixture.ViewModel.EndPushToTalkAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.TextToSpeech.SpeakStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = fixture.Voice.RaiseTranscriptAsync("Kora, show your window", 1);
        await fixture.TextToSpeech.SpeakStarted.Task;
        fixture.TextToSpeech.CaptionPlaybackId.Should().NotBeNull(fixture.ViewModel.SpeechTextConfigurationStatus);
        fixture.ViewModel.IsSpeaking.Should().BeTrue();
        fixture.ViewModel.IsSpeechResponseEnabled.Should().BeTrue(fixture.ViewModel.ResponseOutputStatus);
        var starts = fixture.Voice.StartCalls;
        fixture.TextToSpeech.PlaybackFrame = new(true, 0.5, fixture.TextToSpeech.CaptionPlaybackId, 2);
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().NotBeNull(fixture.ViewModel.SpeechTextConfigurationStatus);
        fixture.ViewModel.IsSpeechCaptionVisible.Should().BeTrue();
        fixture.Voice.AdvanceGeneration();
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.Voice.StartCalls.Should().Be(starts);
        fixture.TextToSpeech.SpeakGate.SetResult();
        await response;
    }

    [Theory]
    [InlineData("visual-only")]
    [InlineData("call")]
    [InlineData("provider")]
    [InlineData("sentence-cap")]
    public async Task Suppressed_or_failed_response_keeps_the_answer_panel_without_a_fictitious_caption(string stage)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("set settings.responses.presentation.speech-text to CurrentUtterance");
        fixture.TextToSpeech.ClearSpokenResponse();
        if (stage is "visual-only") { fixture.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (stage is "call") { fixture.CallState.SetState(CallState.Unknown); await fixture.Dispatcher.LastInvocation; }
        if (stage is "provider") { fixture.TextToSpeech.SpeakException = new InvalidOperationException("Synthetic provider failure"); }
        await fixture.RunAsync(stage is "sentence-cap" ? "what version are you running" : "what power action is pending");
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.IsSpeechCaptionVisible.Should().BeFalse();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();

        if (stage is not "provider") { fixture.TextToSpeech.SpokenText.Should().BeNull(); }
    }

    [Fact]
    public async Task Native_typed_and_activated_configuration_never_speak_capture_or_reason()
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        await fixture.RunAsync("Kora, list speech text settings");
        fixture.ViewModel.ResponseBody.Should().Contain("\"default\":\"Off\"").And.Contain("\"source\":\"default\"");
        await fixture.RunAsync("set settings.responses.presentation.speech-text to CurrentUtterance");
        fixture.CaptionPreferences.Mode.Should().Be(SpeechTextMode.CurrentUtterance);
        await fixture.RunAsync("status settings.responses.presentation.speech-text");
        fixture.ViewModel.ResponseBody.Should().Contain("\"effective\":\"CurrentUtterance\"");
        await fixture.ViewModel.RefreshSpeechTextCommand.ExecuteAsync();
        fixture.ViewModel.SelectedSpeechTextChoice = fixture.ViewModel.SpeechTextChoices.Single(choice => choice.Mode == SpeechTextMode.Off);
        await fixture.ViewModel.SaveSpeechTextCommand.ExecuteAsync();
        await fixture.ViewModel.ResetSpeechTextCommand.ExecuteAsync();
        await fixture.RaiseActivatedTranscriptAsync("Kora, set settings.responses.presentation.speech-text to CurrentUtterance", 1);
        fixture.CaptionPreferences.Mode.Should().Be(SpeechTextMode.CurrentUtterance);

        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.OutputPreferences.SavedMode.Should().BeNull();
        fixture.AudioPreferences.SavedOutputDeviceId.Should().BeNull();
        fixture.Voice.StartedPhrases.Should().Contain("get settings.responses.presentation.speech-text");
    }

    [Fact]
    public async Task Caption_option_native_typed_and_activated_routes_preserve_companions_and_never_enable_captions()
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        await fixture.RunAsync("set settings.responses.presentation.speech-text-placement to TopLeft");
        fixture.CaptionPreferences.Options.Should().Be(new SpeechCaptionOptions(SpeechCaptionPlacement.TopLeft, 5));
        fixture.ViewModel.SpeechCaptionPlacement.Should().Be(SpeechCaptionPlacement.TopLeft);
        await fixture.RunAsync("set settings.responses.presentation.speech-text-dismissal-delay to 30");
        await fixture.RunAsync("reset settings.responses.presentation.speech-text-placement");
        fixture.CaptionPreferences.Options.Should().Be(new SpeechCaptionOptions(SpeechCaptionPlacement.BottomRight, 30));
        await fixture.RaiseActivatedTranscriptAsync("Kora, reset settings.responses.presentation.speech-text-dismissal-delay", 1);
        fixture.CaptionPreferences.Options.Should().Be(SpeechCaptionOptions.Default);
        fixture.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.DismissalDelay;
        fixture.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.DismissalDelay;
        await fixture.ViewModel.RefreshSpeechTextCommand.ExecuteAsync();
        fixture.ViewModel.SelectedSpeechCaptionChoice = fixture.ViewModel.SpeechCaptionOptionChoices.Single(choice => choice.CaptionValue == new SpeechCaptionValue.Delay(0));
        await fixture.ViewModel.SaveSpeechCaptionOptionCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options!.DismissalDelaySeconds.Should().Be(0);
        await fixture.ViewModel.ResetSpeechCaptionOptionCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options!.DismissalDelaySeconds.Should().Be(5);
        await fixture.RunAsync("get settings.responses.presentation.speech-text-pin");
        fixture.ViewModel.Transcript.Should().Contain("run-only/current-caption");
        await fixture.RunAsync("set settings.responses.presentation.speech-text-pin to true");
        fixture.ViewModel.Transcript.Should().Contain("requires");
        fixture.CaptionPreferences.Mode.Should().BeNull();
        fixture.TextToSpeech.SpokenText.Should().BeNull();

        fixture.Voice.StartedPhrases.Should().Contain("set settings.responses.presentation.speech-text-placement to TopLeft");
    }

    [Theory]
    [InlineData(SpeechTextMode.CurrentUtterance)]
    [InlineData(SpeechTextMode.CurrentSentence)]
    public async Task Normal_completion_keeps_a_pinned_caption_but_stop_and_source_changes_still_retire_it(SpeechTextMode mode)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        fixture.CaptionPreferences.Mode = mode;
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.RefreshSpeechTextCommand.ExecuteAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = fixture.RunAsync("show your window");
        await fixture.TextToSpeech.SpeakStarted.Task;
        fixture.TextToSpeech.PlaybackFrame = CaptionFrame(fixture, mode, 4);
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        await fixture.ViewModel.ToggleSpeechCaptionPinCommand.ExecuteAsync();
        fixture.ViewModel.IsSpeechCaptionPinned.Should().BeTrue();
        fixture.ViewModel.SpeechCaptionPinLabel.Should().Be("Unpin");
        fixture.TextToSpeech.SpeakGate.SetResult();
        await response;
        fixture.ViewModel.IsSpeechCaptionVisible.Should().BeTrue();
        fixture.ViewModel.IsPreviousSpeechCaption.Should().BeTrue();
        fixture.ViewModel.SpeechCaptionLabel.Should().Be("PREVIOUS SPEECH");
        await fixture.RunAsync("reset settings.responses.presentation.speech-text-pin");
        fixture.ViewModel.IsSpeechCaptionPinned.Should().BeFalse();
        fixture.ViewModel.SpeechCaptionPinLabel.Should().Be("Pin");
        await fixture.RunAsync("set settings.responses.presentation.speech-text-pin to true");
        fixture.ViewModel.IsSpeechCaptionPinned.Should().BeTrue();
        await fixture.RunAsync("get settings.responses.presentation.speech-text");
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.ViewModel.IsSpeechCaptionPinned.Should().BeFalse();
    }

    [Fact]
    public async Task Protected_call_original_voice_cannot_pin_and_remains_visual()
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.CallState.SetState(CallState.Unknown);
        await fixture.Dispatcher.LastInvocation;
        await fixture.ViewModel.ExecuteSpeechTextCommandAsync(
            new(AppearanceCommandOperation.Set, IsPinControl: true, PinValue: true),
            Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand, cancellationToken: TestContext.Current.CancellationToken);
        fixture.ViewModel.IsSpeechCaptionPinned.Should().BeFalse();
        fixture.ViewModel.Transcript.Should().Contain("requires");
    }

    [Fact]
    public async Task Actual_playback_only_exact_text_and_finish_remove_the_caption_without_duplicate_tts()
    {
        var log = new CaptionPresentationLogger();
        var fixture = new Fixture(enableSpeechText: true, logger: log);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("set settings.responses.presentation.speech-text to CurrentUtterance");
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = fixture.RunAsync("show your window");
        await fixture.TextToSpeech.SpeakStarted.Task;
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.TextToSpeech.CaptionPlaybackId.Should().NotBeNull();
        fixture.TextToSpeech.PlaybackFrame = new(true, 0.5, fixture.TextToSpeech.CaptionPlaybackId, 4);
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().Be(fixture.TextToSpeech.SpokenText);
        fixture.ViewModel.IsSpeechCaptionVisible.Should().BeTrue();
        fixture.TextToSpeech.PlaybackFrame = SpeechPlaybackFrame.Inactive;
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.TextToSpeech.PlaybackFrame = new(true, 0.5, fixture.TextToSpeech.CaptionPlaybackId, 4);
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.TextToSpeech.SpeakGate.SetResult();
        await response;

        log.Messages.Should().NotContain(message => message.Contains(fixture.TextToSpeech.SpokenText!, StringComparison.Ordinal));
    }

    private sealed class CaptionPresentationLogger : ILogger<MainViewModel>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("cancel")]
    [InlineData("ownership")]
    [InlineData("call")]
    [InlineData("lock")]
    [InlineData("disconnected")]
    [InlineData("privacy")]
    [InlineData("topology")]
    [InlineData("segment")]
    [InlineData("dispose")]
    [InlineData("source")]
    [InlineData("configuration")]
    [InlineData("configuration-failure")]
    [InlineData("feedback")]
    [InlineData("stale")]
    [InlineData("failure")]
    [InlineData("native-presentation")]
    [InlineData("native-presentation-locked")]
    [InlineData("native-presentation-no-subscriber")]
    [InlineData("stop", SpeechTextMode.CurrentSentence)]
    [InlineData("cancel", SpeechTextMode.CurrentSentence)]
    [InlineData("ownership", SpeechTextMode.CurrentSentence)]
    [InlineData("call", SpeechTextMode.CurrentSentence)]
    [InlineData("lock", SpeechTextMode.CurrentSentence)]
    [InlineData("disconnected", SpeechTextMode.CurrentSentence)]
    [InlineData("privacy", SpeechTextMode.CurrentSentence)]
    [InlineData("topology", SpeechTextMode.CurrentSentence)]
    [InlineData("segment", SpeechTextMode.CurrentSentence)]
    [InlineData("dispose", SpeechTextMode.CurrentSentence)]
    [InlineData("source", SpeechTextMode.CurrentSentence)]
    [InlineData("configuration", SpeechTextMode.CurrentSentence)]
    [InlineData("configuration-failure", SpeechTextMode.CurrentSentence)]
    [InlineData("feedback", SpeechTextMode.CurrentSentence)]
    [InlineData("stale", SpeechTextMode.CurrentSentence)]
    [InlineData("failure", SpeechTextMode.CurrentSentence)]
    [InlineData("native-presentation", SpeechTextMode.CurrentSentence)]
    [InlineData("native-presentation-locked", SpeechTextMode.CurrentSentence)]
    [InlineData("native-presentation-no-subscriber", SpeechTextMode.CurrentSentence)]
    public async Task Caption_is_retired_on_every_applicable_transition_and_never_restored(string transition,
        SpeechTextMode mode = SpeechTextMode.CurrentUtterance)
    {
        var log = new CaptionPresentationLogger();
        var fixture = new Fixture(enableSpeechText: true, logger: log,
            enableInCallFeedback: transition is "feedback",
            subscribeToWindowActions: transition is not "native-presentation-no-subscriber");
        await using var admission = fixture.OutputAdmission;
        fixture.CaptionPreferences.Mode = mode;
        fixture.CaptionPreferences.Options = new(SpeechCaptionPlacement.BottomRight, 5, true);
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("keep speech text visible for ten seconds");
        fixture.ViewModel.ReaderTextScalePercent = 200;
        await fixture.ViewModel.AppearanceUpdate;
        fixture.ViewModel.EnsureReaderTypographyAvailable();
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = fixture.RunAsync("show your window");
        await fixture.TextToSpeech.SpeakStarted.Task;
        var frame = CaptionFrame(fixture, mode, 8) with
        {
            WordAlignmentAvailable = true,
            Word = new(new(new(fixture.TextToSpeech.CaptionPlaybackId!.Value, 8), 0, 1, TimeSpan.Zero),
                TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(9)),
        };
        fixture.TextToSpeech.PlaybackFrame = frame;
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().NotBeNull();
        fixture.ViewModel.SpeechCaptionEmphasis.Should().NotBeNull();
        switch (transition)
        {
            case "stop": await fixture.ViewModel.StopSpeechCommand.ExecuteAsync(); break;
            case "cancel": await fixture.ViewModel.CancelCurrentTaskAsync(); break;
            case "ownership": fixture.ViewModel.BindCallOwnershipGate(static () => false); break;
            case "call": fixture.CallState.SetState(CallState.Unknown); await fixture.Dispatcher.LastInvocation; break;
            case "lock": fixture.Session.IsUnlocked = false; break;
            case "disconnected":
                fixture.PrivacyObservation.Current = fixture.PrivacyObservation.Current with { SessionState = WindowsSessionState.Disconnected };
                break;
            case "privacy":
                fixture.PrivacyObservation.Current = fixture.PrivacyObservation.Current with { MicrophoneAccess = MicrophoneAccessState.Unknown };
                break;
            case "topology":
                fixture.PrivacyObservation.Current = fixture.PrivacyObservation.Current with { TopologyRevision = 2 };
                break;
            case "segment": fixture.TextToSpeech.PlaybackFrame = frame with { Segment = 1 }; break;
            case "dispose":
                fixture.ViewModel.Dispose();
                fixture.ViewModel.ReportSpeechCaptionPresentationFailure("SyntheticNativeFailure");
                break;
            case "source": fixture.ViewModel.ReportPresenceInputFailure("Synthetic failure"); break;
            case "configuration": await fixture.ViewModel.ResetSpeechTextCommand.ExecuteAsync(); break;
            case "feedback":
                fixture.FeedbackPreferences.Value = InCallFeedbackMode.Inherit;
                fixture.FeedbackConfiguration!.Observe();
                fixture.ViewModel.SpeechCaptionText.Should().BeNull();
                break;
            case "configuration-failure":
                fixture.CaptionPreferences.Failure = new IOException();
                await fixture.ViewModel.ResetSpeechTextCommand.ExecuteAsync();
                break;
            case "stale": fixture.TextToSpeech.PlaybackFrame = frame with { Generation = 9 }; break;
            case "failure": fixture.TextToSpeech.PlaybackFrameException = new("Synthetic output failure"); break;
            case "native-presentation":
                var recoveryRequested = false;
                fixture.ViewModel.WindowActionRequested += (_, _) => recoveryRequested = true;
                fixture.ViewModel.ReportSpeechCaptionPresentationFailure("SyntheticNativeFailure");
                recoveryRequested.Should().BeTrue();
                fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
                break;
            case "native-presentation-locked":
                fixture.Session.IsUnlocked = false;
                fixture.ViewModel.ReportSpeechCaptionPresentationFailure("SyntheticNativeFailure");
                break;
            case "native-presentation-no-subscriber":
                fixture.ViewModel.ReportSpeechCaptionPresentationFailure("SyntheticNativeFailure");
                fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
                break;
        }
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.ViewModel.IsSpeechCaptionVisible.Should().BeFalse();
        fixture.ViewModel.SpeechCaptionEmphasis.Should().BeNull();
        fixture.TextToSpeech.PlaybackFrameException = null;
        fixture.ViewModel.BindCallOwnershipGate(static () => true);
        fixture.Session.IsUnlocked = true;
        fixture.TextToSpeech.PlaybackFrame = frame;
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.TextToSpeech.SpeakGate.TrySetResult();
        await response;
        fixture.ViewModel.SpeechCaptionEmphasis.Should().BeNull();
        log.Messages.Should().NotContain(message => message.Contains(fixture.TextToSpeech.SpokenText!, StringComparison.Ordinal));
    }

    private static SpeechPlaybackFrame CaptionFrame(Fixture fixture, SpeechTextMode mode, long generation)
    {
        var id = fixture.TextToSpeech.CaptionPlaybackId!.Value;
        var frame = new SpeechPlaybackFrame(true, 0.5, id, generation);
        if (mode == SpeechTextMode.CurrentSentence)
        {
            var first = SpeechSentenceMap.Create(fixture.TextToSpeech.SpokenText!)!.Sentences[0];
            frame = frame with
            {
                SentenceAlignmentAvailable = true,
                Sentence = new(new(new(id, generation), first.Start, first.Length, TimeSpan.Zero),
                    TimeSpan.Zero, TimeSpan.FromSeconds(9)),
            };
        }
        return frame;
    }
}