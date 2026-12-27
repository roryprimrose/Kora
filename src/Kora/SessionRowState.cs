namespace Kora;

/// <summary>The highest-priority reason for a conversation's leading icon.</summary>
internal enum SessionRowKind
{
    /// <summary>An approval needs a decision.</summary>
    Permission,
    /// <summary>A question needs input.</summary>
    Answer,
    /// <summary>Work needs intervention.</summary>
    Failure,
    /// <summary>A live turn owns this conversation.</summary>
    Working,
    /// <summary>Speech did not complete.</summary>
    Missed,
    /// <summary>A notice or scheduled result remains outstanding.</summary>
    Notification,
    /// <summary>New assistant output hasn't been shown.</summary>
    Unseen,
    /// <summary>No pending indicator.</summary>
    Quiet,
}

internal sealed record SessionRowState(SessionRowKind Kind, string Reason, bool HasUnseenOutput, string AccessibleName);
