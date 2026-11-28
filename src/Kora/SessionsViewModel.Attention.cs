using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

// Which sessions other than the open one need the user: a displayed question/approval or a finished reply.
internal sealed partial class SessionsViewModel
{
    private readonly Dictionary<HostId<SessionIdentity>, HashSet<SessionAttentionReason>> attention = [];
    private int attentionRevision;

    public int AttentionRevision => attentionRevision;
    public int OtherSessionsNeedingAttention => attention.Keys.Count(session => session != selected?.Authority.SessionId);
    public bool HasOtherSessionsNeedingAttention => OtherSessionsNeedingAttention != 0;

    /// <summary>Whether any session, including the open one, has a displayed question or permission prompt waiting.</summary>
    public bool HasBlockingQuestion => attention.Values.Any(reasons => reasons.Contains(SessionAttentionReason.Question));
    public string AttentionSummary => OtherSessionsNeedingAttention switch
    {
        0 => string.Empty,
        1 => "1 other session needs you",
        var count => count.ToString(System.Globalization.CultureInfo.CurrentCulture) + " other sessions need you",
    };

    internal bool NeedsAttention(HostId<SessionIdentity> session) =>
        session != selected?.Authority.SessionId && attention.ContainsKey(session);

    internal void MarkAttention(HostId<SessionIdentity> session, SessionAttentionReason reason)
    {
        if (closed) { return; }
        if (!attention.TryGetValue(session, out var reasons)) { attention[session] = reasons = []; }
        if (reasons.Add(reason)) { NotifyAttention(); }
    }

    internal void ClearAttention(HostId<SessionIdentity> session, SessionAttentionReason reason)
    {
        if (!attention.TryGetValue(session, out var reasons) || !reasons.Remove(reason)) { return; }
        if (reasons.Count == 0) { attention.Remove(session); }
        NotifyAttention();
    }

    /// <summary>Opens a session from the native chat list: its latest conversation page, permission level and model.</summary>
    public async Task OpenAsync(SessionWorkspaceEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await SelectAsync(entry);
        if (SelectedSessionRecord != entry) { return; }
        ClearAttention(entry.Authority.SessionId, SessionAttentionReason.Reply);
        if (CanReadConversation) { await ReadConversationAsync(); }
        if (SelectedSessionRecord == entry && CanReadPermission) { await ReadPermissionAsync(); }
        if (SelectedSessionRecord == entry) { await LoadChatModelAsync(); }
    }

    public Task OpenNextAttentionAsync()
    {
        var next = Sessions.FirstOrDefault(entry => NeedsAttention(entry.Authority.SessionId));
        return next is null ? Task.CompletedTask : OpenAsync(next);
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
