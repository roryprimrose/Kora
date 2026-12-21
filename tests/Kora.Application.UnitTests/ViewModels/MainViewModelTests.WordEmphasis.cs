using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("typed")]
    [InlineData("native")]
    [InlineData("activated")]
    public async Task Word_emphasis_cannot_be_enabled_but_legacy_values_can_be_inspected_and_reset(string route)
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.TextToSpeech.ClearSpokenResponse();
        if (route is "native")
        {
            await fixture.ViewModel.RefreshSpeechTextCommand.ExecuteAsync();
            fixture.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.WordEmphasis;
            fixture.ViewModel.SpeechCaptionOptionChoices.Select(choice => choice.CaptionValue)
                .Should().Equal(new SpeechCaptionValue.WordEmphasis(false));
            var current = fixture.ViewModel.SpeechCaptionOptionChoices.Single();
            var retired = new Kora.Application.Configuration.SpeechTextChoice(null, current.Revision,
                current.Owner, current.Session, current.Origin, current.Eligible, new SpeechCaptionValue.WordEmphasis(true));
            retired.Label.Should().Be("On");
            fixture.ViewModel.SelectedCaptionEmphasisChoice = retired;
            await fixture.ViewModel.SaveCaptionEmphasisCommand.ExecuteAsync();
        }
        else if (route is "activated")
        {
            await fixture.RaiseActivatedTranscriptAsync("Kora, set settings.responses.presentation.speech-text-word-emphasis to true", 1);
        }
        else { await fixture.RunAsync("set settings.responses.presentation.speech-text-word-emphasis to true"); }
        fixture.ViewModel.Transcript.Should().Contain("unavailable").And.Contain("No settings changed");
        fixture.CaptionPreferences.Options.Should().BeNull();
        fixture.CaptionPreferences.Mode.Should().BeNull();
        fixture.ViewModel.HasSavedCaptionEmphasis.Should().BeFalse();
        fixture.TextToSpeech.SpokenText.Should().BeNull();

        fixture.ViewModel.SpeechCaptionEmphasis.Should().BeNull();
        fixture.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "configuration.speech-caption-word-emphasis", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        fixture.CaptionPreferences.Options = new(SpeechCaptionPlacement.BottomRight, 5, true);
        await fixture.RunAsync("get settings.responses.presentation.speech-text-word-emphasis");
        fixture.ViewModel.HasSavedCaptionEmphasis.Should().BeTrue();
        fixture.ViewModel.SpeechTextConfigurationStatus.Should().Contain("Word emphasis is saved but unavailable");
        fixture.ViewModel.ResponseBody.Should().Contain("\"saved\":\"true\"").And.Contain("\"effective\":\"true\"")
            .And.Contain("Word emphasis is unavailable");
        fixture.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.WordEmphasis;
        await fixture.ViewModel.ResetSpeechCaptionOptionCommand.ExecuteAsync();
        fixture.CaptionPreferences.Options.Should().Be(SpeechCaptionOptions.Default);
        fixture.ViewModel.HasSavedCaptionEmphasis.Should().BeFalse();
        fixture.Audit.Events.Should().ContainSingle(item => string.Equals(item.ActionId, "configuration.speech-caption-word-emphasis", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        fixture.CaptionPreferences.Mode.Should().BeNull();
        fixture.TextToSpeech.SpokenText.Should().BeNull();
    }

    [Fact]
    public async Task Word_emphasis_travels_through_admitted_output_and_completion_keeps_only_plain_previous_speech()
    {
        var fixture = new Fixture(enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        fixture.CaptionPreferences.Options = new(SpeechCaptionPlacement.BottomRight, 5, true);
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("set settings.responses.presentation.speech-text to CurrentUtterance");
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = fixture.TextToSpeech.SpeakCalls;
        var response = fixture.RunAsync("show your window");
        await fixture.TextToSpeech.SpeakStarted.Task;
        fixture.ViewModel.SpeechCaptionText.Should().BeNull();
        fixture.ViewModel.SpeechCaptionEmphasis.Should().BeNull();
        var id = fixture.TextToSpeech.CaptionPlaybackId!.Value;
        var frame = new SpeechPlaybackFrame(true, 0.5, id, 8, WordAlignmentAvailable: true,
            Word: new(new(new(id, 8), 0, 1, TimeSpan.FromSeconds(1)),
                TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(9)));
        fixture.TextToSpeech.PlaybackFrame = frame;
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionText.Should().Be(fixture.TextToSpeech.SpokenText);
        fixture.ViewModel.SpeechCaptionEmphasis.Should().Be(new Kora.Application.Voice.SpeechCaptionEmphasis(0, 1));
        fixture.TextToSpeech.SpeakGate.SetResult();
        await response;
        fixture.ViewModel.IsPreviousSpeechCaption.Should().BeTrue();
        fixture.ViewModel.SpeechCaptionText.Should().Be(fixture.TextToSpeech.SpokenText);
        fixture.ViewModel.SpeechCaptionEmphasis.Should().BeNull();
        fixture.TextToSpeech.PlaybackFrame = frame;
        fixture.ViewModel.RefreshSpeechPlaybackFrame();
        fixture.ViewModel.SpeechCaptionEmphasis.Should().BeNull();
        fixture.TextToSpeech.SpeakCalls.Should().Be(calls + 1);

    }
}
