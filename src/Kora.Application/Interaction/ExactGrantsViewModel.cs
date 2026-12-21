using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using Kora.Application.Infrastructure;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

namespace Kora.Application.Interaction;

public sealed partial class ExactGrantsViewModel : ObservableObject, IDisposable
{
    public const string Disclosure = "Exact host-issued operation grants, not legacy named-action preferences. "
        + "Stored Active is not an allow decision. Current applicability and running-work status are unknown here. "
        + "Revocation denies subsequent grant consumes; it does not stop or roll back already-running effects. "
        + "Only explicitly selected, completely reviewed bounded batches may be removed; no revoke-all scan, execution, model calls, edits or new approvals are available.";
    private readonly IExactGrantStore store;
    private readonly ExactGrantControlAdmission control;
    private readonly ISessionWorkspaceAccess access;
    private readonly Func<bool> nativeAdmission;
    private readonly ILogger<ExactGrantsViewModel> logger;
    private readonly CancellationTokenSource lifetime = new();
    private bool disposed;
    private bool busy;
    private bool reviewed;
    private long selectionVersion;
    private long previewControlRevision;
    private ImmutableArray<ExactGrantInspection> records = [];
    private ExactGrantCursor? next;
    private ExactGrantInspection? selected;
    private ExactGrantInspection? preview;
    private string message = "Refresh to read bounded retained metadata from the current private store.";
    private ImmutableArray<ExactGrantInspection> batchSelection = [];
    private ExactGrantBatch? batchPreview;
    private bool batchReviewed;
    private long batchControlRevision;
    private RequestOrigin batchReviewOrigin;
    private Func<bool>? batchVoiceReviewCurrent;
    private bool HasBatchReview => BatchReviewed || batchVoiceReviewCurrent?.Invoke() == true;
    private readonly SessionWorkspaceService? permissionWorkspace;
    private SessionPermissionPolicy? automaticPermission;
    private bool HasAutomaticPermission => automaticPermission is { } policy
        && (managementSession ?? permissionWorkspace!.PermissionControlTarget?.Authority.SessionId) == policy.SessionId;

    public ExactGrantsViewModel(IExactGrantStore store, ExactGrantControlAdmission control,
        ISessionWorkspaceAccess access, Func<bool> nativeAdmission, ILogger<ExactGrantsViewModel> logger,
        PermissionGrantManagementService? permissions = null, Func<bool>? uriAdmission = null,
        bool managementView = false, HostId<SessionIdentity>? managementSession = null,
        SessionWorkspaceService? permissionWorkspace = null, FileAccessManagement? fileAccess = null,
        string? managementSessionName = null)
    {
        this.fileAccess = fileAccess;
        this.store = store;
        this.control = control;
        this.access = access;
        this.nativeAdmission = nativeAdmission;
        this.logger = logger;
        this.permissions = permissions ?? new(store);
        this.uriAdmission = uriAdmission ?? (() => false);
        this.managementView = managementView;
        this.managementSession = managementSession;
        this.managementSessionName = managementSessionName ?? "Unnamed conversation";
        this.permissionWorkspace = permissionWorkspace;
        if (managementView) { statusFilter = "Active"; }
        AddUriRuleCommand = new(() => AddUriRuleAsync(), ReportFailure,
            () => CanChangeUriRules && !string.IsNullOrWhiteSpace(UriPatternInput));
        RemoveUriRuleCommand = new(() => RemoveUriRuleAsync(), ReportFailure,
            () => CanConfirmUriRemoval);
        CancelRemovalCommand = new(() => { CancelRemoval(); return Task.CompletedTask; }, ReportFailure, () => !Busy && !disposed);
        ClearUriRulesCommand = new(() => ClearUriRulesAsync(), ReportFailure,
            () => CanChangeUriRules && permissionRecords.Any(record => record is UriPermissionGrant));
        RefreshCommand = new(() => RefreshAsync(), ReportFailure, () => !Busy && !disposed);
        NextCommand = new(() => NextAsync(), ReportFailure, () => !Busy && next is not null && !disposed);
        InspectCommand = new(() => InspectAsync(), ReportFailure, () => !Busy && Selected is not null && !disposed);
        RevokeCommand = new(() => RevokeAsync(), ReportFailure, () => CanRevoke);
        PreviewBatchCommand = new(() => PreviewBatchAsync(), ReportFailure,
            () => !Busy && !disposed && HasExactBatchSelection);
        RevokeBatchCommand = new(() => RevokeBatchAsync(), ReportFailure, () => CanRevokeBatch);
        ReadHistoryCommand = new(() => ReadHistoryAsync(), ReportFailure, () => CanReadHistory);
        NextHistoryCommand = new(() => NextHistoryAsync(), ReportFailure,
            () => CanReadHistory && historyNext is not null);
        ClearFiltersCommand = new(() => { ClearFilters(); return Task.CompletedTask; }, ReportFailure, () => !disposed);
        ClearHistoryFiltersCommand = new(() => { ClearHistoryFilters(); return Task.CompletedTask; }, ReportFailure, () => !disposed);
    }

