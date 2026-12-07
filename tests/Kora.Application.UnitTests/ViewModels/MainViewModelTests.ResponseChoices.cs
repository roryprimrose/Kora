using AwesomeAssertions;

using Kora.Core.Voice;
using Kora.Core.Communication;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Opening_settings_loads_saved_in_call_choices_once_without_writes_or_output()
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        fixture.FeedbackPreferences.Value = InCallFeedbackMode.Both;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.InCallFeedbackChoices.Should().BeEmpty();
        var title = fixture.ViewModel.ResponseTitle;
        var starts = fixture.Voice.StartCalls;
        var writes = 0;
        fixture.FeedbackPreferences.AfterWrite = () => writes++;

        await fixture.ViewModel.PrepareResponseChoicesCommand.ExecuteAsync();

        fixture.ViewModel.SelectedInCallFeedbackChoice!.Mode.Should().Be(InCallFeedbackMode.Both);
        fixture.ViewModel.InCallFeedbackChoices.Should().NotBeEmpty();
        var choices = fixture.ViewModel.InCallFeedbackChoices;
        await fixture.ViewModel.PrepareResponseChoicesCommand.ExecuteAsync();
        fixture.ViewModel.InCallFeedbackChoices.Should().BeSameAs(choices);
        fixture.ViewModel.ResponseTitle.Should().Be(title);
        fixture.Voice.StartCalls.Should().Be(starts);
        writes.Should().Be(0);
    }

    [Fact]
    public async Task Opening_settings_does_not_load_in_call_choices_without_native_lifetime()
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindInCallFeedbackNativeLifetime(static () => false);

        await fixture.ViewModel.PrepareResponseChoicesCommand.ExecuteAsync();

        fixture.ViewModel.InCallFeedbackChoices.Should().BeEmpty();
        fixture.ViewModel.SelectedInCallFeedbackChoice.Should().BeNull();
    }

    [Fact]
    public async Task Opening_settings_with_unconfirmed_in_call_preferences_keeps_choices_unavailable()
    {
        var fixture = new Fixture(enableInCallFeedback: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.FeedbackPreferences.Pending = true;
        var title = fixture.ViewModel.ResponseTitle;

        await fixture.ViewModel.PrepareResponseChoicesCommand.ExecuteAsync();

        fixture.ViewModel.InCallFeedbackChoices.Should().BeEmpty();
        fixture.ViewModel.InCallFeedbackStatus.Should().Be("This setting could not be used. Call feedback or admission/evidence is unconfirmed. "
            + "Inspect saved state and audit/intent receipts before explicit repair and refresh; full visual remains, no automatic retry.");
        fixture.ViewModel.CanInspectInCallFeedbackNative.Should().BeTrue("the failed load releases the control");
        fixture.ViewModel.CanChangeInCallFeedbackNative.Should().BeFalse();
        fixture.ViewModel.ResponseTitle.Should().Be(title);
    }

    [Fact]
    public async Task Opening_the_responses_page_loads_choices_once_without_showing_a_result()
    {
        var fixture = new Fixture(enableResponseModeConfiguration: true, enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.ResponseModeChoices.Should().BeEmpty();
        fixture.ViewModel.SpeechTextChoices.Should().BeEmpty();
        var title = fixture.ViewModel.ResponseTitle;

        await fixture.ViewModel.PrepareResponseChoicesCommand.ExecuteAsync();

        fixture.ViewModel.SelectedResponseModeChoice!.Mode.Should().Be(ResponseOutputMode.Hybrid);
        fixture.ViewModel.SelectedSpeechTextChoice!.Mode.Should().Be(SpeechTextMode.Off);
        fixture.ViewModel.SelectedSpeechCaptionChoice!.CaptionValue.Should().Be(
            new SpeechCaptionValue.Placement(SpeechCaptionOptions.Default.Placement), "the value shows the saved option, not a placeholder");
        fixture.ViewModel.CaptionDelaySeconds.Should().BeNull("a position is not a delay");
        fixture.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.DismissalDelay;
        fixture.ViewModel.CaptionDelaySeconds.Should().Be(SpeechCaptionOptions.DefaultDelaySeconds);
        fixture.ViewModel.SavedCaptionDelaySeconds.Should().Be(SpeechCaptionOptions.DefaultDelaySeconds);
        fixture.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.WordEmphasis;
        fixture.ViewModel.SelectedSpeechCaptionChoice!.CaptionValue.Should().Be(new SpeechCaptionValue.WordEmphasis(false));
        fixture.ViewModel.ResponseTitle.Should().Be(title, "loading choices shows no result");
        var modes = fixture.ViewModel.ResponseModeChoices;
        var captions = fixture.ViewModel.SpeechTextChoices;

        await fixture.ViewModel.PrepareResponseChoicesCommand.ExecuteAsync();

        fixture.ViewModel.ResponseModeChoices.Should().BeSameAs(modes, "loaded choices are kept");
        fixture.ViewModel.SpeechTextChoices.Should().BeSameAs(captions);
    }

    [Fact]
    public async Task Response_choices_that_cannot_load_stay_empty_without_showing_a_failure()
    {
        var fixture = new Fixture(enableResponseModeConfiguration: true, enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.OutputPreferences.BeginDefaultModeWrite();
        fixture.CaptionPreferences.Pending = true;
        var title = fixture.ViewModel.ResponseTitle;

        await fixture.ViewModel.PrepareResponseChoicesCommand.ExecuteAsync();

        fixture.ViewModel.ResponseModeChoices.Should().BeEmpty();
        fixture.ViewModel.SpeechTextChoices.Should().BeEmpty();
        fixture.ViewModel.SavedCaptionDelaySeconds.Should().BeNull("unconfirmed caption settings show no saved value");
        fixture.ViewModel.ResponseTitle.Should().Be(title);
        fixture.ViewModel.CanChangeResponseMode.Should().BeTrue("a failed load releases the control");
    }

    [Fact]
    public async Task Response_choices_do_not_load_without_their_settings_or_while_they_cannot_change()
    {
        var unbound = new Fixture();
        await unbound.ViewModel.PrepareResponseChoicesCommand.ExecuteAsync();
        unbound.ViewModel.ResponseModeChoices.Should().BeEmpty();
        unbound.ViewModel.SavedCaptionDelaySeconds.Should().BeNull();
        unbound.ViewModel.SelectedSpeechCaptionOption = SpeechCaptionOption.DismissalDelay;
        unbound.ViewModel.CaptionDelaySeconds.Should().BeNull("nothing is selected without caption settings");

        var fixture = new Fixture(enableResponseModeConfiguration: true, enableSpeechText: true);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.Dispose();
        await fixture.ViewModel.PrepareResponseChoicesCommand.ExecuteAsync();
        fixture.ViewModel.ResponseModeChoices.Should().BeEmpty();
        fixture.ViewModel.SpeechTextChoices.Should().BeEmpty();
    }
}
