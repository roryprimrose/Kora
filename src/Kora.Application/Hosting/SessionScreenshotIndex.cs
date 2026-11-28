using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

/// <summary>One session's retained screenshots in capture order, associated with the turn (request) that captured them.</summary>
public sealed class SessionScreenshotIndex
{
    private readonly Dictionary<HostId<RequestIdentity>, IReadOnlyList<RetainedScreenshotSummary>> byRequest;

    internal SessionScreenshotIndex(HostId<SessionIdentity> session, IReadOnlyList<RetainedScreenshotSummary> screenshots)
    {
        Session = session;
        Screenshots = [.. screenshots];
        byRequest = Screenshots.GroupBy(summary => summary.Request)
            .ToDictionary(group => group.Key, IReadOnlyList<RetainedScreenshotSummary> (group) => [.. group]);
    }

    public HostId<SessionIdentity> Session { get; }
    public IReadOnlyList<RetainedScreenshotSummary> Screenshots { get; }

    public IReadOnlyList<RetainedScreenshotSummary> ForRequest(HostId<RequestIdentity> request) =>
        byRequest.TryGetValue(request, out var screenshots) ? screenshots : [];
}
