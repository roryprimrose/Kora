namespace Kora.Core.Voice;

/// <summary>The physical kind of device that hosts a playback endpoint, as reported by the platform.</summary>
public enum AudioOutputKind
{
    /// <summary>Standalone or unidentified speakers.</summary>
    Speakers,
    /// <summary>Speakers built into the computer.</summary>
    BuiltIn,
    /// <summary>Headphones without a microphone.</summary>
    Headphones,
    /// <summary>A headset that also provides a microphone.</summary>
    Headset,
    /// <summary>Audio carried to a monitor or TV over HDMI or DisplayPort.</summary>
    Display,
}
