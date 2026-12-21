using AwesomeAssertions;
using Kora.Core.Voice;

namespace Kora.Core.UnitTests.Voice;

public sealed class SpeechInputSelectionTests
{
    [Fact]
    public async Task KnownNativeTupleAndDefaultPlatformSeamsConferNoQualification()
    {
        var selection = SpeechInputProfileCatalogue.NativeWakeSelection;
        selection.Validate();
        selection.ProfileId.Should().Be(SpeechInputProfileCatalogue.NativeWakeProfile.Id);
        SpeechInputProfileCatalogue.UnavailableReason(selection).Should().Contain("isn't available").And.Contain("didn't switch");
        IHandsFreeAudioStage stage = new UnavailableStage();
        stage.SupportsProfile("Nova", selection).Should().BeFalse();
        stage.SupportsSpeechInterruption("Nova", selection).Should().BeFalse();
        var binding = new HandsFreeAudioBinding(1, new("mic", "Microphone"), "Nova", new(1, selection));
        await FluentActions.Awaiting(() => stage.OpenSpeechInterruptionAsync(binding, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => stage.PrepareProfileAsync("Nova", selection, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    private sealed class UnavailableStage : IHandsFreeAudioStage
    {
        public bool IsAvailable => false;
        public Task<IHandsFreeAudioSession> OpenAsync(HandsFreeAudioBinding binding, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Fixture capture unavailable.");
    }
    [Fact]
    public void CatalogueKeepsWindowsDefaultAndNeverEnablesTheOnDevicePlaceholder()
    {
        SpeechInputProfileCatalogue.Profiles.Select(profile => profile.Id).Should().Equal(
            SpeechInputProfileCatalogue.WindowsProfileId, SpeechInputProfileCatalogue.OnDeviceProfileId);
        SpeechInputSelection.Default.Identity.Should().Be(SpeechInputProfileIdentity.WindowsActivated);
        SpeechInputSelection.Default.Provider.Should().Be(SpeechInputProvider.WindowsSystemSpeech);
        SpeechInputProfileCatalogue.NativeWakeSelection.Identity.Should().Be(SpeechInputProfileIdentity.NativeWake);
        SpeechInputProfileCatalogue.NativeWakeSelection.Provider.Should().Be(SpeechInputProvider.WindowsSystemSpeech);
        SpeechInputProfileCatalogue.UnavailableReason(SpeechInputSelection.Default).Should().BeNull();
    }

    [Theory]
    [InlineData(SpeechInputResource.Cpu, SpeechInputResidency.CaptureLifetime)]
    [InlineData(SpeechInputResource.WindowsManaged, SpeechInputResidency.KeepLoaded)]
    [InlineData(SpeechInputResource.Gpu, SpeechInputResidency.CaptureLifetime)]
    public void OnDeviceIdentityNeverBorrowsWindowsAvailability(SpeechInputResource resource, SpeechInputResidency residency)
    {
        var selection = SpeechInputProfileCatalogue.OnDeviceSelection with { Resource = resource, Residency = residency };
        selection.Validate();
        selection.Identity.Should().Be(SpeechInputProfileIdentity.OnDeviceTranscription);
        selection.Provider.Should().Be(SpeechInputProvider.OnDevice);
        SpeechInputProfileCatalogue.UnavailableReason(selection).Should().Be(SpeechInputProfileCatalogue.OnDeviceUnavailableReason);
    }

    [Theory]
    [InlineData(SpeechInputResource.Cpu, SpeechInputResidency.CaptureLifetime)]
    [InlineData(SpeechInputResource.Gpu, SpeechInputResidency.KeepLoaded)]
    [InlineData(SpeechInputResource.WindowsManaged, SpeechInputResidency.KeepLoaded)]
    public void KnownUnsupportedPreferencesAreUnavailableWithoutFallback(SpeechInputResource resource, SpeechInputResidency residency)
    {
        var selection = SpeechInputSelection.Default with { Resource = resource, Residency = residency };
        selection.Validate();
        SpeechInputProfileCatalogue.UnavailableReason(selection).Should().Contain("Windows commands only work").And.Contain("Nothing else was selected");
    }

    [Theory]
    [InlineData("unknown", SpeechInputResource.WindowsManaged, SpeechInputResidency.CaptureLifetime)]
    [InlineData("windows-activated-v1", (SpeechInputResource)99, SpeechInputResidency.CaptureLifetime)]
    [InlineData("windows-activated-v1", SpeechInputResource.WindowsManaged, (SpeechInputResidency)99)]
    public void UnknownTupleCannotSelectAProvider(string profile, SpeechInputResource resource, SpeechInputResidency residency)
    {
        var selection = new SpeechInputSelection(profile, resource, residency);
        selection.Invoking(value => value.Validate()).Should().Throw<ArgumentOutOfRangeException>();
    }
}
