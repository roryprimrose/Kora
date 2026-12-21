using System.Text.Json;
using AwesomeAssertions;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sentence_visual_fallback_revalidates_reentrant_privacy_before_starting_speech(bool afterShow)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        fixture.CaptionPreferences.Mode = SpeechTextMode.CurrentSentence;
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.RefreshSpeechTextCommand.ExecuteAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        void Revoke()
        {
            if (fixture.ViewModel.IsSpeaking) { fixture.Session.IsUnlocked = false; }
        }
        if (afterShow) { fixture.ViewModel.WindowActionRequested += (_, _) => Revoke(); }
        else
        {
            fixture.ViewModel.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(fixture.ViewModel.IsVisualResponseVisible)) { Revoke(); }
            };
        }
        await fixture.RunAsync("show your window");
        fixture.Session.IsUnlocked.Should().BeFalse();
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        fixture.TextToSpeech.CaptionPlaybackId.Should().BeNull();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.ViewModel.IsSpeaking.Should().BeFalse();
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("native")]
    [InlineData("activated")]
    public async Task Sentence_controls_refuse_new_requests_but_allow_legacy_status_and_reset(string route)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        if (route is "native")
        {
            await fixture.ViewModel.RefreshSpeechTextCommand.ExecuteAsync();
            fixture.ViewModel.SpeechTextChoices.Select(choice => choice.Mode)
                .Should().Equal(SpeechTextMode.Off, SpeechTextMode.CurrentUtterance);
            var current = fixture.ViewModel.SpeechTextChoices[0];
            fixture.ViewModel.SelectedSpeechTextChoice = new(SpeechTextMode.CurrentSentence, current.Revision,
                current.Owner, current.Session, current.Origin, current.Eligible);
            fixture.ViewModel.SelectedSpeechTextChoice.Label.Should().Contain("unavailable");
            await fixture.ViewModel.SaveSpeechTextCommand.ExecuteAsync();
        }
        else if (route is "activated")
        {
            await fixture.RaiseActivatedTranscriptAsync("Kora, set settings.responses.presentation.speech-text to CurrentSentence", 1);
        }
        else { await fixture.RunAsync("set settings.responses.presentation.speech-text to CurrentSentence"); }
        fixture.CaptionPreferences.Mode.Should().BeNull();
        fixture.ViewModel.Transcript.Should().Contain("unavailable").And.Contain("Show spoken words");
        if (route is "activated")
        {
            fixture.Voice.StartedPhrases.Should().Contain("set settings.responses.presentation.speech-text to CurrentSentence");
        }
        else { fixture.Voice.StartedPhrases.Should().BeEmpty("saving a typed/native preference does not open capture"); }
        fixture.TextToSpeech.SpokenText.Should().BeNull();

        fixture.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "configuration.speech-text", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        fixture.CaptionPreferences.Mode = SpeechTextMode.CurrentSentence;
        await fixture.RunAsync("status settings.responses.presentation.speech-text");
        fixture.ViewModel.SelectedSpeechTextChoice.Should().BeNull();
        fixture.ViewModel.SpeechTextConfigurationStatus.Should().Contain("Sentence captions are saved but unavailable.");
        using (var status = JsonDocument.Parse(fixture.ViewModel.ResponseBody))
        {
            status.RootElement.GetProperty("effective").GetString().Should().Be("CurrentSentence");
            status.RootElement.GetProperty("recovery").GetString().Should().Be(
                "Sentence captions are saved but unavailable. The complete answer remains on screen. Choose Show spoken words in Speech captions to see the full spoken text.");
        }
        await fixture.RunAsync("reset settings.responses.presentation.speech-text");
        fixture.CaptionPreferences.Mode.Should().Be(SpeechTextMode.Off);
        fixture.Audit.Events.Should().ContainSingle(item => string.Equals(item.ActionId, "configuration.speech-text", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Admitted_speech_consumes_matching_sentence_frames_and_preserves_complete_visual_answer(bool unavailable)
    {
        var fixture = new Fixture(subscribeToWindowActions: !unavailable, enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        fixture.CaptionPreferences.Mode = SpeechTextMode.CurrentSentence;
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.RefreshSpeechTextCommand.ExecuteAsync();
        fixture.ViewModel.DefaultResponseMode = ResponseOutputMode.VoiceOnly;
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = fixture.TextToSpeech.SpeakCalls;
        var response = fixture.RunAsync("what power action is pending");
        await Task.WhenAny(fixture.TextToSpeech.SpeakStarted.Task, response);
        fixture.TextToSpeech.SpeakStarted.Task.IsCompleted.Should().BeTrue(fixture.ViewModel.ResponseOutputStatus);
        var spoken = fixture.TextToSpeech.SpokenText!;
        var map = SpeechSentenceMap.Create(spoken)!;
        map.Sentences.Should().HaveCountGreaterThan(1);
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        var body = fixture.ViewModel.ResponseBody;
        body.Should().NotBeNullOrWhiteSpace();
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        var id = fixture.TextToSpeech.CaptionPlaybackId;
        var frame = new SpeechPlaybackFrame(true, 0.5, id, 4, SentenceAlignmentAvailable: !unavailable);
        fixture.TextToSpeech.PlaybackFrame = frame;
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        var first = map.Sentences[0];
        frame = frame with { Sentence = new(new(new(id!.Value, 4), first.Start, first.Length, TimeSpan.Zero),
            TimeSpan.Zero, TimeSpan.FromSeconds(9)) };
        fixture.TextToSpeech.PlaybackFrame = frame;
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().Be(unavailable ? null : map.GetText(first));
        fixture.ViewModel.SpeechCaptionLabel.Should().Be("CURRENT PLAYBACK - SENTENCE");
        var next = map.Sentences[1];
        fixture.TextToSpeech.PlaybackFrame = frame with
        {
            Sentence = new(new(new(id.Value, 4), next.Start, next.Length, TimeSpan.FromSeconds(2)),
                TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(9)),
        };
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().Be(unavailable ? null : map.GetText(next));
        fixture.TextToSpeech.SpeakGate.SetResult();
        await response;
        fixture.ViewModel.SpeechCaptionText.Should().Be(unavailable ? null : map.GetText(next));
        fixture.ViewModel.ResponseBody.Should().Be(body);

        fixture.TextToSpeech.SpeakCalls.Should().Be(calls + 1);
        await fixture.RunAsync("reset settings.responses.presentation.speech-text");
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
    }
}
