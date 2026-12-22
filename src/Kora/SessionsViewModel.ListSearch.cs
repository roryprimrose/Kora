using System.Globalization;
using System.Diagnostics;

using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private string listQuery = string.Empty;
    private SessionListSearchKind listSearchKind;
    private SessionNameAvailability listNameAvailability;
    private SessionListSearchPage? listSearch;
    private CancellationTokenSource? listSearchCancellation;
    private bool listSearchMode;
    private bool listSearching;
    private long listSearchEpoch;
    private RequestOrigin? listSearchOrigin;
    private ListReloadTrigger? listSearchRecoveryTrigger;

    public IReadOnlyList<SessionListSearchKind> ListSearchKinds { get; } = Enum.GetValues<SessionListSearchKind>();
    public IReadOnlyList<SessionNameAvailability> ListNameAvailabilities { get; } = Enum.GetValues<SessionNameAvailability>();
    public bool BrowseSessionNames => listSearchKind == SessionListSearchKind.Browse;
    public SessionNameAvailability ListNameAvailability
    {
        get => listNameAvailability;
        set
        {
            if (!CanEditListSearch || !Enum.IsDefined(value)) { return; }
            InvalidateListSearch();
            listNameAvailability = value;
            status = ListQueryHint;
            Notify();
        }
    }
    public string ListQuery
    {
        get => listQuery;
        set
        {
            if (!CanEditListSearch) { return; }
            InvalidateListSearch();
            listQuery = value;
            status = ListQueryHint;
            Notify();
        }
    }

    public SessionListSearchKind ListSearchKind
    {
        get => listSearchKind;
        set
        {
            if (!CanEditListSearch || !Enum.IsDefined(value)) { return; }
            InvalidateListSearch();
            listSearchKind = value;
            if (!BrowseSessionNames && sidebarSessionList) { listNameAvailability = SessionNameAvailability.Any; }
            status = ListQueryHint;
            Notify();
        }
    }

    public bool CanEditListSearch => !closed && access.CanInspect && (!busy || listSearching);
    public bool CanSearchList => CanRead && !refreshingWork
        && IsListQueryValid;
    public bool CanNextListSearch => CanSearchList && sessions is not null && listSearch?.Next is not null;
    public bool CanCancelListSearch => !closed && listSearchCancellation is not null;

    private bool IsListQueryValid => SessionListSearch.IsValid(listSearchKind, EffectiveSessionFilter, listQuery,
        nameAvailability: listNameAvailability);

    private string ListQueryHint => IsListQueryValid
        ? string.Empty
        : $"{AssistantNameDisplay.Current.Name} can't search for that. Enter a session name on one line (up to 120 characters) without spaces at the start or end. "
            + "To browse all sessions, leave the search box empty. To find a session by its ID, paste the full ID.";

    public void CancelListSearch()
    {
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), viewer.SessionId, viewer.TaskId, RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Request);
        CancelListSearch(ListReloadTrigger.Capture(RequestOrigin.LocalUi));
        activity.Complete(HostOperationOutcome.Completed);
    }

    private void CancelListSearch(ListReloadTrigger trigger)
    {
        if (listSearchCancellation is null) { return; }
        listSearchRecoveryTrigger = trigger;
        listSearchCancellation.Cancel();
    }

    public void ClearListSearch()
    {
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), viewer.SessionId, viewer.TaskId, RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Request);
        ClearListSearch(ListReloadTrigger.Capture(RequestOrigin.LocalUi));
        activity.Complete(HostOperationOutcome.Completed);
    }

    private void ClearListSearch(ListReloadTrigger trigger)
    {
        if (!CanEditListSearch) { return; }
        if (listSearchCancellation is not null) { listSearchRecoveryTrigger = trigger; }
        InvalidateListSearch();
        listQuery = string.Empty;
        listNameAvailability = SessionNameAvailability.Any;
        listSearchMode = false;
        status = string.Empty;
        Notify();
    }

    public Task SearchListAsync(bool next = false) => SearchListAsync(next, RequestOrigin.LocalUi, null);

    private async Task SearchListAsync(bool next, RequestOrigin origin, IEnumerable<ActivityLink>? links,
        Func<bool>? admitted = null)
    {
        if (!CanRead || refreshingWork) { return; }
        listSearching = true;
        listSearchOrigin = origin;
        listSearchRecoveryTrigger = null;
        try
        {
            await RunAsync(() => ReadListSearchAsync(next, admitted), origin: origin, activityLinks: links,
                recoveryTrigger: () => listSearchRecoveryTrigger);
        }
        finally
        {
            listSearchOrigin = null;
            listSearchRecoveryTrigger = null;
            listSearching = false;
            NotifyListSearch();
        }
    }

    private async Task ReadListSearchAsync(bool next, Func<bool>? admitted)
    {
        if (admitted?.Invoke() == false) { throw new OperationCanceledException("List search voice admission changed."); }
        if (!await ProtectComposerAsync()) { return; }
        var cursor = next ? listSearch?.Next
            ?? throw new InvalidOperationException("No list continuation. Start a fresh Search.") : null;
        var epoch = listSearchEpoch;
        var selection = selectionEpoch;
        var admission = access.ControlRevision;
        var query = SessionListSearch.Parse(listSearchKind, EffectiveSessionFilter, listQuery,
            nameAvailability: listNameAvailability);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        listSearchCancellation = cancellation;
        NotifyListSearch();
        try
        {
            var result = await service.SearchListAsync(query.Kind, query.Filter, query.Value, cursor, 25, cancellation.Token,
                nameAvailability: query.NameAvailability);
            cancellation.Token.ThrowIfCancellationRequested();
            if (closed || epoch != listSearchEpoch || selection != selectionEpoch
                || !access.CanInspect || admission != access.ControlRevision || admitted?.Invoke() == false)
            {
                throw new OperationCanceledException("The metadata query, selected subject or source changed. Start a fresh Search.");
            }
            var projection = SessionListPageOrdering.Apply(result.Records, listPageOrder);
            var retained = selected is null ? null : result.Records.FirstOrDefault(record =>
                record.Authority.SessionId == selected.Authority.SessionId);
            if (selected is not null && retained != selected) { ClearSelection(); }
            else if (retained is not null) { selected = retained; }
            sessions = new(result.Records, null);
            listSearch = result;
            orderedListPage = projection;
            listPageControlRevision = admission;
            listSearchMode = true;
            status = result.Records.Length != 0 ? string.Empty
                : result.Next is not null ? "No matches yet. Choose Next to keep searching." : "No sessions match.";
        }
        finally { listSearchCancellation = null; }
    }

    private void InvalidateListSearch()
    {
        if (listedRetention)
        {
            historySessionId = string.Empty;
            ClearRetention();
            selectionEpoch++;
        }
        listSearchEpoch++;
        listSearchCancellation?.Cancel();
        listSearch = null;
        orderedListPage = [];
        if (listSearchMode)
        {
            sessions = null;
            ClearSelection();
            RequestListReload();
        }
    }

    private void LeaveListSearch()
    {
        listSearchMode = false;
        InvalidateListSearch();
    }

    private void RevokeListSearchPresentation()
    {
        InvalidateListSearch();
        if (closed || !access.CanInspect)
        {
            listQuery = string.Empty;
            listNameAvailability = SessionNameAvailability.Any;
        }
    }

    internal Func<bool> CaptureListSearchVoiceAdmission()
        {
            var epoch = listSearchEpoch;
            var control = access.ControlRevision;
            var selection = selectionEpoch;
            var page = sessions;
            var read = listSearchCancellation;
            var searching = listSearching;
            var mode = listSearchMode;
            var order = listPageOrderRevision;
            return () => !closed && access.CanInspect && control == access.ControlRevision && epoch == listSearchEpoch
                && selection == selectionEpoch && ReferenceEquals(page, sessions) && ReferenceEquals(read, listSearchCancellation)
                && searching == listSearching && mode == listSearchMode && order == listPageOrderRevision;
        }

        internal string? ListSearchVoiceUnavailableReason(SessionMetadataSearchVoiceCommand.Operation action, bool names)
        {
            return action switch
            {
                SessionMetadataSearchVoiceCommand.Operation.Search when (names ? CanSearchSessionNames : CanSearchList) => null,
                SessionMetadataSearchVoiceCommand.Operation.Next when (names ? CanNextSessionNameSearch : CanNextListSearch) => null,
                SessionMetadataSearchVoiceCommand.Operation.Cancel when CanCancelListSearch => null,
                SessionMetadataSearchVoiceCommand.Operation.Clear when CanEditListSearch => null,
                _ => "That search action isn't available. Check the visible search controls before choosing an action.",
            };
        }

        internal string ListSearchVoiceReadback(SessionMetadataSearchVoiceCommand.Operation action, string displayName) => action switch
        {
            SessionMetadataSearchVoiceCommand.Operation.Search or SessionMetadataSearchVoiceCommand.Operation.Next =>
                (action == SessionMetadataSearchVoiceCommand.Operation.Search ? "Search" : "Continue searching")
                + $" saved session metadata in the focused {displayName} using its visible search and filters. "
                + "Matching rows are shown and none is opened. An open conversation that isn't in the results is closed; its unsent text is kept. "
                + "If the search can't finish, the list may reload. The usual automatic selection may then open a conversation or start a new one.",
            SessionMetadataSearchVoiceCommand.Operation.Cancel =>
                (listSearching && listSearchOrigin == RequestOrigin.LocalUi
                    ? "Cancel the session list search started on screen." : "Cancel the running session list search.")
                + " Its results are discarded. The list may reload, "
                + "and the usual automatic selection may open a conversation or start a new one.",
            _ => (listSearching && listSearchOrigin == RequestOrigin.LocalUi
                    ? "Clear the session list search started on screen." : "Clear the session list search.")
                + (listSearching ? " Cancel the running search and discard its results. The list may reload, and the usual automatic selection may open a conversation or start a new one."
                    : listSearchMode ? " Close the search results and reload the list. The usual automatic selection may then open a conversation or start a new one."
                    : string.Empty),
        };

        internal async Task<SessionMetadataSearchVoiceTarget.Outcome?> ApplyListSearchVoiceAsync(
            SessionMetadataSearchVoiceCommand.Operation action, bool names, RequestOrigin origin, Func<bool> admitted)
        {
            var current = HostActivity.RequireCurrent();
            if (origin != RequestOrigin.ActivatedVoice || current.Request.Origin != origin)
            { throw new InvalidOperationException("List search requires the live original voice channel."); }
            if (!admitted() || ListSearchVoiceUnavailableReason(action, names) is not null) { return null; }
            ActivityLink[] links = current.Activity is { } cause ? [new(cause.Context)] : [];
            using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), viewer.SessionId, viewer.TaskId, origin),
                HostActivityLayer.Desktop, HostOperation.Request, links);
            switch (action)
            {
                case SessionMetadataSearchVoiceCommand.Operation.Cancel:
                    CancelListSearch(ListReloadTrigger.Capture(origin));
                    break;
                case SessionMetadataSearchVoiceCommand.Operation.Clear:
                    ClearListSearch(ListReloadTrigger.Capture(origin));
                    break;
                default:
                    if (names) { PrepareSessionNameSearch(); }
                    var epoch = listSearchEpoch;
                    await SearchListAsync(action == SessionMetadataSearchVoiceCommand.Operation.Next, origin,
                        activity.Activity is { } parent ? [new(parent.Context)] : links, admitted);
                    if (!admitted() || epoch != listSearchEpoch || !listSearchMode || listSearch is null)
                    { activity.Complete(HostOperationOutcome.Cancelled); return null; }
                    activity.Complete(HostOperationOutcome.Completed);
                    return new(listSearch.Records.Length);
            }
            activity.Complete(HostOperationOutcome.Completed);
            return new();
        }

    private void NotifyListSearch()
    {
        NotifySessionNameSearch();
        NotifyListPageOrder();
        OnPropertyChanged(nameof(ListQuery));
        OnPropertyChanged(nameof(ListSearchKind));
        OnPropertyChanged(nameof(BrowseSessionNames));
        OnPropertyChanged(nameof(ListNameAvailability));
        OnPropertyChanged(nameof(CanEditListSearch));
        OnPropertyChanged(nameof(CanSearchList));
        OnPropertyChanged(nameof(CanNextListSearch));
        OnPropertyChanged(nameof(CanCancelListSearch));
    }
}
