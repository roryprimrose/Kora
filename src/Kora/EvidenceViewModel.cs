using System.Text;

using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class EvidenceViewModel(
    DurableEvidenceQuery query, Func<bool> canInspect, ILogger<EvidenceViewModel> logger) : ObservableObject
{
    private readonly HostRequest viewer = HostRequest.Create(RequestOrigin.LocalUi);
    private readonly CancellationTokenSource lifetime = new();
    private EvidencePage? page;
    private EvidenceQuery? currentQuery;
    private EvidenceRecord? selected;
    private EvidenceRecord? inspectedRequest;
    private string status = EvidencePage.StorageDisclosure;
    private string resultText = string.Empty;
    private bool busy;
    private bool closed;
    private int filterRevision;
    private CancellationTokenSource? readCancellation;

    public static IReadOnlyList<EvidenceSource> Sources { get; } = Enum.GetValues<EvidenceSource>();
    public string Status => status;
    public string ResultText => resultText;
    public IReadOnlyList<EvidenceRecord> Records => page?.Records ?? [];
    public IReadOnlyList<EvidenceSegment> Segments => selected?.RelatedSegments ?? [];
    public bool CanQuery => !busy && !closed && canInspect();
    public bool CanNext => CanQuery && page?.Cursor is not null;
    public bool CanReadTrace => CanQuery && (selected?.Trace is not null || selected?.AuthorityProvenance is not null);
    public bool CanReadRequest => CanQuery && IsTypedRequest(selected);
    public bool CanReadActivity => CanQuery && selected?.Host is not null
        && (selected.Trace is not null || selected.AuthorityProvenance is not null);
    public string RequestSummary => DescribeRequest();

    public Task SearchAsync() => RunAsync(CreateQuery, next: false);

    private Func<bool>? voiceLogSelection;

    internal bool IsVoiceLogPage(HostId<SessionIdentity> session) => currentQuery?.Source == EvidenceSource.Log
        && currentQuery.SessionId == session && voiceLogSelection?.Invoke() == true;

    internal async Task<bool> ReadLogAsync(bool next, HostId<SessionIdentity> session,
        Func<bool> admitted, Func<bool> selectionCurrent)
    {
        if (!CanQuery || !admitted() || HostActivity.Current?.Request.Origin != RequestOrigin.ActivatedVoice)
        { throw new InvalidOperationException("Evidence log requires original idle input and private view admission."); }
        if (next)
        {
            if (!IsVoiceLogPage(session) || page?.Cursor is null)
            { throw new InvalidOperationException("Search the evidence log before requesting an available next page."); }
            var original = voiceLogSelection!;
            await RunAsync(() => currentQuery!, next: true, origin: RequestOrigin.ActivatedVoice,
                admitted: () => admitted() && original());
        }
        else
        {
            ClearAdvancedFilters();
            Source = EvidenceSource.Log;
            SafeText = string.Empty;
            SessionFilter = session.Value.ToString("D");
            TaskFilter = string.Empty;
            TraceFilter = string.Empty;
            SpanFilter = string.Empty;
            voiceLogSelection = selectionCurrent;
            await RunAsync(CreateQuery, next: false, origin: RequestOrigin.ActivatedVoice, admitted: admitted);
        }
        return admitted() && IsVoiceLogPage(session) && page is not null
            && !HasUnavailableSource(page, EvidenceSource.Log);
    }

    internal async Task<bool> ReadAuditHistoryAsync(RequestOrigin origin, Func<bool> admitted)
    {
        if (!CanQuery || !admitted() || HostActivity.Current?.Request.Origin != origin)
        { throw new InvalidOperationException("Audit history requires the original idle user request and private view admission."); }
        ClearAdvancedFilters();
        Source = EvidenceSource.AuthorityAudit;
        SafeText = string.Empty;
        SessionFilter = string.Empty;
        TaskFilter = string.Empty;
        TraceFilter = string.Empty;
        SpanFilter = string.Empty;
        await RunAsync(CreateQuery, next: false, origin: origin, admitted: admitted);
        var completed = admitted() && currentQuery?.Source == EvidenceSource.AuthorityAudit
            && page is not null && !HasUnavailableSource(page, EvidenceSource.AuthorityAudit);
        if (completed)
        {
            status = "Showing the application's committed authority audit, one native page at a time. This does not speak automatically, disclose content to a model or approve an operation. " + status;
            Notify();
        }
        return completed;
    }

    public Task NextAsync() => RunAsync(() => currentQuery
        ?? throw new InvalidOperationException("Search before requesting a next page."), next: true,
        requestSubject: inspectedRequest);

    public Task ReadRequestAsync() => RunAsync(() =>
    {
        if (!IsTypedRequest(selected))
        {
            throw new InvalidOperationException("Select a retained typed audit with its original host request.");
        }
        return new()
        {
            Source = selected!.Reference.Source,
            SessionId = selected.Host!.SessionId,
            RequestId = selected.Host.RequestId,
            CorrelationId = selected.Audit!.CorrelationId,
        };
    }, next: false, requestSubject: selected);

    public Task ReadActivityAsync() => RunAsync(() => new()
    {
        Source = EvidenceSource.All,
        SessionId = selected?.Host?.SessionId
            ?? throw new InvalidOperationException("Uncorrelated evidence cannot select a host request."),
        TraceId = selected.Trace?.TraceId ?? selected.AuthorityProvenance?.TraceId
            ?? throw new InvalidOperationException("Select retained activity correlation."),
        SpanId = selected.Trace?.SpanId ?? selected.AuthorityProvenance?.SpanId,
    }, next: false);

    public Task ReadTraceAsync() => RunAsync(() => new()
    {
        Source = currentQuery?.Source == EvidenceSource.CombinedLog ? EvidenceSource.CombinedLog
            : selected?.Reference.Source == EvidenceSource.AuthorityAudit ? EvidenceSource.AuthorityAudit
            : selected?.Reference.Source == EvidenceSource.DailyLog ? EvidenceSource.DailyLog : EvidenceSource.All,
        TraceId = selected?.Trace?.TraceId ?? selected?.AuthorityProvenance?.TraceId
            ?? throw new InvalidOperationException("Select a record with trace correlation."),
        SessionId = currentQuery?.SessionId ?? selected?.Host?.SessionId,
    }, next: false);

    public Task NavigateAsync(EvidenceSegment segment) => RunAsync(() =>
    {
        if (!Segments.Contains(segment))
        {
            throw new InvalidOperationException("The selected segment is no longer part of the current evidence page.");
        }
        return new()
        {
            Source = segment.Record?.Source == EvidenceSource.AuthorityAudit ? EvidenceSource.AuthorityAudit : EvidenceSource.All,
            Record = segment.Record ?? throw new InvalidOperationException("This segment is missing or removed; no retained record can be opened."),
            SessionId = currentQuery?.SessionId ?? selected?.Host?.SessionId,
        };
    }, next: false);

    public void Select(EvidenceRecord? record)
    {
        if (!EnsureFindAdmission()) { return; }
        if (record is not null && !Records.Contains(record))
        {
            throw new InvalidOperationException("Select only an admitted record from the current page.");
        }
        problemReportRevision++;
        selected = record;
        Notify();
    }

    private async Task RunAsync(Func<EvidenceQuery> create, bool next, EvidenceRecord? requestSubject = null,
        RequestOrigin origin = RequestOrigin.LocalUi, Func<bool>? admitted = null)
    {
        if (busy || closed) { return; }
        var cause = HostActivity.Current;
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), viewer.SessionId,
            viewer.TaskId, origin), HostActivityLayer.Desktop, HostOperation.Evidence,
            cause is null ? null : [new(cause.Activity!.Context)]);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        readCancellation = cancellation;
        var revision = filterRevision;
        busy = true;
        ClearFind();
        Notify();
        try
        {
            if (!canInspect() || admitted?.Invoke() == false)
            { throw new InvalidOperationException("Evidence inspection is denied by host ownership, original input or privacy."); }
            var target = create();
            var cursor = next ? page?.Cursor ?? throw new InvalidOperationException("No continuation page is available.") : null;
            Clear("Reading a bounded evidence snapshot.");
            Notify();
            var result = await query.QueryAsync(target, cursor, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (closed || revision != filterRevision || !canInspect() || admitted?.Invoke() == false)
            { throw new OperationCanceledException("Evidence presentation retired."); }
            currentQuery = target;
            page = result;
            inspectedRequest = requestSubject;
            selected = null;
            resultText = Encoding.UTF8.GetString(DurableEvidenceQuery.Serialize(result));
            var sourceFailed = HasUnavailableSource(result, target.Source);
            status = $"{result.Status}: {result.Records.Count} records. "
                + (sourceFailed
                    ? "An included source could not be read. A complete or empty result is not confirmed. Verify source access, then start a fresh search. "
                    : result.Cursor is not null ? "More pages are available. " : "End of this filtered snapshot. ")
                + result.Disclosure;
            activity.Complete(sourceFailed ? HostOperationOutcome.Failed : HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException)
        {
            if (closed || revision == filterRevision)
            {
                Clear("Evidence query cancelled or privacy closed. No late content was presented.");
            }
            activity.Complete(HostOperationOutcome.Cancelled);
        }
        catch (NotSupportedException)
        {
            if (closed || revision == filterRevision)
            {
                Clear("Unsupported filter for this source. Event ID and severity require All, Log, Audit, DailyLog or CombinedLog; action ID and audit outcome require All, Audit or AuthorityAudit. Category requires a retained evidence source. Clear the unsupported filter or select its source, then search again.");
            }
            Failure(logger, nameof(NotSupportedException));
            activity.Complete(HostOperationOutcome.Failed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (closed || revision == filterRevision)
            {
                Clear("The Evidence search failed. Its cause is not established by this message.\n"
                    + "Check the fields: nonzero hyphenated GUIDs; nonzero lowercase W3C trace IDs (32 hex characters) and span IDs (16); timestamps with Z or an explicit offset; standard signed 32-bit event IDs; and positive ordered 64-bit audit sequence bounds.\n"
                    + "Category, action, event-name, exception-type and trace metadata text must fit its limits and contain no surrounding spaces, control or format characters.\n"
                    + "Due bounds must be ordered and use UTC yyyy-MM-ddTHH:mm:ss.fffffff+00:00. Only empty means Any. Trace source version requires text with Exact; Any, Absent and Present require an empty field.\n"
                    + "Verify the ranges, defined kind/flags choices and private storage access before a fresh search. No empty result or replacement database is confirmed.");
            }
            Failure(logger, exception.GetType().Name);
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            busy = false;
            readCancellation = null;
            if (closed) { lifetime.Dispose(); }
            Notify();
        }
    }

    private static bool HasUnavailableSource(EvidencePage result, EvidenceSource? requestedSource) =>
        result.Status == EvidencePageStatus.Unavailable
        || result.UnavailableSources.Any(source => requestedSource != EvidenceSource.All
            || source is not (EvidenceSource.Session or EvidenceSource.Conversation));

    public void Close()
    {
        if (closed) { return; }
        closed = true;
        lifetime.Cancel();
        if (!busy) { lifetime.Dispose(); }
        Clear("Evidence viewer closed; retained sources were not changed.");
        SafeText = string.Empty;
        SessionFilter = string.Empty;
        TaskFilter = string.Empty;
        TraceFilter = string.Empty;
        SpanFilter = string.Empty;
        ClearAdvancedFilters();
        Notify();
    }

    internal void RetirePresentation()
    {
        if (closed) { return; }
        filterRevision++;
        readCancellation?.Cancel();
        Clear("Evidence presentation ended. Private results and reviews were released; explicitly search again.");
        Notify();
    }

    internal void RefreshPresentationAdmission()
    {
        if (!closed) { Notify(); }
    }

    private void Clear(string message)
    {
        problemReportRevision++;
        RetireExport();
        RetireEvidenceAnswer();
        page = null;
        selected = null;
        inspectedRequest = null;
        currentQuery = null;
        resultText = string.Empty;
        status = message;
        ClearFind();
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(Records));
        OnPropertyChanged(nameof(Segments));
        OnPropertyChanged(nameof(CanQuery));
        OnPropertyChanged(nameof(CanNext));
        OnPropertyChanged(nameof(CanReadTrace));
        OnPropertyChanged(nameof(CanReadRequest));
        OnPropertyChanged(nameof(CanReadActivity));
        OnPropertyChanged(nameof(CanReportException));
        OnPropertyChanged(nameof(RequestSummary));
        NotifyFind();
        NotifyEvidenceAnswer();
        OnPropertyChanged(nameof(CanExportPage));
    }
}
