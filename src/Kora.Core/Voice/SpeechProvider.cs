namespace Kora.Core.Voice;

public sealed record SpeechProvider(
    string Id,
    string Name,
    string Description,
    bool IsInstalled,
    bool IsBuiltIn,
    long? DownloadSizeBytes,
    string? DefaultVoiceId)
{
    public SpeechRateSupport RateSupport { get; init; } = SpeechRateSupport.Unsupported;

    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => Name;
}
