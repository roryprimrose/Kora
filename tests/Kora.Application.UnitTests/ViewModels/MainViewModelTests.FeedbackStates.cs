using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Core.Dependencies;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task PhaseB_wake_feedback_reads_the_current_name_without_renaming_the_fixed_wake_phrase()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        var model = wake.Fixture.ViewModel;
        await model.InitializeAsync();
        var changed = new List<string?>();
        model.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        await model.SetAssistantNameAsync("Nova");

        model.WakeWordDescription.Should().Contain("Nova only listens").And.Contain("Say \"Kora\"");
        model.WakeWordStartupFailure.Should().StartWith("Nova couldn't").And.Contain("saying \"Kora\"");
        changed.Should().Contain(nameof(MainViewModel.WakeWordDescription));

        await model.SetAssistantNameAsync("Atlas");

        model.WakeWordDescription.Should().Contain("Atlas only listens").And.NotContain("Nova");
        model.WakeWordStartupFailure.Should().StartWith("Atlas couldn't").And.NotContain("Nova");
        model.Dispose();
    }

    [Fact]
    public async Task PhaseB_displayed_startup_failure_follows_rename_and_clears_after_a_successful_check()
    {
        var wake = CreateWakeWordFixture(Kora.Core.Voice.SpeechInputProfileCatalogue.NativeWakeSelection);
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        var model = wake.Fixture.ViewModel;
        wake.Data.Store.State = new(false, false, SpeechComponentOwnership.Missing, "missing");
        await model.InitializeAsync();
        await model.WakeWordStartupCheck;
        BindWakeWordSettings(model);
        model.IsWakeWordOn.Should().BeTrue("the failed startup retains saved intent, not capture authority");
        model.HasWakeWordFailure.Should().BeTrue();
        var changed = new List<string?>();
        model.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        await model.SetAssistantNameAsync("Nova");

        model.WakeWordStatus.Should().Contain("currently supports only Kora").And.Contain("Your name has not been changed.");
        model.WakeWordStartupFailure.Should().StartWith("Nova couldn't").And.Contain("saying \"Kora\"");
        model.HasWakeWordFailure.Should().BeTrue();
        changed.Should().Contain(nameof(MainViewModel.WakeWordStatus));

        await model.SetAssistantNameAsync("Kora");
        model.WakeWordStatus.Should().Be(model.WakeWordStartupFailure).And.StartWith("Kora couldn't");
        wake.Data.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
        { ExactBytes = 72, Inventory = "Exact fixture inventory." };
        await model.TurnWakeWordOffCommand.ExecuteAsync();
        await model.TurnWakeWordOnCommand.ExecuteAsync();

        model.HasWakeWordFailure.Should().BeFalse();
        model.IsWakeWordOn.Should().BeTrue();
        model.WakeWordStatus.Should().Contain("Allow listening on this device");
        model.HasVoiceConsent.Should().BeFalse();
        await model.TurnWakeWordOffCommand.ExecuteAsync();
        model.WakeWordStatus.Should().StartWith("Off.");
        wake.Data.Store.Prepares.Should().Be(0);
        wake.Fixture.Voice.StartCalls.Should().Be(0);
        model.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PhaseB_volume_failure_keeps_uncertainty_without_disclosing_exception_payload(bool native)
    {
        var fixture = new Fixture(enablePlaybackVolume: true);
        await using var admission = fixture.OutputAdmission;
        var model = fixture.ViewModel;
        await model.InitializeAsync();
        fixture.VolumePreferences.WriteFailure = new IOException("Private exception payload");
        var microphoneStarts = fixture.Voice.StartCalls;
        if (native)
        {
            model.BindPlaybackVolumeNativeLifetime(static () => true);
            model.SelectedPlaybackVolume = 30;
            await model.SavePlaybackVolumeCommand.ExecuteAsync();
        }
        else
        {
            await fixture.RunAsync("set settings.speech-audio.output.playback-volume to 30");
        }

        model.ResponseTitle.Should().Be("Volume preference not confirmed.");
        model.ResponseBody.Should().Contain("The cause is unknown").And.NotContain("Private exception payload")
            .And.NotContain("Nothing was changed");
        fixture.VolumePreferences.Value.Should().BeNull();
        model.IsSpeechOutputAvailable.Should().BeFalse();
        fixture.Voice.StartCalls.Should().Be(microphoneStarts);
        model.Dispose();
    }
}
