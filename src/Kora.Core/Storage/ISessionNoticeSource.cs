namespace Kora.Core.Storage;

/// <summary>Only the authoritative conversation store can publish and validate a new recording.</summary>
public interface ISessionNoticeSource
{
    /// <summary>Raised after the first successful commit only. A subscriber must not wait for playback.</summary>
    event Action<FreshSessionNotice>? NoticeRecorded;

    /// <summary>Start synthesis or playback under the source lease, never after a snooze, dismissal or disposition.</summary>
    Task StartNoticeSpeechAsync(FreshSessionNotice notice, Func<bool> admitted, Action start, CancellationToken token);
}
