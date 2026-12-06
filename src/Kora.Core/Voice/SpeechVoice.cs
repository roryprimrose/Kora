namespace Kora.Core.Voice;

public sealed record SpeechVoice(
    string Id,
    string Name,
    string Culture,
    SpeechVoiceGender Gender)
{
    public string ProviderId { get; init; } = SpeechProviderIds.Windows;

    public string ConfigurationId => $"{ProviderId} / {Id}";

    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => Name;
}