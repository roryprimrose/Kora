using Kora.Core.Authorization;
using Kora.Core.Communication;
using Kora.Core.Hosting;

namespace Kora.Application.Configuration;

public sealed class InCallFeedbackChoice
{
    internal InCallFeedbackChoice(InCallFeedbackMode mode, long revision, long callRevision,
        WorkSessionAuthorization session, RequestOrigin origin, Func<bool> eligible)
    {
        Mode = mode;
        Revision = revision;
        CallRevision = callRevision;
        Session = session;
        Origin = origin;
        Eligible = eligible;
    }

    public InCallFeedbackMode Mode { get; }
    public string Label => Presentation.SettingsText.CallFeedback(Mode);
    internal long Revision { get; }
    internal long CallRevision { get; }
    internal WorkSessionAuthorization Session { get; }
    internal RequestOrigin Origin { get; }
    internal Func<bool> Eligible { get; }

    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => Label;
}
