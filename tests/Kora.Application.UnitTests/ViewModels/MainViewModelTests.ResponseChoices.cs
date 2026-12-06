using AwesomeAssertions;

using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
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
