using Kora.Core.Diagnostics;

namespace Kora;

internal sealed partial class EvidenceViewModel
{
    internal enum LinkedView { Request, Diagnostics, Trace, Segment }
    private sealed record Results(EvidenceQuery Query, EvidencePage Page, EvidenceRecord? Selection, string Status, bool FirstPage);

    // Keep one bounded page, never a stack of earlier pages or any review/approval state.
    private Results? results;
    private Results? pendingResults;
    private bool firstPage;
    private LinkedView? linkedView;
    // Back keeps the first page. A later link can start from a different row.
    private EvidenceRecord? linkOrigin;
    private long? pageAccessRevision;
    private Func<bool>? sessionCurrent;

    public bool IsLinked => results is not null;
    public bool CanBackToResults => !closed && IsLinked;
    public bool CanCancelSearch => !closed && busy;
    private EvidenceRecord? CurrentOrigin => !closed && linkOrigin is not null && canInspect() && ScopeCurrent()
        ? linkOrigin : null;
    public string Relationship => linkedView is { } link && CurrentOrigin is { } origin
        ? ActivityDisplay.Relationship(link, origin) : string.Empty;
    public bool ShowSearch => !IsLinked;

    internal bool OffersRequest(EvidenceRecord record) => inspectedRequest is null && IsTypedRequest(record);
    internal bool OffersDiagnostics(EvidenceRecord record) => currentQuery?.SpanId is null
        && record.Host is not null && HasTrace(record);
    internal bool OffersTrace(EvidenceRecord record) => record.Host is { } host && TraceId(record) is { } trace
        && Records.Any(other => other.Reference.Source == record.Reference.Source
            && other.Reference.Id != record.Reference.Id && other.Host?.SessionId == host.SessionId
            && string.Equals(TraceId(other), trace, StringComparison.Ordinal))
        && !RepeatsOperationScope(record);

    private EvidenceQuery OperationQuery(EvidenceRecord record) => new()
    {
        Order = EvidenceOrder.NewestFirst,
        Source = currentQuery?.Source == EvidenceSource.CombinedLog ? EvidenceSource.CombinedLog
            : record.Reference.Source == EvidenceSource.AuthorityAudit ? EvidenceSource.AuthorityAudit
            : record.Reference.Source == EvidenceSource.DailyLog ? EvidenceSource.DailyLog : EvidenceSource.All,
        TraceId = TraceId(record) ?? throw new InvalidOperationException("Select a record with operation correlation."),
        SessionId = currentQuery?.SessionId ?? record.Host?.SessionId,
    };

    private bool RepeatsOperationScope(EvidenceRecord record)
    {
        if (currentQuery is null) { return false; }
        var target = OperationQuery(record);
        var current = currentQuery with { Limit = target.Limit, Order = target.Order };
        if (current == target) { return true; }
        return firstPage && page is { Status: EvidencePageStatus.Available, Cursor: null }
            && !HasUnavailableSource(page, currentQuery.Source) && page.DailyReport is not { IngestionGaps: > 0 }
            && current == target with { TraceId = current.TraceId, SessionId = current.SessionId }
            && Records.All(other => other.Host?.SessionId == target.SessionId
                && string.Equals(TraceId(other), target.TraceId, StringComparison.Ordinal));
    }
    private static string? TraceId(EvidenceRecord record) => record.AuthorityProvenance?.TraceId ?? record.Trace?.TraceId;
    private static bool HasTrace(EvidenceRecord record) => record.Trace is not null || record.AuthorityProvenance is not null;

    internal bool IsCurrentRow(EvidenceRecord record, IReadOnlyList<EvidenceRecord> original, int revision) =>
        CanQuery && ScopeCurrent() && revision == filterRevision && ReferenceEquals(original, Records)
        && Records.Any(item => ReferenceEquals(item, record));

