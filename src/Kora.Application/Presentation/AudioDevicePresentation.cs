using Kora.Core.Voice;

namespace Kora.Application.Presentation;

/// <summary>
/// Owns how microphones and speakers are described in Settings, so both dropdowns use the same words and icons.
/// Endpoint IDs are never part of the presented text.
/// </summary>
public static class AudioDevicePresentation
{
    public const string SystemDefaultTitle = "System default";

    public static AudioDeviceIcon Icon(MicrophoneKind kind) => kind switch
    {
        MicrophoneKind.BuiltIn => AudioDeviceIcon.Computer,
        MicrophoneKind.Headset => AudioDeviceIcon.Headset,
        MicrophoneKind.Webcam => AudioDeviceIcon.Webcam,
        _ => AudioDeviceIcon.Microphone,
    };

    public static AudioDeviceIcon Icon(AudioOutputKind kind) => kind switch
    {
        AudioOutputKind.BuiltIn => AudioDeviceIcon.Computer,
        AudioOutputKind.Headphones => AudioDeviceIcon.Headphones,
        AudioOutputKind.Headset => AudioDeviceIcon.Headset,
        AudioOutputKind.Display => AudioDeviceIcon.Display,
        _ => AudioDeviceIcon.Speaker,
    };

    public static string Describe(MicrophoneDevice device) => WithConnection(device.Kind switch
    {
        MicrophoneKind.BuiltIn => "Built-in microphone",
        MicrophoneKind.Headset => "Headset",
        MicrophoneKind.Webcam => "Webcam",
        _ => "Microphone",
    }, device.Connection);

    public static string Describe(AudioOutputDevice device) => WithConnection(device.Kind switch
    {
        AudioOutputKind.BuiltIn => "Built-in speakers",
        AudioOutputKind.Headphones => "Headphones",
        AudioOutputKind.Headset => "Headset",
        AudioOutputKind.Display => "Monitor or TV audio",
        _ => "Speakers",
    }, device.Connection);

    /// <summary>The detail line for the entry that follows the Windows default device.</summary>
    public static string UsesDefault(string defaultName) => "Uses " + defaultName;

    /// <summary>Assistive technology reads the selected item's text, so it must be the visible text.</summary>
    public static string Spoken(IAudioDeviceChoice choice) => choice.Title + ", " + choice.Detail;

    private static string WithConnection(string kind, AudioDeviceConnection connection) => connection switch
    {
        AudioDeviceConnection.Usb => kind + " · USB",
        AudioDeviceConnection.Bluetooth => kind + " · Bluetooth",
        _ => kind,
    };
}
