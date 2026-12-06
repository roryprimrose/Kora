namespace Kora.Application.Presentation;

/// <summary>One audio device in a Settings dropdown: a name line, a short plain-English detail line and an icon.</summary>
public interface IAudioDeviceChoice
{
    string Title { get; }
    string Detail { get; }
    AudioDeviceIcon Icon { get; }
    bool IsUnavailable { get; }

    /// <summary>The device's full name, shown as a tooltip when the title is shortened.</summary>
    string DeviceName { get; }
}