    public AsyncCommand RefreshCommand { get; }
    public AsyncCommand NextCommand { get; }
    public AsyncCommand InspectCommand { get; }
    public AsyncCommand RevokeCommand { get; }
    public AsyncCommand PreviewBatchCommand { get; }
    public AsyncCommand RevokeBatchCommand { get; }
    public bool BatchReviewed { get => batchReviewed; set { SetProperty(ref batchReviewed, value); NotifyCommands(); } }
    public bool CanRevokeBatch => !disposed && !Busy && (HasBatchReview || HasAutomaticPermission) && batchPreview is not null
        && access.CanControl && nativeAdmission() && batchControlRevision == access.ControlRevision;
    public string BatchInspection => batchPreview is null ? "Select explicit exact IDs in this page (Ctrl/Shift), then preview the complete batch."
        : "Batch preview ID: " + batchPreview.PreviewId.ToString("D") + "; selected records: "
            + batchPreview.Records.Length.ToString(CultureInfo.InvariantCulture) + Environment.NewLine
            + string.Join(Environment.NewLine + Environment.NewLine, batchPreview.Records.Select(Format));

    public void SetBatchSelection(IEnumerable<ExactGrantInspection> selection)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var exact = selection.ToImmutableArray();
        if (exact.Length > ExactGrantPage.MaximumRecords || exact.Distinct().Count() != exact.Length
            || exact.Any(item => !Records.Any(record => ReferenceEquals(record, item))))
        {
            ClearBatch();
            throw new InvalidOperationException("Select unique exact records only from the currently admitted inventory page.");
        }
        selectionVersion++;
        ClearHistory();
        batchSelection = exact;
        ClearBatch();
        preview = null;
        Reviewed = false;
        OnPropertyChanged(nameof(Inspection));
        NotifyCommands();
    }

    private void ClearBatch()
    {
        RetireUriRemoval();
        RetireFileAccessRemovalReview();
        batchPreview = null;
        batchVoiceReviewCurrent = null;
        BatchReviewed = false;
        OnPropertyChanged(nameof(BatchInspection));
    }

    public async Task PreviewBatchAsync(CancellationToken token = default)
    {
        ClearBatch();
        var selection = new ExactGrantBatch(Guid.NewGuid(), batchSelection);
        selection.Validate();
        using var linked = Begin(token);
        var revision = access.ControlRevision;
        var version = selectionVersion;
        var filters = filterVersion;
        try
        {
            var current = await store.PreviewExactGrantBatchAsync(selection, linked.Token);
            RequireCurrent(revision, version, controlRequired: true, linked.Token);
            current.Validate();
            if (!current.Records.SequenceEqual(selection.Records))
            {
                throw new InvalidDataException("The complete batch preview differs from the exact selected inventory.");
            }
            batchPreview = current;
            batchControlRevision = revision;
            batchReviewOrigin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
            Message = "Review EVERY selected exact ID/revision/scope/action/status, then separately confirm this complete batch. Denies future consumes; does not cancel or roll back running work.";
            OnPropertyChanged(nameof(BatchInspection));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && IsRetiredFilter(filters))
        {
            Failed(exception.GetType().Name);
        }
        finally { EndOperation(); }
    }

    public async Task RevokeBatchAsync(CancellationToken token = default)
    {
        if (!CanRevokeBatch) { throw new InvalidOperationException("A current complete exact batch and separate explicit confirmation are required."); }
        using var input = HostActivity.Current is null ? HostActivity.BeginRoot(
            HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request) : null;
        var answer = DecisionAnswer.CaptureHost(batchPreview!.PreviewId, selectionVersion, batchReviewOrigin, true);
        await RevokeBatchAnsweredAsync(answer, static () => true, token);
    }

    public ExactGrantBatch? CaptureBatchVoicePreview() =>
        !Busy && batchPreview is { } exact && IsBatchVoicePreviewCurrent(exact) ? exact : null;

    public bool IsBatchVoicePreviewCurrent(ExactGrantBatch exact) =>
        !disposed && nativeAdmission() && access.CanInspect && access.CanControl
        && batchControlRevision == access.ControlRevision && ReferenceEquals(batchPreview, exact)
        && batchSelection.SequenceEqual(exact.Records);

    public string BatchVoiceReadback(ExactGrantBatch exact)
    {
        if (!IsBatchVoicePreviewCurrent(exact))
        { throw new InvalidOperationException("The complete selected batch must still be current."); }
        var scopes = string.Join(", ", Enum.GetValues<OperationGrantScope>().Select(scope =>
            scope + ": " + exact.Records.Count(item => item.Grant.Scope == scope).ToString(CultureInfo.InvariantCulture)));
        var kinds = string.Join(", ", exact.Records.Select(item => item.Grant.ApprovedProposal.Effect).Distinct().Order());
        return "Revoke the frozen selection of " + exact.Records.Length.ToString(CultureInfo.InvariantCulture)
            + " permission grants. Scopes: " + scopes + ". Action kinds: " + kinds
            + ". Future uses will be denied for the entire batch; running effects are not stopped or rolled back."
            + " Separately say grant batch revocation confirm, or grant batch revocation cancel.";
    }

    public void CompleteBatchVoiceReview(ExactGrantBatch exact, Func<bool> current)
    {
        if (Busy || !IsBatchVoicePreviewCurrent(exact) || !current())
        { throw new InvalidOperationException("The complete spoken batch review changed."); }
        batchVoiceReviewCurrent = current;
        NotifyCommands();
    }

    public void RetireBatchVoiceReview()
    {
        batchVoiceReviewCurrent = null;
        NotifyCommands();
    }

    public Task AnswerBatchVoiceAsync(ExactGrantBatch exact, bool accepted, Func<bool> eligible, CancellationToken token)
    {
        if (Busy || !IsBatchVoicePreviewCurrent(exact) || !eligible()
            || HostActivity.RequireCurrent().Request.Origin != RequestOrigin.ActivatedVoice)
        { throw new InvalidOperationException("The exact spoken batch decision changed."); }
        var answer = DecisionAnswer.CaptureHost(exact.PreviewId, selectionVersion, batchReviewOrigin, accepted);
        if (accepted) { return RevokeBatchAnsweredAsync(answer, eligible, token); }
        ClearBatch();
        Message = "Batch revocation review cancelled. No authority changed.";
        return Task.CompletedTask;
    }

    private async Task RevokeBatchAnsweredAsync(DecisionAnswer answer, Func<bool> eligible, CancellationToken token)
    {
        if (!CanRevokeBatch || answer.DecisionId != batchPreview!.PreviewId || answer.DecisionRevision != selectionVersion)
        { throw new InvalidOperationException("A current reviewed complete batch and exact answer are required."); }
        using var linked = Begin(token);
        var exact = batchPreview!;
        var revision = batchControlRevision;
        var version = selectionVersion;
        var filters = filterVersion;
        bool Admitted() => !disposed && nativeAdmission() && access.CanControl && access.ControlRevision == revision
            && selectionVersion == version && ReferenceEquals(batchPreview, exact) && eligible()
            && (HasBatchReview || HasAutomaticPermission);
        try
        {
            var result = await control.RevokeBatchAnswerAsync(exact, answer, Admitted, linked.Token,
                HasAutomaticPermission ? check => AuditAutomaticControlAsync("grant.revoke-batch", exact, Admitted, check) : null);
            RequireCurrent(revision, version, controlRequired: true, linked.Token);
            ClearBatch();
            batchSelection = [];
            Message = result.Outcome == HostInteractionOutcome.Revoked
                ? "Entire exact reviewed batch committed and read back. Future consumes denied for ALL selected IDs. Running effects: unknown; not cancelled or rolled back. Refresh current authority."
                : "Entire exact batch rejected: a selected record or preview changed. NONE revoked by this batch. Refresh and inspect a new complete selection.";
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && IsRetiredFilter(filters))
        {
            Failed(exception.GetType().Name);
        }
        finally { EndOperation(); }
    }
    public ImmutableArray<ExactGrantInspection> Records
    {
        get => records;
        private set
        {
            SetProperty(ref records, value);
            SetPermissionRecords(value.Select(item => (PermissionGrantRecord)new ExactOperationPermissionGrant(item)).ToImmutableArray());
        }
    }
    public string Message { get => message; private set => SetProperty(ref message, value); }
    public bool Busy { get => busy; private set { SetProperty(ref busy, value); NotifyCommands(); } }
    public bool Reviewed { get => reviewed; set { SetProperty(ref reviewed, value); NotifyCommands(); } }
    public bool CanRevoke => !disposed && !Busy && (Reviewed || HasAutomaticPermission) && preview?.Grant.Status == OperationGrantStatus.Active
        && access.CanControl && nativeAdmission() && previewControlRevision == access.ControlRevision;
    public ExactGrantInspection? Selected
    {
        get => selected;
        set
        {
            if (!SetProperty(ref selected, value)) { return; }
            selectionVersion++;
            ClearHistory();
            ClearBatch();
            preview = null;
            Reviewed = false;
            OnPropertyChanged(nameof(Inspection));
            NotifyCommands();
        }
    }
    public string Inspection => Selected is not null && inspectedHistoryTarget is { } inspected ? Format(inspected)
        : "Select one exact retained ID, then Inspect current record.";

    public Task RefreshAsync(CancellationToken token = default) => ReadPageAsync(null, token);
    public Task NextAsync(CancellationToken token = default) =>
        ReadPageAsync(next ?? throw new InvalidOperationException("No bounded continuation is available."), token);

    private async Task ReadPageAsync(ExactGrantCursor? cursor, CancellationToken token)
    {
        var parsed = ExactGrantQuery.FromInput(ScopeFilter, StatusFilter, ActionIdFilter, OriginatingSessionFilter);
        var query = new ExactGrantQuery(parsed.Scope, managementView && !ShowRetainedHistory
            ? OperationGrantStatus.Active : parsed.Status, parsed.ActionId, parsed.OriginatingSession,
            managementView, managementSession, includeOnceHistory: managementView && ShowRetainedHistory);
        using var linked = Begin(token);
        var revision = access.ControlRevision;
        batchSelection = [];
        ClearBatch();
        Selected = null;
        var version = ++selectionVersion;
        var filters = filterVersion;
        preview = null;
        ClearHistory();
        Reviewed = false;
        Records = [];
        next = null;
        try
        {
            var inventory = await permissions.ReadAsync(query, cursor, linked.Token);
            RequireCurrent(revision, version, controlRequired: false, linked.Token);
            automaticPermission = null;
            var permissionSession = managementSession ?? permissionWorkspace?.PermissionControlTarget?.Authority.SessionId;
            if (permissionSession is { } subject && permissionWorkspace is { SupportsSessionPermission: true })
            {
                using var observation = HostActivity.HasScope ? null : HostActivity.BeginRoot(
                    new(new(Guid.NewGuid()), subject, new(Guid.NewGuid()), RequestOrigin.LocalUi),
                    HostActivityLayer.Application, HostOperation.Storage);
                var policy = await permissionWorkspace.ReadSessionPermissionAsync(subject, linked.Token);
                RequireCurrent(revision, version, controlRequired: false, linked.Token);
                if (policy.Level == SessionPermissionLevel.ApproveAll) { automaticPermission = policy; }
            }
            var page = inventory.ExactPage;
            Records = page.Records;
            SetPermissionRecords(inventory.Grants);
            next = page.Next;
            DescribeInventory(page);
            Message = page.Next is not null
                ? (PermissionRows.IsEmpty ? "No matches on this page. Choose Next page to check more saved records."
                    : "More saved records may match. Choose Next page to check.")
                : inventory.MoreFileAccessRules ? "Only the first 50 file-access rules are shown."
                : PermissionRows.IsEmpty ? (cursor is null ? "No saved permissions match this view."
                    : "No matches on this last page. Choose Refresh to return to the first page.")
                : "No more saved records in this view.";
            if (page.Next is not null && inventory.MoreFileAccessRules)
            { Message += " Only the first 50 file-access rules are shown."; }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && IsRetiredFilter(filters))
        {
            Failed(exception.GetType().Name);
        }
        finally { EndOperation(); }
    }

    public Task InspectAsync(CancellationToken token = default) => InspectAsync(false, token);

    private async Task InspectAsync(bool forRemoval, CancellationToken token)
    {
        ClearBatch();
        ClearHistory();
        var target = Selected ?? throw new InvalidOperationException("Select one exact ID first.");
        using var linked = Begin(token);
        var revision = access.ControlRevision;
        var version = selectionVersion;
        var filters = filterVersion;
        preview = null;
        Reviewed = false;
        OnPropertyChanged(nameof(Inspection));
        try
        {
            var current = await store.InspectExactGrantAsync(target.Grant.Id, linked.Token);
            RequireCurrent(revision, version, controlRequired: false, linked.Token);
            if (forRemoval && (current is null || current != target))
            {
                Message = "This permission changed or is no longer available. Refresh before reviewing removal.";
                return;
            }
            preview = current;
            inspectedHistoryTarget = current;
            historyControlRevision = revision;
            historyAdmissionId = Guid.NewGuid();
            previewControlRevision = revision;
            Message = current is null ? "This saved permission is unavailable. Refresh to see the current list."
                : forRemoval ? "Check the permission before confirming removal."
                : "Showing the saved record. This doesn't tell you whether the permission applies now.";
            OnPropertyChanged(nameof(Inspection));
            NotifyCommands();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && IsRetiredFilter(filters))
        {
            Failed(exception.GetType().Name);
        }
        finally { EndOperation(); }
    }

    public async Task RevokeAsync(CancellationToken token = default)
    {
        if (!CanRevoke) { throw new InvalidOperationException("Current exact active inspection and explicit native confirmation are required."); }
        await RevokeReviewedAsync(false, static () => true, token);
    }

    public ExactGrantInspection? CaptureVoicePreview() =>
        !Busy && preview is { } exact && IsVoicePreviewCurrent(exact) ? exact : null;

    public bool IsVoicePreviewCurrent(ExactGrantInspection exact) =>
        !disposed && nativeAdmission() && access.CanInspect && access.CanControl
        && previewControlRevision == access.ControlRevision
        && Selected is { } selected && selected.Grant.Id == exact.Grant.Id && ReferenceEquals(preview, exact)
        && exact.Grant.Status == OperationGrantStatus.Active && batchPreview is null && batchSelection.IsEmpty;

    public string VoiceReadback(ExactGrantInspection exact)
    {
        if (!IsVoicePreviewCurrent(exact))
        { throw new InvalidOperationException("One current inspected active grant is required; batch control stays native."); }
        return Format(exact) + Environment.NewLine
            + (exact.Grant.Scope == OperationGrantScope.Perpetual
                ? "Always: no automatic expiry. The original proposal deadline is not grant expiry."
                : exact.Grant.Scope == OperationGrantScope.Session
                    ? "This session: only the original active session generation."
                    : "Once: one consume only.")
            + " Revoke only this exact grant? Separately say grant revocation confirm, or grant revocation cancel.";
    }

    public Task RevokeVoiceAsync(ExactGrantInspection exact, Func<bool> eligible, CancellationToken token)
    {
        if (Busy || !IsVoicePreviewCurrent(exact) || !eligible())
        { throw new InvalidOperationException("The exact spoken grant review changed; no revocation was admitted."); }
        return RevokeReviewedAsync(true, eligible, token);
    }

    private async Task RevokeReviewedAsync(bool voice, Func<bool> eligible, CancellationToken token)
    {
        using var linked = Begin(token);
        var exact = preview!;
        var revision = previewControlRevision;
        var version = selectionVersion;
        var filters = filterVersion;
        bool Admitted() => !disposed && nativeAdmission() && access.CanControl && access.ControlRevision == revision
            && selectionVersion == version && ReferenceEquals(preview, exact) && eligible()
            && (voice || Reviewed || HasAutomaticPermission);
        try
        {
            var decision = voice ? await control.RevokeVoiceAsync(exact, Admitted, linked.Token)
                : await control.RevokeAsync(exact, Admitted, linked.Token,
                    HasAutomaticPermission ? check => AuditAutomaticControlAsync("grant.revoke", exact, Admitted, check) : null);
            RequireCurrent(revision, version, controlRequired: true, linked.Token);
            preview = null;
            ClearHistory();
            Reviewed = false;
            Message = decision.Outcome == HostInteractionOutcome.Revoked
                ? "Exact revocation committed and read back. Subsequent consumes denied. Already-running work: unknown; not stopped or rolled back. Refresh to inspect retained state."
                : "Exact preview is stale, missing or already terminal. No new revocation applied. Refresh and inspect current authority.";
            OnPropertyChanged(nameof(Inspection));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && IsRetiredFilter(filters))
        {
            Failed(exception.GetType().Name);
        }
        finally { EndOperation(); }
    }

    private async Task AuditAutomaticControlAsync<T>(string action, T exact, Func<bool> admitted, CancellationToken token)
    {
        if (!HasAutomaticPermission) { return; }
        var policy = automaticPermission!;
        var workspace = permissionWorkspace!;
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(exact)));
        await workspace.RecordAutomaticControlApprovalAsync(policy, action, digest, "grant-management-control", admitted, token);
        if (!admitted() || await workspace.ReadSessionPermissionAsync(policy.SessionId, token) != policy)
        { throw new InvalidOperationException("The exact automatic grant-control policy changed before mutation."); }
    }

    private CancellationTokenSource Begin(CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Busy || !access.CanInspect || !nativeAdmission())
        {
            throw new InvalidOperationException("Exact-grant ownership/privacy inspection is unavailable or busy.");
        }
        token.ThrowIfCancellationRequested();
        Busy = true;
        currentOperation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        return currentOperation;
    }

    private void RequireCurrent(long revision, long version, bool controlRequired, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!nativeAdmission() || !access.CanInspect || access.ControlRevision != revision
            || version != selectionVersion || controlRequired && !access.CanControl)
        {
            throw new InvalidOperationException("Exact selection, ownership, privacy or control lifetime changed; no late output is presented.");
        }
    }

    public void ReportFailure(Exception exception)
    {
        using var activity = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Recovery, RequestOrigin.LocalUi);
        Failed(exception.GetType().Name);
        activity.Complete(HostOperationOutcome.Failed);
        if (disposed) { return; }
        ClearBatch();
        batchSelection = [];
        selectionVersion++;
        preview = null;
        ClearHistory();
        Reviewed = false;
        Records = [];
        next = null;
        Message = "The permission-grant operation could not be confirmed. No success or rollback is claimed. Close and reopen the grant review, then refresh and inspect the current grant before making another change.";
        OnPropertyChanged(nameof(Inspection));
    }

    public void SynchronizeAuthority()
    {
        if (fileAccessReview is { } fileReview && !IsFileAccessRemovalCurrent(fileReview))
        { RetireFileAccessRemovalReview(); }
        if (uriRemoval is not null && !CanConfirmUriRemoval && !Busy) { RetireUriRemoval(); }
        if (inspectedHistoryTarget is not null && (!nativeAdmission() || !access.CanInspect
            || historyControlRevision != access.ControlRevision))
        {
            selectionVersion++;
            preview = null;
            Reviewed = false;
            ClearHistory();
            OnPropertyChanged(nameof(Inspection));
        }
        if (batchPreview is not null && (!nativeAdmission() || !access.CanControl
            || !access.CanInspect || batchControlRevision != access.ControlRevision))
        {
            selectionVersion++;
            ClearBatch();
            batchSelection = [];
        }
    }

    public void RetirePresentation()
    {
        if (disposed) { return; }
        FiltersChanged();
        UriPatternInput = string.Empty;
        Message = "Permission presentation ended. Prior results, source bodies and confirmations retired. Refresh before a new inspection.";
    }

    private void NotifyCommands()
    {
        NotifyFileAccessRemoval();
        RefreshCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        InspectCommand.NotifyCanExecuteChanged();
        RevokeCommand.NotifyCanExecuteChanged();
        PreviewBatchCommand.NotifyCanExecuteChanged();
        RevokeBatchCommand.NotifyCanExecuteChanged();
        ReadHistoryCommand.NotifyCanExecuteChanged();
        NextHistoryCommand.NotifyCanExecuteChanged();
        ClearFiltersCommand.NotifyCanExecuteChanged();
        ClearHistoryFiltersCommand.NotifyCanExecuteChanged();
        CancelRemovalCommand.NotifyCanExecuteChanged();
        NotifyPermissionCommands();
        OnPropertyChanged(nameof(CanRevoke));
        OnPropertyChanged(nameof(CanRevokeBatch));
        OnPropertyChanged(nameof(HasInspection));
        OnPropertyChanged(nameof(HasActiveInspection));
        OnPropertyChanged(nameof(InspectionOverview));
        OnPropertyChanged(nameof(HasBatchInspection));
        OnPropertyChanged(nameof(BatchOverview));
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        selectionVersion++;
        lifetime.Cancel();
        lifetime.Dispose();
        selected = preview = null;
        ClearHistory();
        ClearBatch();
        batchSelection = [];
        next = null;
        scopeFilter = statusFilter = "Any";
        actionIdFilter = originatingSessionFilter = string.Empty;
        historyOutcomeFilter = "Any";
        historyInitiatorFilter = "Any";
        historyReasonCodeFilter = string.Empty;
        historyRetentionFilter = "Any";
        historyCommittedFromUtc = historyCommittedUntilUtc = historyDueFromUtc = historyDueUntilUtc = string.Empty;
        historyAuditCorrelationId = historyApprovalId = string.Empty;
        historySessionId = historyRequestId = historyTaskId = string.Empty;
        historyApprovalFilter = "Any";
        ClearHistoryCollateralInputs();
        InventorySummary = "Closed. No retained query metadata or late private output is admitted.";
        OnPropertyChanged(nameof(ScopeFilter));
        OnPropertyChanged(nameof(StatusFilter));
        OnPropertyChanged(nameof(ActionIdFilter));
        OnPropertyChanged(nameof(OriginatingSessionFilter));
        OnPropertyChanged(nameof(HistoryOutcomeFilter));
        OnPropertyChanged(nameof(HistoryInitiatorFilter));
        OnPropertyChanged(nameof(HistoryReasonCodeFilter));
        OnPropertyChanged(nameof(HistoryRetentionFilter));
        OnPropertyChanged(nameof(HistoryCommittedFromUtc));
        OnPropertyChanged(nameof(HistoryCommittedUntilUtc));
        OnPropertyChanged(nameof(HistoryDueFromUtc));
        OnPropertyChanged(nameof(HistoryDueUntilUtc));
        OnPropertyChanged(nameof(HistoryAuditCorrelationId));
        OnPropertyChanged(nameof(HistoryApprovalFilter));
        OnPropertyChanged(nameof(HistoryApprovalId));
        OnPropertyChanged(nameof(HistorySessionId));
        OnPropertyChanged(nameof(HistoryRequestId));
        OnPropertyChanged(nameof(HistoryTaskId));
        Records = [];
        uriPatternInput = string.Empty;
        OnPropertyChanged(nameof(UriPatternInput));
        Reviewed = false;
        Message = "Closed. No late private output is admitted.";
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(Inspection));
    }

    private static string Format(ExactGrantInspection item)
    {
        var grant = item.Grant;
        grant.Validate();
        var proposal = grant.ApprovedProposal;
        var binding = proposal.Binding;
        var text = new StringBuilder()
            .AppendLine("Approval ID: " + grant.Id.Value.ToString("D") + "; revision: " + grant.Revision.Value.ToString(CultureInfo.InvariantCulture))
            .AppendLine("Stored status: " + grant.Status + "; scope: " + grant.Scope)
            .AppendLine("Capability/action: " + binding.ActionId + "; source: " + binding.SourcePartition + "; skill: " + binding.SkillId)
            .AppendLine("Target artefact type: " + (binding.Target?.Kind.ToString() ?? "Unknown")
                + "; artefact scope: " + (binding.Target?.Scope?.ToString() ?? "Unknown") + " (not grant lifetime)")
            .AppendLine("Stored effect classification: " + proposal.Effect + " (not an effect receipt)")
            .AppendLine("Original session: " + proposal.Request.SessionId.Value.ToString("D") + "; approved generation: " + grant.SessionGeneration.Value.ToString(CultureInfo.InvariantCulture))
            .AppendLine("Origin session observation: " + (item.OriginSession is null ? "unavailable"
                : item.OriginSessionRemoved ? "removed" : item.OriginSession.IsActive ? "Active" : "Done")
                + "; current retained generation: " + (item.OriginSession?.Generation.Value.ToString(CultureInfo.InvariantCulture) ?? "unavailable"))
            .AppendLine("Creator channel: " + grant.CreatorChannel + "; created: " + LocalTimeDisplay.Format(grant.CreatedAt))
            .AppendLine("Use count: " + grant.UseCount.ToString(CultureInfo.InvariantCulture)
                + "; last use: " + (grant.LastUsedAt is { } lastUsed ? LocalTimeDisplay.Format(lastUsed) : "not recorded"))
            .AppendLine("Revocation reason: " + (grant.RevocationReason ?? "not recorded"))
            .AppendLine("Policy revision: " + binding.PolicyRevision.Value.ToString(CultureInfo.InvariantCulture))
            .AppendLine("Definition SHA-256: " + binding.DefinitionDigest)
            .AppendLine("Declared resources SHA-256: " + binding.DeclaredResourceDigest)
            .AppendLine("Tracked content SHA-256: " + binding.TrackedContentDigest)
            .AppendLine("Implementation SHA-256: " + binding.ImplementationDigest)
            .AppendLine("Invocation SHA-256: " + binding.InvocationDigest)
            .AppendLine("Resolved resources SHA-256: " + binding.ResourceDigest)
            .AppendLine("Identity SHA-256: " + binding.IdentityDigest)
            .AppendLine("Destination SHA-256: " + binding.DestinationDigest)
            .AppendLine("Transformation SHA-256: " + binding.TransformationDigest)
            .AppendLine("Original proposal ID: " + proposal.ProposalId.Value.ToString("D") + "; revision: " + proposal.Revision.Value.ToString(CultureInfo.InvariantCulture))
            .AppendLine("Original proposal deadline (not Perpetual expiry): " + LocalTimeDisplay.Format(proposal.ExpiresAt))
            .Append(Disclosure).ToString();
        return text;
    }
}