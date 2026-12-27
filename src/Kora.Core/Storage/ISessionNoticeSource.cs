using Kora.Core.Hosting;

namespace Kora.Core.Storage;

/// <summary>A single live recording, not an item reconstructed by listing or opening a session.</summary>
public sealed record FreshSessionNotice(HostRequest Request, HostRevision Generation, DateTimeOffset RecordedAt,
    string Text);

/// <summary>Only the authoritative conversation store can publish and validate a new recording.</summary>
public interface ISessionNoticeSource
{
    /// <summary>Raised after the first successful commit only. A subscriber must not wait for playback.</summary>
    event Action<FreshSessionNotice>? NoticeRecorded;

    /// <summary>Start synthesis or playback under the source lease, never after a snooze, dismissal or disposition.</summary>
    Task StartNoticeSpeechAsync(FreshSessionNotice notice, Func<bool> admitted, Action start, CancellationToken token);
}
