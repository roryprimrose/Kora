using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private IReadOnlyList<SessionAttentionItem> attentionItems = [];
    private IReadOnlyDictionary<HostId<SessionIdentity>, HostId<RequestIdentity>> unseenOutputs =
        new Dictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>();
    private long visibilityRevision;
    private long visibilityControl;
    private long attentionControl;
    private long attentionRead;
    private bool digestPending;
    private bool attentionOnly;
    private SessionAttentionItem? selectedAttention;
    private string attentionText = string.Empty;
    private string digestText = string.Empty;

    private IReadOnlyList<SessionAttentionItem> CurrentAttention =>
        !closed && access.CanInspect && attentionControl == access.ControlRevision ? attentionItems : [];

    private static bool RequiresIntervention(HashSet<SessionAttentionReason> reasons) =>
        IsRequest(reasons) || reasons.Contains(SessionAttentionReason.Failed) || reasons.Contains(SessionAttentionReason.Unconfirmed);

    private IEnumerable<HostId<SessionIdentity>> AttentionSessions =>
        CurrentAttention.Select(item => item.Target.Authority.SessionId)
            .Concat(attention.Where(entry => RequiresIntervention(entry.Value)).Select(entry => entry.Key)).Distinct();

    public int AttentionSessionCount => !closed && access.CanInspect ? AttentionSessions.Count() : 0;
    public bool HasSessionAttention => AttentionSessionCount != 0;
    internal bool HasNewAttention => digestPending && CurrentAttention.Count != 0;
    public string AttentionSessionSummary => AttentionSessionCount switch
    {
        0 => "Sessions",
        1 => "Sessions: one conversation needs your attention",
        var count => $"Sessions: {count} conversations need your attention",
    };
    public bool AttentionOnly
    {
        get => attentionOnly;
        set
        {
            if (notifying || value == attentionOnly) { return; }
            attentionOnly = value;
            Notify(conversation: false);
        }
    }
    public string AttentionDigestText => HasSessionAttention ? digestText : string.Empty;
    private IReadOnlyList<SessionWorkspaceEntry> AttentionRows => [.. CurrentAttention.Select(item => item.Target)
        .Concat(FilteredSessions.Where(row => attention.TryGetValue(row.Authority.SessionId, out var reasons) && RequiresIntervention(reasons)))
        .DistinctBy(entry => entry.Authority.SessionId)];
    public IReadOnlyList<SessionAttentionItem> SelectedAttentionItems =>
        [.. CurrentAttention.Where(item => item.Target == selected && item.Kind != SessionAttentionKind.Question)];
    public bool HasSelectedAttention => SelectedAttentionItems.Count != 0;
    public SessionAttentionItem? SelectedAttention
    {
        get => selectedAttention is not null && SelectedAttentionItems.Contains(selectedAttention) ? selectedAttention : null;
        set
        {
            if (notifying || selectedAttention == value) { return; }
            selectedAttention = value;
            attentionText = string.Empty;
            NotifySelectedAttention();
        }
    }
    public string AttentionText => SelectedAttention is null ? string.Empty : attentionText;
    public bool CanListenAttention => CanRead && SelectedAttention?.Supports(SessionAttentionAction.Listen) == true;
    public bool CanReviewAttention => CanRead && SelectedAttention?.Supports(SessionAttentionAction.Review) == true;
    public bool CanDismissAttention => CanRead && SelectedAttention?.Supports(SessionAttentionAction.Dismiss) == true;

    internal SessionRowState ProjectSessionRow(SessionWorkspaceEntry entry)
    {
        if (closed || !access.CanInspect) { return new(SessionRowKind.Quiet, string.Empty, false, string.Empty); }
        var session = entry.Authority.SessionId;
        var unseen = visibilityControl == access.ControlRevision && unseenOutputs.ContainsKey(session);
        var reasons = attention.GetValueOrDefault(session);
        bool Has(SessionAttentionKind kind) =>
            CurrentAttention.Any(item => item.Target.Authority == entry.Authority && item.Kind == kind);
        SessionRowState Row(SessionRowKind kind, string reason) =>
            new(kind, reason, unseen, (entry.Metadata?.Name.Value ?? SessionName.Default)
                + (unseen ? ", Unseen output" : string.Empty) + (reason.Length == 0 ? string.Empty : ", " + reason));

        if (reasons?.Contains(SessionAttentionReason.Approval) == true
            || CurrentAttention.Any(item => item.Target.Authority == entry.Authority && item.RequiresPermission))
        { return Row(SessionRowKind.Permission, "Needs permission"); }
        if (reasons?.Contains(SessionAttentionReason.Question) == true || Has(SessionAttentionKind.Question))
        { return Row(SessionRowKind.Answer, "Needs an answer"); }
        if (Has(SessionAttentionKind.BlockedRun)) { return Row(SessionRowKind.Failure, "Couldn't run"); }
        if (reasons?.Contains(SessionAttentionReason.Unconfirmed) == true
            || selected?.Authority == entry.Authority && NeedsConversationWorkCheck)
        { return Row(SessionRowKind.Failure, "Check work"); }
        if (reasons?.Contains(SessionAttentionReason.Failed) == true) { return Row(SessionRowKind.Failure, "Request failed"); }
        if (conversation?.IsConversationWorking(entry) == true) { return Row(SessionRowKind.Working, "Working…"); }
        if (Has(SessionAttentionKind.MissedReply)) { return Row(SessionRowKind.Missed, "Missed reply"); }
        if (Has(SessionAttentionKind.Notice)) { return Row(SessionRowKind.Notification, "Notification"); }
        if (Has(SessionAttentionKind.ScheduledResult)) { return Row(SessionRowKind.Notification, "Scheduled result ready"); }
        return Row(unseen ? SessionRowKind.Unseen : SessionRowKind.Quiet, string.Empty);
    }

    private async Task RefreshAttentionAsync()
    {
        if (!service.SupportsAttention && !service.SupportsOutputVisibility) { return; }
        var control = access.ControlRevision;
        var read = ++attentionRead;
        var visibility = visibilityRevision;
        bool Current() => !closed && access.CanInspect && access.ControlRevision == control;
        var items = service.SupportsAttention ? await service.ReadAttentionAsync(Current, lifetime.Token) : attentionItems;
        if (read != attentionRead || !Current()) { return; }
        var unseen = service.SupportsOutputVisibility ? await service.ReadUnseenOutputsAsync(lifetime.Token) : unseenOutputs;
        if (read != attentionRead || !Current()) { return; }
        if (visibility != visibilityRevision) { RequestListReload(); }
        else if (visibilityControl != control || unseen.Count != unseenOutputs.Count
            || unseen.Any(pair => unseenOutputs.GetValueOrDefault(pair.Key) != pair.Value))
        {
            visibilityControl = control;
            unseenOutputs = unseen;
            NotifyOutputVisibility();
        }
        if (attentionControl != control || !attentionItems.SequenceEqual(items))
        {
            attentionControl = control;
            attentionItems = items;
            digestPending = items.Count != 0;
            digestText = string.Empty;
            if (SelectedAttention is null) { selectedAttention = null; attentionText = string.Empty; }
            if (refreshingWork)
            {
                NotifyAttention();
                if (attentionOnly) { OnPropertyChanged(nameof(Sessions)); }
            }

        }
    }

    private void NotifyOutputVisibility()
    {
        attentionRevision++;
        OnPropertyChanged(nameof(AttentionRevision));
    }

    internal Task HighlightAttentionAsync(Func<bool> foreground) => RunAsync(async () =>
    {
        await RefreshAttentionAsync();
        if (!foreground()) { return; }
        digestPending = false;
        if (service.TakeAttentionDigest(CurrentAttention) is not { } digest) { return; }
        digestText = digest.Text;
        OnPropertyChanged(nameof(AttentionDigestText));
        var source = attentionItems;
        if (completionVoiceHost is not null)
        {
            await completionVoiceHost.DeliverAttentionDigestAsync(digest,
                () => foreground() && ReferenceEquals(source, CurrentAttention), lifetime.Token);
        }
    }, passive: true, activitySession: selected?.Authority.SessionId);

    internal Task InspectAttentionAsync(SessionAttentionAction? action = null)
    {
        var item = SelectedAttention;
        var control = access.ControlRevision;
        var epoch = selectionEpoch;
        bool Current() => !closed && access.CanInspect && access.ControlRevision == control
            && epoch == selectionEpoch && item is not null && SelectedAttention == item;
        return RunAsync(async () =>
        {
            if (item is null || !Current()) { throw new InvalidOperationException("Choose a notification in Sessions."); }
            if (action is null)
            {
                var content = await service.ReadAttentionContentAsync(item, Current, lifetime.Token);
                if (Current()) { attentionText = content.Text; }
                return;
            }
            var outcome = await service.ActOnAttentionAsync(item, action.Value, RequestOrigin.LocalUi, Current, lifetime.Token);
            if (Current()) { status = outcome; }
            await RefreshAttentionAsync();
        }, activitySession: item?.Target.Authority.SessionId);
    }

    private void NotifySelectedAttention()
    {
        OnPropertyChanged(nameof(SelectedAttention));
        OnPropertyChanged(nameof(AttentionText));
        OnPropertyChanged(nameof(CanListenAttention));
        OnPropertyChanged(nameof(CanReviewAttention));
        OnPropertyChanged(nameof(CanDismissAttention));
    }
}
