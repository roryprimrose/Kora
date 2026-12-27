using Kora.Core.Conversation;
using Kora.Core.Hosting;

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

/// <summary>Explicit choices on an exact current item.</summary>
public enum SessionAttentionAction
{
    /// <summary>Read once without acknowledging.</summary>
    Listen,
    /// <summary>Mark a retained answer reviewed.</summary>
    Review,
    /// <summary>Dismiss only this notice.</summary>
    Dismiss,
    /// <summary>Hide the notice for fifteen minutes.</summary>
    Snooze,
}

/// <summary>Playback is not evidence of receipt.</summary>
public enum ReplyDelivery
{
    /// <summary>Speech was not requested.</summary>
    NotRequested,
    /// <summary>The requested output could not start.</summary>
    Suppressed,
    /// <summary>The host stopped playback.</summary>
    Interrupted,
    /// <summary>The host cannot confirm completion.</summary>
    Uncertain,
    /// <summary>The provider completed playback.</summary>
    Played,
}

public sealed record SessionAttentionItem(SessionWorkspaceEntry Target, Guid ItemId, long Revision,
    SessionAttentionKind Kind, long PresentationRevision = 0, long ReviewRevision = 0)
{
    public bool RequiresPermission { get; init; }
    public string Summary => Kind switch
    {
        SessionAttentionKind.Question when RequiresPermission => "Needs permission",
        SessionAttentionKind.Question => "Needs an answer",
        SessionAttentionKind.ScheduledResult => "Scheduled result ready",
        SessionAttentionKind.BlockedRun => "Scheduled work didn't finish",
        SessionAttentionKind.Notice => "Notification",
        SessionAttentionKind.MissedReply => "Reply may not have played",
        _ => throw new InvalidDataException("Unknown conversation attention reason."),
    };

    public bool Supports(SessionAttentionAction action) => action switch
    {
        SessionAttentionAction.Listen => Kind is SessionAttentionKind.MissedReply or SessionAttentionKind.ScheduledResult
            or SessionAttentionKind.Notice or SessionAttentionKind.BlockedRun,
        SessionAttentionAction.Review => Kind is SessionAttentionKind.MissedReply or SessionAttentionKind.ScheduledResult,
        SessionAttentionAction.Dismiss or SessionAttentionAction.Snooze =>
            Kind is SessionAttentionKind.Notice or SessionAttentionKind.BlockedRun,
        _ => false,
    };
}

public sealed record SessionAttentionContent(HostRequest Request, string Text, ConversationMessage? Blocked = null);

/// <summary>Session-owned presentation metadata, not a queue or a source of task authority.</summary>
public interface ISessionAttentionStore
{
    /// <summary>Project current waits and retained items without renewing activity.</summary>
    ValueTask<IReadOnlyList<SessionAttentionItem>> ReadAttentionAsync(CancellationToken token);
    /// <summary>Resolve a non-question against its original session and revision.</summary>
    ValueTask<SessionAttentionContent> ReadAttentionContentAsync(SessionAttentionItem item, CancellationToken token);
    /// <summary>Record the first notice from this live model execution.</summary>
    ValueTask<bool> RecordNoticeAsync(Dependencies.ModelTurnProvenance execution, HostRevision generation,
        string message, Func<bool> admitted, CancellationToken token);
    /// <summary>Record automatic output separately from task completion.</summary>
    ValueTask RecordDeliveryAsync(ConversationMessage message, ReplyDelivery delivery, CancellationToken token);
    /// <summary>Change only presentation of a current notice or blocked run.</summary>
    ValueTask<bool> ChangeAttentionAsync(HostRequest control, SessionAttentionItem item, SessionAttentionAction action,
        Func<bool> admitted, CancellationToken token);
}
