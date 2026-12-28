using Kora.Core.Hosting;
using Kora.Core.Tools;

namespace Kora.Core.Storage;

/// <summary>One message's presentation state. A notice and a failed run have independent dispositions.</summary>
public sealed record ConversationPresentation(HostId<RequestIdentity> RequestId,
    HostId<SessionIdentity> SessionId, long Revision = 0, string? Notice = null,
    ReplyDelivery Delivery = ReplyDelivery.NotRequested, bool NoticeDismissed = false,
    DateTimeOffset? NoticeUntil = null, bool FailureDismissed = false, DateTimeOffset? FailureUntil = null)
{
    public void Validate()
    {
        RequestId.Validate();
        SessionId.Validate();
        if (Revision <= 0 || !Enum.IsDefined(Delivery)
            || (Notice is null ? NoticeDismissed || NoticeUntil is not null : !NotifyUserTool.IsValid(Notice))
            || NoticeDismissed && NoticeUntil is not null || FailureDismissed && FailureUntil is not null
            || NoticeUntil?.Offset.Ticks is not (null or 0) || FailureUntil?.Offset.Ticks is not (null or 0))
        { throw new InvalidDataException("Invalid conversation presentation state."); }
    }

    public IEnumerable<SessionAttentionItem> Project(SessionWorkspaceEntry target, long messageRevision,
        bool scheduled, bool terminal, bool answered, bool reviewed, long reviewRevision, DateTimeOffset now)
    {
        if (target.Authority.SessionId != SessionId)
        { throw new InvalidDataException("The presentation belongs to another session."); }
        SessionAttentionItem Item(SessionAttentionKind kind) =>
            new(target, RequestId.Value, messageRevision, kind, Revision, reviewRevision);
        if (Notice is not null && !NoticeDismissed && !(NoticeUntil > now))
        { yield return Item(SessionAttentionKind.Notice); }
        if (scheduled && terminal && !answered && !FailureDismissed && !(FailureUntil > now))
        { yield return Item(SessionAttentionKind.BlockedRun); }
        if (!answered || reviewed) { yield break; }
        if (scheduled) { yield return Item(SessionAttentionKind.ScheduledResult); }
        else if (Delivery is ReplyDelivery.Suppressed or ReplyDelivery.Interrupted or ReplyDelivery.Uncertain)
        { yield return Item(SessionAttentionKind.MissedReply); }
    }

    public ConversationPresentation Change(SessionAttentionItem item, SessionAttentionAction action, DateTimeOffset now)
    {
        if (item.ItemId != RequestId.Value || item.Target.Authority.SessionId != SessionId
            || item.PresentationRevision != Revision || !item.Supports(action)
            || action is not (SessionAttentionAction.Dismiss or SessionAttentionAction.Snooze))
        { throw new InvalidOperationException("The notification changed. Select it again in Sessions."); }
        var dismiss = action == SessionAttentionAction.Dismiss;
        DateTimeOffset? until = dismiss ? null : now.AddMinutes(15);
        var next = checked(Revision + 1);
        return item.Kind == SessionAttentionKind.Notice
            ? this with { Revision = next, NoticeDismissed = dismiss, NoticeUntil = until }
            : this with { Revision = next, FailureDismissed = dismiss, FailureUntil = until };
    }
}
