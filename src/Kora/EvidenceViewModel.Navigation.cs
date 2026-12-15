using Kora.Core.Diagnostics;

namespace Kora;

internal sealed partial class EvidenceViewModel
{
    internal enum LinkedView { Request, Diagnostics, Trace, Segment }
    private sealed record Results(EvidenceQuery Query, EvidencePage Page, EvidenceRecord Selection, string Status, string Text);

    // Keep one bounded page, never a stack of earlier pages or any review/approval state.
    private Results? results;
    private string relationship = string.Empty;
    private long? pageAccessRevision;
    private Func<bool>? sessionCurrent;
    private bool rawDataOpen;

    public bool IsLinked => results is not null;
    public string Relationship => relationship;
    public bool ShowSearch => !IsLinked;
    public bool HasRawData => CanQuery && Records.Count > 0;
    public bool RawDataOpen
    {
        get => rawDataOpen;
        set
        {
            if (rawDataOpen == value) { return; }
            if (value && (!HasRawData || !ScopeCurrent()))
            {
                RetirePresentation();
                return;
            }
            rawDataOpen = value;
            if (!value) { ClearFind(); }
            OnPropertyChanged(nameof(RawDataOpen));
            OnPropertyChanged(nameof(RawPageText));
        }
    }
    public string RawPageText => RawDataOpen && HasRawData ? ResultText : string.Empty;

    internal bool OffersRequest(EvidenceRecord record) => inspectedRequest is null && IsTypedRequest(record);
    internal bool OffersDiagnostics(EvidenceRecord record) => currentQuery?.SpanId is null
        && record.Host is not null && HasTrace(record);
    internal bool OffersTrace(EvidenceRecord record) => HasTrace(record)
        && (currentQuery?.TraceId is null || currentQuery.SpanId is not null || currentQuery.Record is not null);
    private static bool HasTrace(EvidenceRecord record) => record.Trace is not null || record.AuthorityProvenance is not null;

    internal bool IsCurrentRow(EvidenceRecord record, IReadOnlyList<EvidenceRecord> original, int revision) =>
        CanQuery && ScopeCurrent() && revision == filterRevision && ReferenceEquals(original, Records)
        && Records.Any(item => ReferenceEquals(item, record));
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

    internal EvidenceRecord? BackToResults()
    {
        if (busy || closed || results is not { } original) { return null; }
        if (!canInspect() || !ScopeCurrent())
        {
            RetirePresentation();
            return null;
        }
        var revision = ++filterRevision;
        Clear(original.Status);
        if (closed || filterRevision != revision || !canInspect() || !ScopeCurrent())
        {
            RetirePresentation();
            return null;
        }
        currentQuery = original.Query;
        page = original.Page;
        resultText = original.Text;
        selected = original.Selection;
        Notify();
        return selected;
    }

    private void ForgetResults()
    {
        results = null;
        relationship = string.Empty;
    }

    private void NotifyNavigation()
    {
        OnPropertyChanged(nameof(IsLinked));
        OnPropertyChanged(nameof(Relationship));
        OnPropertyChanged(nameof(ShowSearch));
        OnPropertyChanged(nameof(HasRawData));
        OnPropertyChanged(nameof(RawDataOpen));
        OnPropertyChanged(nameof(RawPageText));
        OnPropertyChanged(nameof(SearchScope));
        OnPropertyChanged(nameof(HasSearchScope));
    }
}
