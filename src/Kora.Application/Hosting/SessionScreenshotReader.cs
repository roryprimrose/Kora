using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

/// <summary>
/// Passive read model for retained session screenshots. Presenting a screenshot confers no capture, disclosure
/// or session authority; callers keep their own private-presentation and selected-session admission.
/// </summary>
public sealed class SessionScreenshotReader(ISessionScreenshotStore store)
{
    /// <summary>Screenshots for one exact session, grouped by the conversation turn that captured them.</summary>
    public async Task<SessionScreenshotIndex> ListAsync(HostId<SessionIdentity> session, CancellationToken cancellationToken)
    {
        session.Validate();
        var summaries = await store.ListAsync(session, cancellationToken).ConfigureAwait(false);
        if (summaries.Any(summary => summary is null || summary.Session != session))
        { throw new InvalidDataException("The retained screenshot inventory crosses its exact session."); }
        return new(session, summaries);
    }

    /// <summary>Exact revalidated content for one listed screenshot; a removed or changed screenshot is never substituted.</summary>
    public async Task<RetainedScreenshot> ReadAsync(RetainedScreenshotSummary summary, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var content = await store.ReadAsync(summary.Session, summary.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("This screenshot is no longer retained by its session.");
        if (content.Summary != summary)
        { throw new InvalidDataException("The retained screenshot no longer matches the listed capture."); }
        return content;
    }
}
