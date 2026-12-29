using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class EvidenceViewModel(
    DurableEvidenceQuery query, Func<bool> canInspect, ILogger<EvidenceViewModel> logger,
    TimeProvider? clock = null, EvidenceSource initialSource = EvidenceSource.All,
    Func<long>? accessRevision = null) : ObservableObject
{
    private enum SearchStage { Admission, Filters, Read, Display }
    private readonly HostRequest viewer = HostRequest.Create(RequestOrigin.LocalUi);
    private readonly CancellationTokenSource lifetime = new();
    private EvidencePage? page;
    private EvidenceQuery? currentQuery;
    private EvidenceRecord? selected;
    private EvidenceRecord? inspectedRequest;
    private string status = EvidencePage.StorageDisclosure;
    private bool busy;
    private int activeReads;
    private TaskCompletionSource? readsFinished;
    private bool closed;
    private int filterRevision;
    private CancellationTokenSource? readCancellation;
    private DiagnosticIssueContext? issue;
    private Func<bool>? issueAdmission;
    private int issueFilterRevision;
    private bool issueChoice;

    public bool HasIssueChoice => issue?.ChoiceQuery is not null;
    public bool CanSwitchIssue => CanQuery && HasIssueChoice && IsIssueCurrent();
    public string IssueSwitchLabel => issueChoice ? "View setup records" : "View listening-choice details";
    public string IssueScopeDescription => issue is null ? string.Empty : issueChoice
        ? "Listening-choice records: typed diagnostic audit projection, not a committed interaction receipt."
        : "Setup records: diagnostics for this automatic-listening attempt.";

    internal Task ReadIssueAsync(DiagnosticIssueContext context, Func<bool> admitted,
        CancellationToken openingToken = default) =>
        ReadIssueScopeAsync(context, context.PreferChoice, admitted, openingToken);

    public Task SwitchIssueAsync() => CanSwitchIssue && issue is { } context && issueAdmission is { } admitted
        ? ReadIssueScopeAsync(context, !issueChoice, admitted) : Task.CompletedTask;

    private async Task ReadIssueScopeAsync(DiagnosticIssueContext context, bool choice, Func<bool> admitted,
        CancellationToken openingToken = default)
    {
        openingToken.ThrowIfCancellationRequested();
        if (!CanQuery || !context.IsCurrent || !admitted()
            || HostActivity.Current?.Request is not { Origin: RequestOrigin.LocalUi, InvocationId: null })
        { throw new InvalidOperationException("Issue records require the current original native request and private presentation."); }
        var target = choice ? context.ChoiceQuery
            ?? throw new InvalidOperationException("No listening-choice request was observed for this issue.") : context.SetupQuery;
        ResetSearch(target.Source);
        SessionFilter = target.SessionId!.Value.Value.ToString("D");
        RequestFilter = target.RequestId!.Value.Value.ToString("D");
        TraceFilter = target.TraceId!;
        ActionIdFilter = target.ActionId ?? string.Empty;
        issue = context;
        issueChoice = choice;
        issueAdmission = admitted;
        issueFilterRevision = filterRevision;
        await RunAsync(() => target, next: false, admitted: IsIssueCurrent, issueRead: true,
            operationCancellation: openingToken);
    }

    private bool IsIssueCurrent() => issue is { IsCurrent: true } && issueAdmission?.Invoke() == true
        && issueFilterRevision == filterRevision;

    internal void RefreshIssueAdmission()
    {
        if (issue is not null && !IsIssueCurrent()) { RetirePresentation(); }
    }

    internal void IssueNavigationFailed(Exception exception)
    {
        Failure(logger, exception.GetType().Name);
        filterRevision++;
        readCancellation?.Cancel();
        Clear("Diagnostics could not read the related records. No complete outcome was confirmed. You can keep typing.");
        Notify();
    }

    public string Status => status;
    public string ActivityStatus => page is not null && currentQuery is not null
        ? LinkedDiagnosticsStatus() ?? ActivityDisplay.PageSummary(page, currentQuery, IsLinked)
        : string.Equals(status, EvidencePage.StorageDisclosure, StringComparison.Ordinal)
            ? "Loading recent activity on this device."
            : status;
    public string VisibleActivityStatus => IsSearching && linkedView != LinkedView.Diagnostics ? string.Empty : ActivityStatus;
    private EvidenceRecord? StartingAudit => linkedView == LinkedView.Diagnostics ? CurrentOrigin : null;
    public string SelectionDetails => selected is not null ? ActivityDisplay.Explanation(selected, StartingAudit)
        : inspectedRequest is not null ? RequestSummary
        : Records.Count == 0 ? string.Empty : "Select a record for details.";
    public bool HasPage => page is not null;
    internal EvidencePageStatus? LoadedPageStatus => page?.Status;
    public bool HasSelection => selected is not null;
    public EvidenceRecord? SelectedRecord => selected;
    public AuditRecordDetails? SelectedAudit => selected?.Audit is not null ? AuditRecordDetails.Create(selected) : null;
    public bool HasAuditSelection => selected?.Audit is not null;
    public bool ShowSelectionExplanation => !HasAuditSelection;
    public bool HasDiagnosticSelection => selected is { Audit: null };
    public string SelectionReferences => selected is { Audit: null } record ? ActivityDisplay.References(record) : string.Empty;
    public IReadOnlyList<EvidenceRecord> Records => page?.Records ?? [];
    public IReadOnlyList<EvidenceSegment> Segments => selected?.RelatedSegments ?? [];
    public bool IsSearching { get; private set; }
    internal bool IsReadPending => busy;
    internal Task ReadCompletion => activeReads == 0 ? Task.CompletedTask
        : (readsFinished ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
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

    internal Func<bool> CaptureVoicePage()
    {
        var original = page;
        var revision = filterRevision;
        return () => original is not null && ReferenceEquals(page, original) && revision == filterRevision
            && CanQuery && ScopeCurrent();
    }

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
            ResetSearch(EvidenceSource.Log);
            SessionFilter = session.Value.ToString("D");
            Period = Retained;
            voiceLogSelection = selectionCurrent;
            sessionCurrent = selectionCurrent;
            await RunAsync(CreateQuery, next: false, origin: RequestOrigin.ActivatedVoice, admitted: admitted);
        }
        return admitted() && IsVoiceLogPage(session) && page is not null
            && !HasUnavailableSource(page, EvidenceSource.Log);
    }

    internal async Task<bool> ReadHistoryAsync(WorkspaceSurfaceTarget operation, RequestOrigin origin,
        Func<bool> admitted, HostId<SessionIdentity>? session, Func<bool>? selectionCurrent)
    {
        if (!CanQuery || !admitted() || HostActivity.Current?.Request is not { InvocationId: null } request
            || request.Origin != origin || !EvidenceReadAdmission.IsAllowed(request,
                operation is WorkspaceSurfaceTarget.RecentDiagnostics or WorkspaceSurfaceTarget.LogsHistory
                    or WorkspaceSurfaceTarget.SessionLogs ? EvidenceSource.Log : EvidenceSource.AuthorityAudit))
        { throw new InvalidOperationException("Activity history requires the original idle user request and private view admission."); }
        switch (operation)
        {
            case WorkspaceSurfaceTarget.SessionLogs or WorkspaceSurfaceTarget.SessionAudit when session is { } contextual:
                ResetSearch(operation == WorkspaceSurfaceTarget.SessionLogs ? EvidenceSource.Log : EvidenceSource.AuthorityAudit);
                SessionFilter = contextual.Value.ToString("D");
                sessionCurrent = selectionCurrent;
                Period = Retained;
                Severity = null;
                break;
            case WorkspaceSurfaceTarget.LogsHistory:
                ResetSearch(EvidenceSource.Log);
                if (origin == RequestOrigin.ActivatedVoice)
                {
                    SessionFilter = (session ?? throw new InvalidOperationException("Select a current session before requesting logs by voice."))
                        .Value.ToString("D");
                    sessionCurrent = selectionCurrent;
                    Period = Retained;
                }
                break;
            case WorkspaceSurfaceTarget.RecentDiagnostics when session is { } target:
                ResetSearch(EvidenceSource.Log);
                SessionFilter = target.Value.ToString("D");
                sessionCurrent = selectionCurrent;
                Period = LastHour;
                break;
            case WorkspaceSurfaceTarget.TodaysDeniedActions:
                ResetSearch(EvidenceSource.AuthorityAudit);
                Period = Today;
                AuditOutcome = SecurityAuditOutcome.Denied;
                break;
            case WorkspaceSurfaceTarget.AuditHistory:
            case WorkspaceSurfaceTarget.ActivityHistory:
                ResetSearch(EvidenceSource.AuthorityAudit);
                break;
            default: throw new InvalidOperationException("An exact admitted history request and scope are required.");
        }
        await RunAsync(CreateQuery, next: false, origin: origin, admitted: admitted);
        var completed = admitted() && currentQuery?.Source == Source
            && page is { Status: EvidencePageStatus.Available or EvidencePageStatus.ScanLimitReached or EvidencePageStatus.Partial }
            && !HasUnavailableSource(page, Source);
        if (completed && operation == WorkspaceSurfaceTarget.AuditHistory)
        {
            status = "Showing the application's committed authority audit, one native page at a time. This does not speak automatically, disclose content to a model or approve an operation. " + status;
            Notify();
        }
        return completed;
    }

    public Task NextAsync()
    {
        if (issue is not null
            && HostActivity.Current?.Request is not { Origin: RequestOrigin.LocalUi, InvocationId: null })
        { throw new InvalidOperationException("Issue continuation requires a fresh original native request."); }
        return RunAsync(() => currentQuery
            ?? throw new InvalidOperationException("Search before requesting a next page."), next: true,
            requestSubject: inspectedRequest, admitted: issue is null ? null : IsIssueCurrent,
            issueRead: issue is not null);
    }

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
    }, next: false, requestSubject: selected, link: LinkedView.Request);

    public Task ReadActivityAsync() => RunAsync(() => new()
    {
        Source = EvidenceSource.All,
        Order = EvidenceOrder.NewestFirst,
        SessionId = selected?.Host?.SessionId
            ?? throw new InvalidOperationException("Uncorrelated evidence cannot select a host request."),
        TraceId = selected.Trace?.TraceId ?? selected.AuthorityProvenance?.TraceId
            ?? throw new InvalidOperationException("Select retained activity correlation."),
        SpanId = selected.Trace?.SpanId ?? selected.AuthorityProvenance?.SpanId,
    }, next: false, link: LinkedView.Diagnostics);

    public Task ReadTraceAsync() => RunAsync(() => OperationQuery(selected
        ?? throw new InvalidOperationException("Select a record with operation correlation.")), next: false, link: LinkedView.Trace);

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
    }, next: false, link: LinkedView.Segment);

    public void Select(EvidenceRecord? record)
    {
        if (!EnsurePresentationAdmission()) { return; }
        if (record is not null && !Records.Contains(record))
        {
            throw new InvalidOperationException("Select only an admitted record from the current page.");
        }
        if (ReferenceEquals(selected, record)) { return; }
        problemReportRevision++;
        selected = record;
        Notify();
    }

    private async Task RunAsync(Func<EvidenceQuery> create, bool next, EvidenceRecord? requestSubject = null,
        RequestOrigin origin = RequestOrigin.LocalUi, Func<bool>? admitted = null, LinkedView? link = null,
        bool issueRead = false, CancellationToken operationCancellation = default)
    {
        if (busy || closed) { return; }
        var cause = HostActivity.Current;
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), viewer.SessionId,
            viewer.TaskId, origin), HostActivityLayer.Desktop, HostOperation.Evidence,
            cause is null ? null : [new(cause.Activity!.Context)]);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, operationCancellation);
        activeReads++;
        readCancellation = cancellation;
        var revision = filterRevision;
        var stage = SearchStage.Admission;
        EvidenceQuery? target = null;
        busy = true;
        Notify();
        try
        {
            if (link is null && !next) { pageAccessRevision = accessRevision?.Invoke(); }
            if (!canInspect() || admitted?.Invoke() == false || !ScopeCurrent())
            { throw new InvalidOperationException("Evidence inspection is denied by host ownership, original input or privacy."); }
            if (link is not null && selected is not null && page is not null && currentQuery is not null)
            {
                results ??= new(currentQuery, page, selected, status, firstPage);
                linkedView = link;
                linkOrigin = selected;
            }
            else if (!next) { ForgetResults(); }
            stage = SearchStage.Filters;
            target = create();
            DurableEvidenceQuery.Validate(target);
            var cursor = next ? page?.Cursor ?? throw new InvalidOperationException("No continuation page is available.") : null;
            stage = SearchStage.Display;
            cancellation.Token.ThrowIfCancellationRequested();
            pendingResults = page is not null && currentQuery is not null
                ? new(currentQuery, page, selected, status, firstPage) : null;
            ClearPage(linkedView == LinkedView.Diagnostics
                ? "Checking saved activity for application logs. You can cancel and return to your results."
                : "Searching saved activity on this device.", preserveIssue: issueRead);
            IsSearching = true;
            Notify();
            stage = SearchStage.Read;
            var result = await query.QueryAsync(target, cursor, cancellation.Token);
            stage = SearchStage.Display;
            cancellation.Token.ThrowIfCancellationRequested();
            if (closed || revision != filterRevision || !canInspect() || admitted?.Invoke() == false || !ScopeCurrent())
            { throw new OperationCanceledException("Evidence presentation retired."); }
            currentQuery = target;
            page = result;
            firstPage = !next;
            inspectedRequest = requestSubject;
            selected = linkedView == LinkedView.Trace ? result.Records.FirstOrDefault(IsStartingRecord)
                ?? (result.Records.Count == 0 ? null : result.Records[0]) : null;
            var sourceFailed = HasUnavailableSource(result, target.Source);
            status = $"{result.Status}: {result.Records.Count} records. "
                + (sourceFailed
                    ? "An included source could not be read. A complete or empty result is not confirmed. Verify source access, then start a fresh search. "
                    : result.Cursor is not null ? "More pages are available. " : "End of this filtered snapshot. ")
                + result.Disclosure;
            if (issueRead)
            {
                status = IssueScopeDescription + " " + (result.Status == EvidencePageStatus.Available
                    ? status
                    : $"{result.Status}: {result.Records.Count} records. The related records are missing or incomplete; a complete outcome is not confirmed. "
                        + (result.Cursor is null ? string.Empty : "Next page continues only this scope. ") + result.Disclosure);
                if (result.Records.Count == 0)
                { status += " No related records were returned for this exact scope; its outcome is not established by an empty page."; }
            }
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
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (closed || revision == filterRevision)
            {
                if (closed || stage == SearchStage.Admission || !canInspect() || !ScopeCurrent())
                { Clear("Search failed because private access or the session changed. Reopen Activity history from the unlocked app."); }
                else { ClearPage(DescribeFailure(exception)); }
            }
            SearchFailure(logger, stage, target?.Source ?? Source, next, exception.GetType().Name);
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            if (ReferenceEquals(readCancellation, cancellation))
            {
                IsSearching = false;
                busy = false;
                readCancellation = null;
                pendingResults = null;
            }
            if (--activeReads == 0)
            {
                if (closed) { lifetime.Dispose(); }
                readsFinished?.TrySetResult();
                readsFinished = null;
            }
            Notify();
        }

        string DescribeFailure(Exception failure)
        {
            var recovery = results is null ? "Choose Refresh to start a fresh search." : "Choose Back to results to return to the saved page.";
            if (stage == SearchStage.Filters)
            {
                if (failure is NotSupportedException) { return "Unsupported filter for this source. Use the X to clear filters or switch tabs, then search again."; }
                if (results is not null) { return "Opening the linked record failed. " + recovery; }
                return "Search failed. " + FilterHelp(failure, target);
            }
            if (stage == SearchStage.Display) { return "Displaying the page failed. No results are shown. " + recovery; }
            var problem = failure switch
            {
                UnauthorizedAccessException => "Access to saved activity was denied. Check your account's storage permissions.",
                InvalidDataException when next => "The previous page or its continuation couldn't be verified.",
                InvalidDataException or System.Text.Json.JsonException => "Kora couldn't verify the saved activity. No results are shown.",
                EvidenceValidationInterruptedException =>
                    "Kora was interrupted while checking saved activity. No results are shown.",
                StorageLeaseTimeoutException =>
                    "Saved activity is still in use. This read did not finish.",
                IOException or System.Data.Common.DbException => "Kora couldn't read the saved activity. No results are shown.",
                TimeoutException => "Reading saved activity took too long.",
                _ => "Kora couldn't read this page. The cause is unknown.",
            };
            var subject = linkedView == LinkedView.Diagnostics ? "Application logs" : target?.Source switch
            {
                EvidenceSource.Log => "Logs",
                EvidenceSource.AuthorityAudit => "Audit",
                _ => "Activity",
            };
            return $"{subject} search failed. {problem} {recovery}";
        }
    }

    internal static bool HasUnavailableSource(EvidencePage result, EvidenceSource? requestedSource) =>
        result.Status == EvidencePageStatus.Unavailable
        || result.UnavailableSources.Any(source => requestedSource != EvidenceSource.All
            || source is not (EvidenceSource.Session or EvidenceSource.Conversation));

    public void Close()
    {
        if (closed) { return; }
        closed = true;
        UnbindScopes();
        lifetime.Cancel();
        if (activeReads == 0) { lifetime.Dispose(); }
        Clear("Evidence viewer closed; retained sources were not changed.");
        ClearScopes();
        SafeText = string.Empty;
        SessionFilter = string.Empty;
        TaskFilter = string.Empty;
        TraceFilter = string.Empty;
        ClearAdvancedFilters();
        Notify();
    }

    internal void RetirePresentation()
    {
        if (closed) { return; }
        InterruptRead();
        Clear("Evidence presentation ended. Private results and reviews were released; explicitly search again.");
        ClearScopes();
        Notify();
    }

    internal void RefreshPresentationAdmission()
    {
        if (closed) { return; }
        if (!canInspect() || !ScopeInventoryCurrent) { ClearScopes(); }
        if (page is null && !busy && canInspect()) { status = EvidencePage.StorageDisclosure; }
        Notify();
    }

    private void Clear(string message)
    {
        ForgetResults();
        ClearPage(message);
    }

    private void ClearPage(string message, bool preserveIssue = false)
    {
        if (!preserveIssue)
        {
            issue = null;
            issueAdmission = null;
        }
        IsSearching = false;
        problemReportRevision++;
        page = null;
        firstPage = false;
        selected = null;
        inspectedRequest = null;
        currentQuery = null;
        status = message;
    }

    private void Notify()
    {
        NotifyNavigation();
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(ActivityStatus));
        OnPropertyChanged(nameof(VisibleActivityStatus));
        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(SelectionDetails));
        OnPropertyChanged(nameof(HasPage));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(Records));
        OnPropertyChanged(nameof(SelectedRecord));
        OnPropertyChanged(nameof(SelectedAudit));
        OnPropertyChanged(nameof(HasAuditSelection));
        OnPropertyChanged(nameof(ShowSelectionExplanation));
        OnPropertyChanged(nameof(HasDiagnosticSelection));
        OnPropertyChanged(nameof(SelectionReferences));
        OnPropertyChanged(nameof(Segments));
        OnPropertyChanged(nameof(CanQuery));
        OnPropertyChanged(nameof(CanNext));
        OnPropertyChanged(nameof(CanReadTrace));
        OnPropertyChanged(nameof(CanReadRequest));
        OnPropertyChanged(nameof(CanReadActivity));
        OnPropertyChanged(nameof(CanReportException));
        OnPropertyChanged(nameof(RequestSummary));
        OnPropertyChanged(nameof(HasIssueChoice));
        OnPropertyChanged(nameof(CanSwitchIssue));
        OnPropertyChanged(nameof(IssueSwitchLabel));
        OnPropertyChanged(nameof(IssueScopeDescription));
    }

    internal bool EnsurePresentationAdmission()
    {
        if (!closed && canInspect() && ScopeCurrent())
        {
            if (!ScopeInventoryCurrent) { ClearScopes(); }
            RefreshIssueAdmission();
            return !closed && canInspect() && ScopeCurrent();
        }
        Clear("Diagnostic records were cleared because this view or private app access is no longer available. Open Diagnostics in the unlocked app, then choose Refresh for a fresh read.");
        ClearScopes();
        Notify();
        return false;
    }
}
