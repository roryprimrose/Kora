namespace Kora.Core.Voice;

/// <summary>The physical kind of device that hosts a capture endpoint, as reported by the platform.</summary>
public enum MicrophoneKind
{
    /// <summary>A standalone or unidentified microphone.</summary>
    Microphone,
    /// <summary>A microphone built into the computer.</summary>
    BuiltIn,
    /// <summary>A microphone on a headset that also provides headphone output.</summary>
    Headset,
    /// <summary>A microphone on a camera.</summary>
    Webcam,
}
