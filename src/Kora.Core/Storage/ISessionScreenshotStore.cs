using Kora.Core.Hosting;
using Kora.Core.Screen;

namespace Kora.Core.Storage;

/// <summary>
/// Session-bound screenshot retention. Screenshots share their session's lifetime and are removed with it;
/// retention confers no capture or disclosure authority.
/// </summary>
public interface ISessionScreenshotStore
{
    /// <summary>Atomically retains every image for the exact Active request, in order, or none.</summary>
    Task<IReadOnlyList<RetainedScreenshotSummary>> RetainAsync(HostRequest request, IReadOnlyList<CapturedScreenImage> images,
        DateTimeOffset capturedAt, CancellationToken cancellationToken);

    /// <summary>Screenshots for one session in capture order.</summary>
    Task<IReadOnlyList<RetainedScreenshotSummary>> ListAsync(HostId<SessionIdentity> session, CancellationToken cancellationToken);

    /// <summary>Exact content, or null when absent. Corrupt or digest-mismatched rows throw <see cref="InvalidDataException"/>.</summary>
    Task<RetainedScreenshot?> ReadAsync(HostId<SessionIdentity> session, Guid id, CancellationToken cancellationToken);
}
