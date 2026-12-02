namespace Kora.Core.Voice;

public static class SpeechInputProfileCatalogue
{
    public const string WindowsProfileId = "windows-activated-v1";
    public const string NativeWakeProfileId = "pocketsphinx-5-1-1-en-us-cpu-v1";
    public const string WakeName = "Kora";
    public static SpeechInputSelection NativeWakeSelection { get; } =
        new(NativeWakeProfileId, SpeechInputResource.Cpu, SpeechInputResidency.CaptureLifetime);
    public static SpeechInputProfile NativeWakeProfile { get; } =
        new(NativeWakeProfileId, "Local name wake and Windows activated commands", "PocketSphinx 5.1.1 / System.Speech", "English");
    public static IReadOnlyList<SpeechInputProfile> Profiles { get; } = Array.AsReadOnly<SpeechInputProfile>(
        [new(WindowsProfileId, "Windows activated commands", "System.Speech", "Installed English recognizer")]);

    public static string? UnavailableReason(SpeechInputSelection selection)
    {
        selection.Validate();
        if (selection.ProfileId is NativeWakeProfileId)
        {
            return "The local name wake profile isn't available. Kora didn't switch to another name or to Windows commands.";
        }
        return selection.Resource != SpeechInputResource.WindowsManaged || selection.Residency != SpeechInputResidency.CaptureLifetime
            ? "Windows commands only work when Windows manages resources and the recognizer unloads after each capture. Nothing else was selected; choose those options or type instead."
            : null;
    }
}
