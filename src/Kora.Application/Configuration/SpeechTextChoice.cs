using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.Configuration;

public sealed class SpeechTextChoice
{
    internal SpeechTextChoice(SpeechTextMode? mode, long revision, Guid owner,
        WorkSessionAuthorization session, RequestOrigin origin, Func<bool> eligible, SpeechCaptionValue? captionValue = null)
    {
        Mode = mode;
        Revision = revision;
        Owner = owner;
        Session = session;
        Origin = origin;
        Eligible = eligible;
        CaptionValue = captionValue;
    }
    public SpeechTextMode? Mode { get; }
    public SpeechCaptionValue? CaptionValue { get; }
    public string Label => CaptionValue is SpeechCaptionValue.Placement placement
        ? Presentation.SettingsText.CaptionPlacement(placement.Value)
        : CaptionValue is SpeechCaptionValue.WordEmphasis emphasis ? emphasis.Enabled ? "On" : "Off"
        : CaptionValue is { } value ? value.Label : Mode switch
    {
        SpeechTextMode.Off => "Off",
        SpeechTextMode.CurrentUtterance => "Show spoken words",
        SpeechTextMode.CurrentSentence => "Current sentence (unavailable in this build)",
        _ => throw new InvalidOperationException("A caption mode or option is required."),
    };
    internal long Revision { get; }
    internal Guid Owner { get; }
    internal WorkSessionAuthorization Session { get; }
    internal RequestOrigin Origin { get; }
    internal Func<bool> Eligible { get; }

    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => Label;
}
