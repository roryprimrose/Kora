namespace Kora.Core.Storage;

/// <summary>The reason a session needs attention, independent of task success.</summary>
public enum SessionAttentionKind
{
    /// <summary>A live host wait, never a saved answer or approval.</summary>
    Question,
    /// <summary>A retained result from a scheduled turn.</summary>
    ScheduledResult,
    /// <summary>A scheduled turn ended without an answer.</summary>
    BlockedRun,
    /// <summary>A nonblocking notification.</summary>
    Notice,
    /// <summary>Expected speech did not complete.</summary>
    MissedReply,
}
