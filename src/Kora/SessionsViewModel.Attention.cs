using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

// Which sessions other than the open one need the user: a displayed question/approval or a finished reply.
internal sealed partial class SessionsViewModel
{
    private readonly Dictionary<HostId<SessionIdentity>, HashSet<SessionAttentionReason>> attention = [];
    private readonly Dictionary<HostId<SessionIdentity>, string> attentionNames = [];
    private int attentionRevision;
    private long attentionChangeRevision;
    private readonly Dictionary<HostId<SessionIdentity>, long> attentionVersions = [];
    private sealed record AttentionTarget(HostId<SessionIdentity> Session, bool Request, long Revision);
    private AttentionTarget[] attentionTargets = [];
    private Func<HostId<SessionIdentity>, Func<bool>?>? capturePendingRequest;

    internal void BindPendingRequestCapture(Func<HostId<SessionIdentity>, Func<bool>?> capture) =>
        capturePendingRequest = capture;

    public int AttentionRevision => attentionRevision;
    public int OtherSessionsNeedingAttention => attention.Keys.Count(session => session != selected?.Authority.SessionId);
    public bool HasOtherSessionsNeedingAttention => OtherSessionsNeedingAttention != 0;

    /// <summary>Whether any session, including the open one, has a displayed question or permission prompt waiting.</summary>
    public bool HasBlockingQuestion => attention.Values.Any(reasons => reasons.Contains(SessionAttentionReason.Question)
        || reasons.Contains(SessionAttentionReason.Approval));
    public string AttentionSummary => string.Join("; ", attention.Where(item => item.Key != selected?.Authority.SessionId)
        .OrderByDescending(item => IsRequest(item.Value))
        .Select(item => (Sessions.FirstOrDefault(entry => entry.Authority.SessionId == item.Key)?.Metadata?.Name.Value
            ?? attentionNames.GetValueOrDefault(item.Key) ?? "Another conversation") + ": " + string.Join(", ", item.Value.Order().Select(reason => reason switch
            {
                SessionAttentionReason.Question => "question waiting",
                SessionAttentionReason.Approval => "permission needed",
                SessionAttentionReason.Reply => "answer ready",
                SessionAttentionReason.Failed => "request failed",
                SessionAttentionReason.Cancelled => "request cancelled",
                SessionAttentionReason.Unconfirmed => "outcome uncertain",
                _ => throw new InvalidOperationException("Unknown session attention reason."),
            }))));

