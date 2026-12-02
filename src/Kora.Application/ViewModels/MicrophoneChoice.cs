using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

/// <summary>One microphone presented in the Settings input dropdown.</summary>
public sealed record MicrophoneChoice(MicrophoneDevice Device, string Title, string Detail, MicrophoneKind Kind, bool IsAvailable)
{
    public bool IsUnavailable => !IsAvailable;

    internal static MicrophoneChoice Create(MicrophoneDevice device, MicrophoneDevice? systemDefault, bool isAvailable)
    {
        if (device.IsSystemDefault)
        {
            return systemDefault is { } current
                ? new(device, "System default", "Uses " + current.Name, current.Kind, isAvailable)
                : new(device, "System default", "Windows has no default microphone", MicrophoneKind.Microphone, false);
        }

        return isAvailable
            ? new(device, device.Name, Describe(device), device.Kind, true)
            : new(device, device.Name, "Unavailable · not connected or disabled", device.Kind, false);
    }

    private static string Describe(MicrophoneDevice device)
    {
        var kind = device.Kind switch
        {
            MicrophoneKind.BuiltIn => "Built-in microphone",
            MicrophoneKind.Headset => "Headset",
            MicrophoneKind.Webcam => "Webcam",
            _ => "Microphone",
        };
        return device.Connection switch
        {
            MicrophoneConnection.Usb => kind + " · USB",
            MicrophoneConnection.Bluetooth => kind + " · Bluetooth",
            _ => kind,
        };
    }

    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => Title + ", " + Detail;
}
