using AwesomeAssertions;

using Kora.Application.ViewModels;
using Kora.Application.Voice;
using Kora.Core.Dependencies;
using Kora.Core.Voice;
using Kora.Testing;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task WakeWordDownloadsMissingDataOnceThenSwitchesOnAndOffAndRemovesData()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await wake.Fixture.ViewModel.InitializeAsync();
        var model = wake.Fixture.ViewModel;
        model.CanChangeWakeWord.Should().BeFalse("Settings must be open to change the wake word");
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        wake.Data.Store.Inspections.Should().Be(0);
        BindWakeWordSettings(model);
        model.IsWakeWordAvailable.Should().BeTrue();
        model.WakeWordDescription.Should().Contain("Say \"Kora\"").And.Contain("about 1 MB");
        model.WakeWordStatus.Should().Be("Off.");
        model.CanRemoveWakeWordData.Should().BeTrue();

        await model.TurnWakeWordOnCommand.ExecuteAsync();

        wake.Data.Store.Prepares.Should().Be(1);
        model.IsWakeWordOn.Should().BeTrue();
        model.HasWakeWordFailure.Should().BeFalse();
        model.WakeWordStatus.Should().Be("On.");
        model.CanRemoveWakeWordData.Should().BeFalse("data in use is never removed");
        await model.RemoveWakeWordDataCommand.ExecuteAsync();
        wake.Data.Store.Removals.Should().Be(0);
        configuration.Get().Effective!.Selection.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection);

        await model.TurnWakeWordOffCommand.ExecuteAsync();
        model.IsWakeWordOn.Should().BeFalse();
        configuration.Get().Effective!.Selection.Should().Be(SpeechInputSelection.Default);
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        wake.Data.Store.Prepares.Should().Be(1, "verified data is not downloaded again");
        model.IsWakeWordOn.Should().BeTrue();
        await model.TurnWakeWordOffCommand.ExecuteAsync();

        wake.Data.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
        { ExactBytes = 72, Inventory = "Exact fixture inventory." };
        await model.RemoveWakeWordDataCommand.ExecuteAsync();
        wake.Data.Store.Removals.Should().Be(1);
        model.WakeWordStatus.Should().Be("Downloaded speech data removed.");
        model.HasWakeWordFailure.Should().BeFalse();
        wake.Fixture.Voice.StartCalls.Should().Be(0, "changing the wake word never opens the microphone");
        model.Dispose();
    }

    [Fact]
    public async Task WakeWordReportsDownloadSwitchAndRemovalFailuresWithoutTurningOn()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await wake.Fixture.ViewModel.InitializeAsync();
        var model = wake.Fixture.ViewModel;
        BindWakeWordSettings(model);
        bool? changeableDuringDownload = null;
        wake.Data.Store.BeforeWrite = () => changeableDuringDownload = model.CanChangeWakeWord;
        wake.Data.Store.WriteFailure = new IOException("Fixture download failure.");

        await model.TurnWakeWordOnCommand.ExecuteAsync();

        changeableDuringDownload.Should().BeFalse();
        model.IsWakeWordOn.Should().BeFalse();
        model.HasWakeWordFailure.Should().BeTrue();
        model.WakeWordStatus.Should().Contain("couldn't download or check the speech data");

        wake.Data.Store.WriteFailure = null;
        wake.Data.Store.InspectionFailure = new IOException("Fixture inspection failure.");
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        wake.Data.Store.Prepares.Should().Be(0, "unreadable data is neither assumed ready nor downloaded over");
        model.IsWakeWordOn.Should().BeFalse();
        model.WakeWordStatus.Should().Contain("couldn't download or check the speech data");
        wake.Data.Store.InspectionFailure = null;
        wake.Fixture.InputPreferences.WriteFailure = new IOException("Fixture preference failure.");
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        wake.Data.Store.Prepares.Should().Be(1);
        model.IsWakeWordOn.Should().BeFalse();
        model.HasWakeWordFailure.Should().BeTrue();
        model.WakeWordStatus.Should().Be("Kora couldn't turn on the wake word. Your speech input wasn't changed.");

        wake.Data.Store.State = new(false, false, SpeechComponentOwnership.Missing, "missing");
        await model.RemoveWakeWordDataCommand.ExecuteAsync();
        model.HasWakeWordFailure.Should().BeTrue();
        model.WakeWordStatus.Should().Be("Speech data removal couldn't be confirmed. Check wake-word status in Settings > Speech & audio before changing it again.");
        model.Dispose();
    }

    [Fact]
    public async Task WakeWordStartupCheckVerifiesSavedDataAndKeepsTheSettingOnWhenTheCheckFails()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await wake.Fixture.ViewModel.InitializeAsync();
        var model = wake.Fixture.ViewModel;
        model.StartWakeWordStartupCheck();
        await model.WakeWordStartupCheck;
        wake.Data.Store.Inspections.Should().Be(0, "nothing is checked while the wake word is off");
        BindWakeWordSettings(model);
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        model.BindSpeechComponentNativeLifetime(() => false);
        var inspections = wake.Data.Store.Inspections;

        model.StartWakeWordStartupCheck();
        await model.WakeWordStartupCheck;

        wake.Data.Store.Inspections.Should().BeGreaterThan(inspections);
        model.HasWakeWordFailure.Should().BeFalse();
        model.WakeWordStatus.Should().Be("On.");
        wake.Data.Store.State = new(false, false, SpeechComponentOwnership.Missing, "missing");

        model.StartWakeWordStartupCheck();
        await model.WakeWordStartupCheck;

        model.IsWakeWordOn.Should().BeTrue("a failed check never turns the setting off");
        model.HasWakeWordFailure.Should().BeTrue();
        model.WakeWordStatus.Should().Be(model.WakeWordStartupFailure);
        wake.Data.Store.Prepares.Should().Be(1, "the startup check never downloads");
        wake.Fixture.Voice.StartCalls.Should().Be(0, "the startup check never opens the microphone");
        model.Dispose();

        var plain = new Fixture();
        plain.ViewModel.StartWakeWordStartupCheck();
        await plain.ViewModel.WakeWordStartupCheck;
        plain.ViewModel.HasWakeWordFailure.Should().BeFalse();
        plain.ViewModel.Dispose();
    }

    [Fact]
    public async Task WakeWordIsUnavailableForOtherNamesAndWithoutSpeechData()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await wake.Fixture.ViewModel.InitializeAsync();
        var model = wake.Fixture.ViewModel;
        BindWakeWordSettings(model);
        await model.SetAssistantNameAsync("Nova");
        model.IsWakeWordAvailable.Should().BeFalse();
        model.CanChangeWakeWord.Should().BeFalse();
        model.WakeWordStatus.Should().Be("Only works when the assistant name is Kora.");
        await model.TurnWakeWordOffCommand.ExecuteAsync();
        model.Dispose();

        var plain = new Fixture();
        plain.ViewModel.IsWakeWordAvailable.Should().BeFalse();
        plain.ViewModel.IsWakeWordOn.Should().BeFalse();
        plain.ViewModel.CanRemoveWakeWordData.Should().BeFalse();
        plain.ViewModel.WakeWordDescription.Should().Be("Wake word isn't available on this PC. Use the microphone button or a microphone shortcut instead.");
        plain.ViewModel.WakeWordStatus.Should().Be("Not available.");
        await plain.ViewModel.RemoveWakeWordDataCommand.ExecuteAsync();
        plain.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("locked")]
    [InlineData("hidden")]
    public async Task WakeWordDataRemovalRequiresAnAvailableOpenSettingsHost(string blocker)
    {
        var data = new SpeechComponentSetupFixture();
        data.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
        { ExactBytes = 72, Inventory = "Exact fixture inventory." };
        var fixture = new Fixture(speechComponentSetup: data.Service, enableSpeechInput: true);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindSpeechInputNativeLifetime(() => true);
        fixture.ViewModel.BindSpeechComponentNativeLifetime(() => blocker is not "hidden");
        if (blocker is "unavailable") { fixture.InputRuntime.InitializeProfile(null); }
        if (blocker is "locked") { fixture.Session.IsUnlocked = false; }
        fixture.ViewModel.IsWakeWordOn.Should().BeFalse();
        fixture.ViewModel.IsWakeWordAvailable.Should().BeFalse("this runtime offers no wake profile");
        fixture.ViewModel.WakeWordStatus.Should().Be("Not available right now.");
        fixture.ViewModel.CanRemoveWakeWordData.Should().Be(blocker is "unavailable");
        await fixture.ViewModel.RemoveWakeWordDataCommand.ExecuteAsync();
        data.Store.Removals.Should().Be(blocker is "unavailable" ? 1 : 0);
        fixture.ViewModel.Dispose();
    }

    private static void BindWakeWordSettings(MainViewModel model)
    {
        model.BindSpeechInputNativeLifetime(() => true);
        model.BindSpeechComponentNativeLifetime(() => true);
    }

    private static (Fixture Fixture, SpeechComponentSetupFixture Data, Func<HandsFreeVoiceRecognitionService> Voice) CreateWakeWordFixture()
    {
        var data = new SpeechComponentSetupFixture();
        var stage = new HandsFreeStage { SupportedNames = [SpeechInputProfileCatalogue.WakeName] };
        HandsFreeVoiceRecognitionService? voice = null;
        var fixture = new Fixture(enableSpeechInput: true, speechComponentSetup: data.Service, voiceDecorator: native =>
            voice = new HandsFreeVoiceRecognitionService(native, stage, NullLogger<HandsFreeVoiceRecognitionService>.Instance));
        return (fixture, data, () => voice!);
    }
}
