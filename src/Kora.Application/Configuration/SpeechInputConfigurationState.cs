using Kora.Core.Voice;

namespace Kora.Application.Configuration;

public sealed record SpeechInputConfigurationState(
    SpeechInputSelection? Saved, SpeechInputSelection? Desired, SpeechInputGeneration? Effective,
    long Revision, string? UnavailableReason, bool SavedStateKnown = true)
{
    public string Describe() => Describe(includeSource: true);

    internal string Describe(bool includeSource)
    {
        var effective = Effective?.Selection;
        var profile = effective is null ? null
            : effective.ProfileId is SpeechInputProfileCatalogue.NativeWakeProfileId ? SpeechInputProfileCatalogue.NativeWakeProfile.Name
            : SpeechInputProfileCatalogue.Profiles.Single(item => string.Equals(item.Id, effective.ProfileId, StringComparison.Ordinal)).Name;
        var lines = new List<string>
        {
            profile is null ? "Speech input is unavailable." : $"Using {profile}.",
        };
        if (!SavedStateKnown) { lines.Add("Your saved choice couldn't be read."); }
        else if (includeSource) { lines.Add(Saved is null ? "Using the default." : "Saved on this device."); }
        if (Desired is null) { lines.Add("The requested choice is unknown."); }
        else if (Desired != effective) { lines.Add("Your latest choice isn't in use."); }
        lines.Add(UnavailableReason ?? (effective?.ProfileId is SpeechInputProfileCatalogue.NativeWakeProfileId
            ? "I check the wake files, the assistant name and the microphone each time you speak. This doesn't turn on listening or dictation."
            : "I check the Windows recognizer and the microphone each time you speak. This doesn't turn on name activation or dictation."));
        return string.Join(Environment.NewLine, lines);
    }
}