    internal Func<bool> CaptureRowAdmission(EvidenceRecord record)
    {
        var original = Records;
        var revision = filterRevision;
        var access = accessRevision?.Invoke();
        long names;
        lock (scopeNameGate) { names = scopeNameRevision; }
        return () =>
        {
            lock (scopeNameGate)
            {
                return names == scopeNameRevision && access == accessRevision?.Invoke()
                    && IsCurrentRow(record, original, revision);
            }
        };
    }
    public string SearchScope
    {
        get
        {
            if (!IsAudit && !IsLogs)
            {
                return (TraceFilter.Length > 0 ? "Prepared trace: " : string.Empty)
                    + ActivityDisplay.SourceName(Source) + ". Use the X in the search box to return to Logs.";
            }
            if (TraceFilter.Length > 0)
            {
                return (SessionFilter.Length > 0 ? "Prepared trace in this conversation." : "Prepared trace only.")
                    + " Choose Search to see matching records or the X in the search box to clear filters.";
            }
            return SessionFilter.Length > 0 ? "Only this conversation. Use the X in the search box to search across conversations." : string.Empty;
        }
    }
    public bool HasSearchScope => SearchScope.Length != 0;

    private bool ScopeCurrent() => (pageAccessRevision is null || accessRevision?.Invoke() == pageAccessRevision)
        && sessionCurrent?.Invoke() != false;

    internal bool IsStartingRecord(EvidenceRecord record) => results?.Selection?.Reference == record.Reference;

    internal bool ShowRowSource(EvidenceRecord record) => record.Reference.Source is not (EvidenceSource.AuthorityAudit or EvidenceSource.Log)
        || Records.Any(item => item.Reference.Source != record.Reference.Source);

    internal EvidenceRecord? BackToResults()
    {
        if (closed || results is not { } original) { return null; }
        return RestoreResults(original);
    }

    internal EvidenceRecord? CancelSearch()
    {
        if (closed || !busy) { return null; }
        var original = results ?? pendingResults;
        if (original is not null) { return RestoreResults(original); }
        InterruptRead();
        Clear("Search cancelled. Choose Refresh to search again.");
        Notify();
        return null;
    }

    private EvidenceRecord? RestoreResults(Results original)
    {
        InterruptRead();
        if (!canInspect() || !ScopeCurrent())
        {
            RetirePresentation();
            return null;
        }
        var revision = filterRevision;
        Clear(original.Status);
        if (closed || filterRevision != revision || !canInspect() || !ScopeCurrent())
        {
            RetirePresentation();
            return null;
        }
        currentQuery = original.Query;
        page = original.Page;
        firstPage = original.FirstPage;
        selected = original.Selection;
        Notify();
        return selected;
    }

    private void InterruptRead()
    {
        filterRevision++;
        var cancellation = readCancellation;
        readCancellation = null;
        pendingResults = null;
        busy = false;
        IsSearching = false;
        cancellation?.Cancel();
    }

    private string? LinkedDiagnosticsStatus()
    {
        if (linkedView != LinkedView.Diagnostics || page is null || currentQuery is null) { return null; }
        if (page.DailyReport is { IngestionGaps: > 0 })
        { return "Application log coverage is incomplete. Saved activity has recorded gaps. Choose Back to results."; }
        if (firstPage && page is { Status: EvidencePageStatus.Available, Cursor: null, Records: [var step] }
            && !HasUnavailableSource(page, currentQuery.Source)
            && StartingAudit is { } audit && ActivityDisplay.HasOnlyStepTiming(step, audit))
        { return "No additional details for the selected audit."; }
        if (page.Records.Count != 0 || page.Cursor is not null || currentQuery.Record is not null
            || page.Status is not (EvidencePageStatus.Available or EvidencePageStatus.MissingOrRemoved)
            || HasUnavailableSource(page, currentQuery.Source))
        { return null; }
        return StartingAudit?.Audit is not null
            ? "No application logs were found for this audit record."
            : "No application logs were found for this record.";
    }

    private void ForgetResults()
    {
        results = null;
        pendingResults = null;
        linkedView = null;
        linkOrigin = null;
    }

    private void NotifyNavigation()
    {
        OnPropertyChanged(nameof(IsLinked));
        OnPropertyChanged(nameof(DestinationTitle));
        OnPropertyChanged(nameof(DestinationDescription));
        OnPropertyChanged(nameof(CanBackToResults));
        OnPropertyChanged(nameof(CanCancelSearch));
        OnPropertyChanged(nameof(Relationship));
        OnPropertyChanged(nameof(ShowSearch));
        OnPropertyChanged(nameof(SearchScope));
        OnPropertyChanged(nameof(HasSearchScope));
    }
}
