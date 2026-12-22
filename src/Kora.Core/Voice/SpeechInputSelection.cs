namespace Kora.Core.Voice;

public sealed record SpeechInputSelection(string ProfileId, SpeechInputResource Resource, SpeechInputResidency Residency)
{
    public SpeechInputProfileIdentity Identity => ProfileId switch
    {
        SpeechInputProfileCatalogue.WindowsProfileId => SpeechInputProfileIdentity.WindowsActivated,
        SpeechInputProfileCatalogue.NativeWakeProfileId => SpeechInputProfileIdentity.NativeWake,
        SpeechInputProfileCatalogue.OnDeviceProfileId => SpeechInputProfileIdentity.OnDeviceTranscription,
        _ => throw new ArgumentOutOfRangeException(null, "Choose a known speech-input profile."),
    };

    public SpeechInputProvider Provider => Identity == SpeechInputProfileIdentity.OnDeviceTranscription
        ? SpeechInputProvider.OnDevice : SpeechInputProvider.WindowsSystemSpeech;

    public static SpeechInputSelection Default { get; } =
        new(SpeechInputProfileCatalogue.WindowsProfileId, SpeechInputResource.WindowsManaged, SpeechInputResidency.CaptureLifetime);

    public void Validate()
    {
        _ = Identity;
        if (!Enum.IsDefined(Resource) || !Enum.IsDefined(Residency))
        {
            throw new ArgumentOutOfRangeException(null, "Choose an exact known speech-input profile, resource and residency tuple.");
        }
    }
}
