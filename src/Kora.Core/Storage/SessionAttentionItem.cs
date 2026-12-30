namespace Kora.Core.Storage;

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
