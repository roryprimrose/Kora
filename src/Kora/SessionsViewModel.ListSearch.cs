using System.Globalization;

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

    public IReadOnlyList<SessionListSearchKind> ListSearchKinds { get; } = Enum.GetValues<SessionListSearchKind>();
    public IReadOnlyList<SessionNameAvailability> ListNameAvailabilities { get; } = Enum.GetValues<SessionNameAvailability>();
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
            status = ListQueryHint;
            Notify();
        }
    }

    public bool CanEditListSearch => !closed && access.CanInspect && (!busy || listSearching);
    public bool CanSearchList => CanRead && !refreshingWork
        && IsListQueryValid;
    public bool CanNextListSearch => CanSearchList && sessions is not null && listSearch?.Next is not null;
    public bool CanCancelListSearch => !closed && listSearchCancellation is not null;

    private bool IsListQueryValid => SessionListSearch.IsValid(listSearchKind, sessionFilter, listQuery,
        nameAvailability: listNameAvailability);

    private string ListQueryHint => IsListQueryValid
        ? string.Empty
        : $"{AssistantNameDisplay.Current.Name} can't search for that. Enter a session name on one line (up to 120 characters) without spaces at the start or end. "
            + "To browse all sessions, leave the search box empty. To find a session by its ID, paste the full ID.";

    public void CancelListSearch() => listSearchCancellation?.Cancel();

    public void ClearListSearch()
    {
        if (!CanEditListSearch) { return; }
        InvalidateListSearch();
        listQuery = string.Empty;
        listNameAvailability = SessionNameAvailability.Any;
        listSearchMode = false;
        status = string.Empty;
        Notify();
    }

    public async Task SearchListAsync(bool next = false)
    {
        if (!CanRead || refreshingWork) { return; }
        listSearching = true;
        try
        {
            await RunAsync(() => ReadListSearchAsync(next));
        }
        finally
        {
            listSearching = false;
            NotifyListSearch();
        }
    }

    private async Task ReadListSearchAsync(bool next)
    {
        if (!await ProtectComposerAsync()) { return; }
        var cursor = next ? listSearch?.Next
            ?? throw new InvalidOperationException("No list continuation. Start a fresh Search.") : null;
        var epoch = listSearchEpoch;
        var selection = selectionEpoch;
        var admission = access.ControlRevision;
        var query = SessionListSearch.Parse(listSearchKind, sessionFilter, listQuery,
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
                || !access.CanInspect || admission != access.ControlRevision)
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

    private void NotifyListSearch()
    {
        NotifySessionNameSearch();
        NotifyListPageOrder();
        OnPropertyChanged(nameof(ListQuery));
        OnPropertyChanged(nameof(ListSearchKind));
        OnPropertyChanged(nameof(ListNameAvailability));
        OnPropertyChanged(nameof(CanEditListSearch));
        OnPropertyChanged(nameof(CanSearchList));
        OnPropertyChanged(nameof(CanNextListSearch));
        OnPropertyChanged(nameof(CanCancelListSearch));
    }
}
