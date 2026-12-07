using Kora.Application.Presentation;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

/// <summary>One microphone presented in the Settings input dropdown.</summary>
public sealed record MicrophoneChoice(MicrophoneDevice Device, string Title, string Detail, MicrophoneKind Kind, bool IsAvailable)
    : IAudioDeviceChoice
{
    public bool IsUnavailable => !IsAvailable;
    public AudioDeviceIcon Icon => AudioDevicePresentation.Icon(Kind);
    public string DeviceName => Device.IsSystemDefault ? Title : Device.Name;

    internal static MicrophoneChoice Create(MicrophoneDevice device, MicrophoneDevice? systemDefault, bool isAvailable)
    {
        if (device.IsSystemDefault)
        {
            return systemDefault is { } current
                ? new(device, AudioDevicePresentation.SystemDefaultTitle, AudioDevicePresentation.UsesDefault(current.Name), current.Kind, isAvailable)
                : new(device, AudioDevicePresentation.SystemDefaultTitle, "Windows has no default microphone. Choose a connected microphone in Settings > Speech & audio.", MicrophoneKind.Microphone, false);
        }

        return isAvailable
            ? new(device, device.Name, AudioDevicePresentation.Describe(device), device.Kind, true)
            : new(device, device.Name, "This microphone isn't connected or is disabled. Choose an available microphone in Settings > Speech & audio.", device.Kind, false);
    }

    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => AudioDevicePresentation.Spoken(this);
}
