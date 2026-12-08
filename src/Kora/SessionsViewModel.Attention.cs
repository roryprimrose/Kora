using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

// Which sessions other than the open one need the user: a displayed question/approval or a finished reply.
internal sealed partial class SessionsViewModel
{
    private readonly Dictionary<HostId<SessionIdentity>, HashSet<SessionAttentionReason>> attention = [];
    private readonly Dictionary<HostId<SessionIdentity>, string> attentionNames = [];
    private int attentionRevision;

    public int AttentionRevision => attentionRevision;
    public int OtherSessionsNeedingAttention => attention.Keys.Count(session => session != selected?.Authority.SessionId);
    public bool HasOtherSessionsNeedingAttention => OtherSessionsNeedingAttention != 0;

    /// <summary>Whether any session, including the open one, has a displayed question or permission prompt waiting.</summary>
    public bool HasBlockingQuestion => attention.Values.Any(reasons => reasons.Contains(SessionAttentionReason.Question)
        || reasons.Contains(SessionAttentionReason.Approval));
    public string AttentionSummary => string.Join("; ", attention.Where(item => item.Key != selected?.Authority.SessionId)
        .Select(item => (Sessions.FirstOrDefault(entry => entry.Authority.SessionId == item.Key)?.Metadata?.Name.Value
            ?? attentionNames.GetValueOrDefault(item.Key) ?? "Another conversation") + ": " + string.Join(", ", item.Value.Order().Select(reason => reason switch
            {
                SessionAttentionReason.Question => "question waiting",
                SessionAttentionReason.Approval => "approval waiting",
                SessionAttentionReason.Reply => "answer ready",
                SessionAttentionReason.Failed => "request failed",
                SessionAttentionReason.Cancelled => "request cancelled",
                SessionAttentionReason.Unconfirmed => "outcome uncertain",
                _ => throw new InvalidOperationException("Unknown session attention reason."),
            }))));

    internal bool NeedsAttention(HostId<SessionIdentity> session) =>
        session != selected?.Authority.SessionId && attention.ContainsKey(session);

    internal Func<bool> CaptureQuestionSession(HostRequest request)
    {
        var target = Volatile.Read(ref selected);
        var epoch = Volatile.Read(ref selectionEpoch);
        var control = access.ControlRevision;
        return () => !closed && access.CanInspect && access.CanControl && control == access.ControlRevision
            && target is { Authority.IsActive: true } && target.Authority.SessionId == request.SessionId
            && ReferenceEquals(target, Volatile.Read(ref selected)) && epoch == Volatile.Read(ref selectionEpoch);
    }

    internal void MarkAttention(HostId<SessionIdentity> session, SessionAttentionReason reason)
    {
        if (closed) { return; }
        RememberAttentionSession(Sessions.FirstOrDefault(entry => entry.Authority.SessionId == session));
        if (!attention.TryGetValue(session, out var reasons)) { attention[session] = reasons = []; }
        if (reasons.Add(reason)) { NotifyAttention(); }
    }

    internal void RememberAttentionSession(SessionWorkspaceEntry? session)
    {
        if (session?.Metadata?.Name.Value is { } name) { attentionNames[session.Authority.SessionId] = name; }
    }

    internal void ClearAttention(HostId<SessionIdentity> session, SessionAttentionReason reason)
    {
        if (!attention.TryGetValue(session, out var reasons) || !reasons.Remove(reason)) { return; }
        if (reasons.Count == 0) { attention.Remove(session); }
        NotifyAttention();
    }

    /// <summary>Opens a session from the native chat list: its latest conversation page, permission level and model.</summary>
    public Task OpenAsync(SessionWorkspaceEntry entry) => OpenAsync(entry, ListReloadTrigger.Native);

    private async Task OpenAsync(SessionWorkspaceEntry entry, ListReloadTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await SelectAsync(entry, origin: trigger.Origin, activityLinks: trigger.Links);
        if (SelectedSessionRecord != entry) { return; }
        if (CanReadConversation) { await ReadConversationAsync(origin: trigger.Origin); }
        if (SelectedSessionRecord == entry && CanReadPermission) { await ReadPermissionAsync(trigger); }
        if (SelectedSessionRecord == entry) { await LoadChatModelAsync(trigger); }
        if (SelectedSessionRecord == entry)
        {
            ClearAttention(entry.Authority.SessionId, SessionAttentionReason.Reply);
            ClearAttention(entry.Authority.SessionId, SessionAttentionReason.Failed);
            ClearAttention(entry.Authority.SessionId, SessionAttentionReason.Cancelled);
            ClearAttention(entry.Authority.SessionId, SessionAttentionReason.Unconfirmed);
        }
    }

    public async Task OpenNextAttentionAsync()
    {
        var next = Sessions.FirstOrDefault(entry => NeedsAttention(entry.Authority.SessionId));
        if (next is not null) { await OpenAsync(next); return; }
        var outsidePage = attention.Keys.Where(NeedsAttention).Select(session => (HostId<SessionIdentity>?)session).FirstOrDefault();
        if (outsidePage is not { } target) { return; }
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        await SelectExactAsync(target, () => !closed && access.CanInspect && access.CanControl
            && control == access.ControlRevision && epoch == selectionEpoch, lifetime.Token);
        if (SelectedSessionRecord is { } exact && exact.Authority.SessionId == target) { await OpenAsync(exact); }
    }

    private void NotifyAttention()
    {
        attentionRevision++;
        OnPropertyChanged(nameof(AttentionRevision));
        OnPropertyChanged(nameof(OtherSessionsNeedingAttention));
        OnPropertyChanged(nameof(HasOtherSessionsNeedingAttention));
        OnPropertyChanged(nameof(HasBlockingQuestion));
        OnPropertyChanged(nameof(AttentionSummary));
    }
}
