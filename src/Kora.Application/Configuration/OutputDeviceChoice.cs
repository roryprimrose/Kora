using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.Configuration;

public sealed class OutputDeviceChoice : IAudioDeviceChoice
{
    internal OutputDeviceChoice(AudioOutputDevice device, AudioOutputDevice? systemDefault, long revision, Guid owner,
        WorkSessionAuthorization session, RequestOrigin origin, Func<bool> remainsAdmitted)
    {
        Device = device;
        Revision = revision;
        Owner = owner;
        Session = session;
        Origin = origin;
        RemainsAdmitted = remainsAdmitted;
        if (!device.IsSystemDefault)
        {
            Title = device.Name;
            Detail = AudioDevicePresentation.Describe(device);
            Icon = AudioDevicePresentation.Icon(device.Kind);
        }
        else if (systemDefault is { } current)
        {
            Title = AudioDevicePresentation.SystemDefaultTitle;
            Detail = AudioDevicePresentation.UsesDefault(current.Name);
            Icon = AudioDevicePresentation.Icon(current.Kind);
        }
        else
        {
            Title = AudioDevicePresentation.SystemDefaultTitle;
            Detail = "Windows has no default speaker";
            Icon = AudioDeviceIcon.Speaker;
            IsUnavailable = true;
        }
    }

    public AudioOutputDevice Device { get; }
    public string Id => Device.Id;
    public string Title { get; }
    public string Detail { get; }
    public AudioDeviceIcon Icon { get; }
    public bool IsUnavailable { get; }
    public string DeviceName => Device.IsSystemDefault ? Title : Device.Name;
    public long Revision { get; }
    internal Guid Owner { get; }
    internal WorkSessionAuthorization Session { get; }
    internal RequestOrigin Origin { get; }
    internal Func<bool> RemainsAdmitted { get; }

    /// <summary>Assistive technology reads the selected item's text, so it must be the visible text.</summary>
    public override string ToString() => AudioDevicePresentation.Spoken(this);
}