    internal bool NeedsAttention(HostId<SessionIdentity> session) =>
        !closed && access.CanInspect && (AttentionSessions.Contains(session)
            || session != selected?.Authority.SessionId && attention.ContainsKey(session));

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
        if (reasons.Add(reason))
        {
            if (reason is SessionAttentionReason.Question or SessionAttentionReason.Approval
                || !attentionVersions.ContainsKey(session))
            { attentionVersions[session] = ++attentionChangeRevision; }
            NotifyAttention();
        }
    }

    internal void RememberAttentionSession(SessionWorkspaceEntry? session)
    {
        if (session?.Metadata?.Name.Value is { } name) { attentionNames[session.Authority.SessionId] = name; }
    }

    internal void ClearAttention(HostId<SessionIdentity> session, SessionAttentionReason reason)
    {
        if (!attention.TryGetValue(session, out var reasons) || !reasons.Remove(reason)) { return; }
        if (reasons.Count == 0) { attention.Remove(session); }
        if (reason is SessionAttentionReason.Question or SessionAttentionReason.Approval || reasons.Count == 0)
        { attentionVersions[session] = ++attentionChangeRevision; }
        NotifyAttention();
    }

    /// <summary>Opens a session from the native chat list: its latest conversation page, permission level and model.</summary>
    public Task OpenAsync(SessionWorkspaceEntry entry) => OpenAsync(entry, ListReloadTrigger.Native);

    private async Task OpenAsync(SessionWorkspaceEntry entry, ListReloadTrigger trigger, Func<bool>? admitted = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await SelectAsync(entry, admitted, origin: trigger.Origin, activityLinks: trigger.Links);
        if (SelectedSessionRecord != entry || admitted?.Invoke() == false) { return; }
        if (CanReadConversation) { await ReadConversationAsync(origin: trigger.Origin); }
        if (SelectedSessionRecord?.Authority == entry.Authority && admitted?.Invoke() != false && CanReadPermission) { await ReadPermissionAsync(trigger); }
        if (SelectedSessionRecord?.Authority == entry.Authority && admitted?.Invoke() != false)
        {
            ClearAttention(entry.Authority.SessionId, SessionAttentionReason.Reply);
            ClearAttention(entry.Authority.SessionId, SessionAttentionReason.Failed);
            ClearAttention(entry.Authority.SessionId, SessionAttentionReason.Cancelled);
            ClearAttention(entry.Authority.SessionId, SessionAttentionReason.Unconfirmed);
        }
    }

    private static bool IsRequest(HashSet<SessionAttentionReason> reasons) =>
        reasons.Contains(SessionAttentionReason.Question) || reasons.Contains(SessionAttentionReason.Approval);

    public async Task OpenNextAttentionAsync()
    {
        await CaptureAttentionNavigation(static () => true, RequestOrigin.LocalUi, requestsOnly: false)();
    }

    internal Func<Task<bool>> CapturePendingRequestNavigation(Func<bool> admitted, RequestOrigin origin) =>
        CaptureAttentionNavigation(admitted, origin, requestsOnly: true);

    private Func<Task<bool>> CaptureAttentionNavigation(Func<bool> admitted, RequestOrigin origin, bool requestsOnly)
    {
        var source = Volatile.Read(ref selected)?.Authority.SessionId;
        var target = Volatile.Read(ref attentionTargets)
            .Where(item => item.Session != source && (!requestsOnly || item.Request))
            .OrderByDescending(item => item.Request).FirstOrDefault();
        var request = target is { Request: true } ? capturePendingRequest?.Invoke(target.Session) : null;
        var epoch = Volatile.Read(ref selectionEpoch);
        var control = access.ControlRevision;
        var trigger = ListReloadTrigger.Capture(origin);
        bool Current() => target is not null && !closed && access.CanInspect && access.CanControl
            && control == access.ControlRevision && admitted()
            && Volatile.Read(ref attentionTargets).Contains(target)
            && (!target.Request || request?.Invoke() == true);
        return async () =>
        {
            if (target is null || epoch != Volatile.Read(ref selectionEpoch) || !Current())
            {
                ReportNavigationStatus("That request is no longer available. Choose a conversation in Sessions to check its current requests.");
                return false;
            }
            var exact = target.Session;
            var entry = Sessions.FirstOrDefault(row => row.Authority.SessionId == exact);
            if (entry is null)
            {
                await SelectExactAsync(exact, Current, lifetime.Token);
                entry = SelectedSessionRecord;
            }
            if (!Current() || entry?.Authority.SessionId != exact)
            {
                if (!closed && access.CanInspect)
                { ReportNavigationStatus("That request changed while opening. Check its conversation in Sessions before answering or granting permission."); }
                return false;
            }
            await OpenAsync(entry, trigger, Current);
            var opened = Current() && SelectedSessionRecord?.Authority.SessionId == exact;
            if (!opened && !closed && access.CanInspect)
            { ReportNavigationStatus("That request changed while opening. Check its conversation in Sessions before answering or granting permission."); }
            return opened;
        };
    }

    private void NotifyAttention()
    {
        Volatile.Write(ref attentionTargets, attention.Select(item => new AttentionTarget(
            item.Key, IsRequest(item.Value), attentionVersions.GetValueOrDefault(item.Key))).ToArray());
        attentionRevision++;
        OnPropertyChanged(nameof(AttentionRevision));
        OnPropertyChanged(nameof(OtherSessionsNeedingAttention));
        OnPropertyChanged(nameof(HasOtherSessionsNeedingAttention));
        OnPropertyChanged(nameof(HasBlockingQuestion));
        OnPropertyChanged(nameof(AttentionSummary));
        OnPropertyChanged(nameof(AttentionSessionCount));
        OnPropertyChanged(nameof(HasSessionAttention));
        OnPropertyChanged(nameof(AttentionSessionSummary));
        OnPropertyChanged(nameof(AttentionOnly));
        OnPropertyChanged(nameof(AttentionDigestText));
        OnPropertyChanged(nameof(SelectedAttentionItems));
        OnPropertyChanged(nameof(HasSelectedAttention));
        NotifySelectedAttention();
    }
}
