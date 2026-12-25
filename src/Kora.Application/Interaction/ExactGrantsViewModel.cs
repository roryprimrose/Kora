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
    private HostId<ApprovalIdentity>? currentFilePage;
    private HostId<ApprovalIdentity>? nextFilePage;
    private ExactGrantInspection? selected;
    private ExactGrantInspection? preview;
    private string message = "Choose Refresh to read saved permissions from this device.";
    private string? conversationReceipt;
    private ImmutableArray<ExactGrantInspection> batchSelection = [];
    private ExactGrantBatch? batchPreview;
    private bool batchReviewed;
    private long batchControlRevision;
    private RequestOrigin batchReviewOrigin;
    private Func<bool>? batchVoiceReviewCurrent;
    private bool HasBatchReview => BatchReviewed || batchVoiceReviewCurrent?.Invoke() == true;
    private bool HasNativeBatchReview => HasBatchInspection && access.CanInspect
        && (batchReviewOrigin == RequestOrigin.LocalUi && ShowBatchAction || batchVoiceReviewCurrent?.Invoke() == true);
    private readonly SessionWorkspaceService? permissionWorkspace;
    private SessionPermissionPolicy? automaticPermission;
    private SessionPermissionLevel? approvalLevel;
    private bool HasAutomaticPermission => automaticPermission is { } policy
        && (managementSession ?? permissionWorkspace!.PermissionControlTarget?.Authority.SessionId) == policy.SessionId;

    public ExactGrantsViewModel(IExactGrantStore store, ExactGrantControlAdmission control,
        ISessionWorkspaceAccess access, Func<bool> nativeAdmission, ILogger<ExactGrantsViewModel> logger,
        PermissionGrantManagementService? permissions = null, Func<bool>? uriAdmission = null,
        bool managementView = false, HostId<SessionIdentity>? managementSession = null,
        SessionWorkspaceService? permissionWorkspace = null, FileAccessManagement? fileAccess = null,
        string? managementSessionName = null, Func<string?>? uriBlocker = null)
    {
        this.fileAccess = fileAccess;
        this.store = store;
        this.control = control;
        this.access = access;
        this.nativeAdmission = nativeAdmission;
        this.logger = logger;
        this.permissions = permissions ?? new(store);
        this.uriAdmission = uriAdmission ?? (() => false);
        this.uriBlocker = uriBlocker;
        this.managementView = managementView;
        permissionType = PermissionTypes[0];
        Websites = PermissionTypes.Single(choice => choice.Label is "Websites");
        var websiteIndex = PermissionTypes.IndexOf(Websites);
        SectionsBeforeWebsites = PermissionTypes[1..websiteIndex];
        SectionsAfterWebsites = PermissionTypes[(websiteIndex + 1)..];
        this.managementSession = managementSession;
        this.managementSessionName = managementSessionName ?? "Unnamed conversation";
        this.permissionWorkspace = permissionWorkspace;
        if (managementView) { statusFilter = "Active"; }
        AddUriRuleCommand = new(() => AddUriRuleAsync(), ReportFailure,
            () => CanChangeUriRules && !HasWebsiteRuleError && !string.IsNullOrWhiteSpace(UriPatternInput));
        RemoveUriRuleCommand = new(() => RemoveUriRuleAsync(), ReportFailure,
            () => CanConfirmUriRemoval);
        CancelRemovalCommand = new(() => { CancelRemoval(); return Task.CompletedTask; }, ReportFailure, () => !Busy && !disposed);
        ClearUriRulesCommand = new(() => ClearUriRulesAsync(), ReportFailure,
            () => CanChangeUriRules && permissionRecords.Any(record => record is UriPermissionGrant));
        RefreshCommand = new(() => RefreshAsync(), ReportInventoryFailure, () => !Busy && !disposed);
        NextCommand = new(() => NextAsync(), ReportInventoryFailure, () => !Busy && HasNextPage && !disposed);
        InspectCommand = new(() => InspectAsync(), ReportFailure, () => !Busy && Selected is not null && !disposed);
        RevokeCommand = new(() => RevokeAsync(), ReportFailure, () => CanRevoke);
        PreviewBatchCommand = new(() => PreviewBatchAsync(), ReportFailure,
            () => !Busy && !disposed && HasExactBatchSelection);
        RevokeBatchCommand = new(() => RevokeBatchAsync(), ReportFailure, () => CanRevokeBatch);
        ConfirmBatchRemovalCommand = new(() => ConfirmBatchRemovalAsync(CancellationToken.None), ReportFailure,
            () => !HostActivity.HasScope && HasNativeBatchReview && BatchIsCurrent);
        ReadHistoryCommand = new(() => ReadHistoryAsync(), ReportFailure, () => CanReadHistory);
        NextHistoryCommand = new(() => NextHistoryAsync(), ReportFailure,
            () => CanReadHistory && historyNext is not null);
        ClearFiltersCommand = new(() => { ClearFilters(); return Task.CompletedTask; }, ReportFailure, () => !disposed);
        ClearHistoryFiltersCommand = new(() => { ClearHistoryFilters(); return Task.CompletedTask; }, ReportFailure,
            () => !disposed && !managementView);
    }

    public AsyncCommand RefreshCommand { get; }
    public AsyncCommand NextCommand { get; }
    public AsyncCommand InspectCommand { get; }
    public AsyncCommand RevokeCommand { get; }
    public AsyncCommand PreviewBatchCommand { get; }
    public AsyncCommand RevokeBatchCommand { get; }
    public AsyncCommand ConfirmBatchRemovalCommand { get; }
    public bool BatchReviewed { get => batchReviewed; set { SetProperty(ref batchReviewed, value); NotifyCommands(); } }
    public bool CanRevokeBatch => (HasBatchReview || HasAutomaticPermission) && BatchIsCurrent;
    private bool BatchIsCurrent => !disposed && !Busy && batchPreview is not null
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
            if (!current.Records.SequenceEqual(selection.Records)
                || !current.Records.Select(item => item.Grant.ApprovedProposal.Binding.Target)
                    .SequenceEqual(selection.Records.Select(item => item.Grant.ApprovedProposal.Binding.Target)))
            {
                throw new InvalidDataException("The complete batch preview differs from the exact selected inventory.");
            }
            batchPreview = current;
            batchControlRevision = revision;
            batchReviewOrigin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
            Message = "Check every permission and its scope before choosing Remove listed permissions.";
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

    private async Task ConfirmBatchRemovalAsync(CancellationToken token)
    {
        if (HostActivity.HasScope || !HasNativeBatchReview || !BatchIsCurrent)
        { throw new InvalidOperationException("Review the current selection before removing permissions."); }
        using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var answer = DecisionAnswer.CaptureHost(batchPreview!.PreviewId, selectionVersion, batchReviewOrigin, true);
        await RevokeBatchAnsweredAsync(answer, static () => true, token, nativeConfirmation: true);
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

    private async Task RevokeBatchAnsweredAsync(DecisionAnswer answer, Func<bool> eligible, CancellationToken token,
        bool nativeConfirmation = false)
    {
        bool ReviewedBatch() => nativeConfirmation ? HasNativeBatchReview : HasBatchReview || HasAutomaticPermission;
        if (!BatchIsCurrent || !ReviewedBatch() || answer.DecisionId != batchPreview!.PreviewId || answer.DecisionRevision != selectionVersion)
        { throw new InvalidOperationException("A current reviewed complete batch and exact answer are required."); }
        using var linked = Begin(token);
        var exact = batchPreview!;
        var revision = batchControlRevision;
        var version = selectionVersion;
        var filters = filterVersion;
        bool Admitted() => !disposed && nativeAdmission() && access.CanControl && access.ControlRevision == revision
            && selectionVersion == version && ReferenceEquals(batchPreview, exact) && eligible()
            && ReviewedBatch();
        try
        {
            var result = await control.RevokeBatchAnswerAsync(exact, answer, Admitted, linked.Token,
                HasAutomaticPermission ? check => AuditAutomaticControlAsync("grant.revoke-batch", exact, Admitted, check) : null);
            RequireCurrent(revision, version, controlRequired: true, linked.Token);
            ClearBatch();
            batchSelection = [];
            if (managementView)
            {
                RetireChangedPage();
                Message = result.Outcome == HostInteractionOutcome.Revoked
                    ? "Removed all listed permissions and verified the change. Running work isn't stopped or undone. Choose Refresh to reload the list."
                    : "A selected permission changed. None were removed. Choose Refresh and review the selection again.";
            }
            else
            {
                Message = result.Outcome == HostInteractionOutcome.Revoked
                    ? "Entire exact reviewed batch committed and read back. Future consumes denied for ALL selected IDs. Running effects: unknown; not cancelled or rolled back. Refresh current authority."
                    : "Entire exact batch rejected: a selected record or preview changed. NONE revoked by this batch. Refresh and inspect a new complete selection.";
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && IsRetiredFilter(filters))
        {
            Failed(exception.GetType().Name);
        }
        finally { EndOperation(); }
    }
    public int InventoryPage
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(HasPages));
                OnPropertyChanged(nameof(HasNextPage));
                OnPropertyChanged(nameof(ShowConversationRefresh));
            }
        }
    }
    public bool HasPages => InventoryPage > 1 || HasNextPage;
    public bool HasNextPage => InventoryPage > 0 && (next is not null || nextFilePage is not null);
    public bool ShowConversationRefresh => !Busy && InventoryPage != 1;
    public ImmutableArray<ExactGrantInspection> Records => records;

    private void ClearInventory()
    {
        currentFilePage = nextFilePage = null;
        InventoryPage = 0;
        SetApprovalLevel(null);
        SetProperty(ref records, [], nameof(Records));
        SetPermissionRecords([]);
    }

    private void SetApprovalLevel(SessionPermissionLevel? level)
    {
        if (approvalLevel == level) { return; }
        approvalLevel = level;
        OnPropertyChanged(nameof(ApprovalSummary));
        OnPropertyChanged(nameof(HasApprovalSummary));
    }

    /// <summary>What this conversation's approval level does with the permissions listed beside it.</summary>
    public string ApprovalSummary => approvalLevel switch
    {
        SessionPermissionLevel.ReviewAll =>
            "Approval level: Review all. Kora uses these permissions and asks you before anything they don't cover.",
        SessionPermissionLevel.ModelReview =>
            "Approval level: Model review. Kora uses these permissions. Anything they don't cover needs a separate safety check to approve it; otherwise Kora asks you.",
        SessionPermissionLevel.ApproveAll =>
            "Approval level: Approve all. Eligible actions run without asking and each one is recorded. "
            + "Kora still asks before running a script it wrote, and sign-in, microphone permission and built-in safety limits still apply.",
        _ => string.Empty,
    };
    public bool HasApprovalSummary => approvalLevel is not null;
    public string Message { get => message; private set => SetProperty(ref message, value); }
    public bool Busy
    {
        get => busy;
        private set
        {
            SetProperty(ref busy, value);
            OnPropertyChanged(nameof(ShowConversationRefresh));
            NotifyCommands();
        }
    }
    public bool Reviewed { get => reviewed; set { SetProperty(ref reviewed, value); NotifyCommands(); } }
    public bool CanRevoke => !disposed && !Busy && (Reviewed || HasAutomaticPermission || HasRemovalReview) && HasActiveInspection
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

    public async Task RefreshConversationAsync(CancellationToken token)
    {
        if (!IsConversation) { throw new InvalidOperationException("Only an open conversation can receive permission changes."); }
        var notice = HasRemovalReview || HasFileAccessRemoval
            ? "Permissions changed. Review the permission again before removing it." : conversationReceipt;
        await RefreshAsync(token);
        if (notice is not null && !disposed && nativeAdmission() && access.CanInspect && InventoryPage > 0)
        { Message = HasNextPage ? notice + " " + Message : notice; }
    }
    public Task NextAsync(CancellationToken token = default) => HasNextPage
        ? ReadPageAsync(next, token, nextFilePage)
        : throw new InvalidOperationException("No bounded continuation is available.");

    private async Task ReadPageAsync(ExactGrantCursor? cursor, CancellationToken token, HostId<ApprovalIdentity>? afterFileRule = null)
    {
        var parsed = ExactGrantQuery.FromInput(ScopeFilter, StatusFilter, ActionIdFilter, OriginatingSessionFilter);
        var query = new ExactGrantQuery(IsConversation && parsed.Scope is null ? OperationGrantScope.Session : parsed.Scope,
            managementView ? OperationGrantStatus.Active : parsed.Status,
            parsed.ActionId, parsed.OriginatingSession, managementView, managementSession);
        using var linked = Begin(token);
        conversationReceipt = null;
        var first = cursor is null && afterFileRule is null;
        var requestedPage = first ? 1 : checked(InventoryPage + 1);
        var preferred = permissionType;
        var revision = access.ControlRevision;
        batchSelection = [];
        ClearBatch();
        Selected = null;
        var version = ++selectionVersion;
        var filters = filterVersion;
        preview = null;
        ClearHistory();
        Reviewed = false;
        ClearInventory();
        next = null;
        Message = "Reading saved permissions…";
        try
        {
            var inventory = await permissions.ReadAsync(query, cursor, linked.Token, afterFileRule);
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
                if (IsConversation) { SetApprovalLevel(policy.Level); }
            }
            var page = inventory.ExactPage;
            SetProperty(ref records, page.Records, nameof(Records));
            SetPermissionRecords(inventory.Grants, preferred);
            next = page.Next;
            currentFilePage = afterFileRule;
            nextFilePage = inventory.NextFileRule;
            InventoryPage = requestedPage;
            DescribeInventory(page);
            verifiedEmpty = managementView && inventory.Grants.IsEmpty && first && !HasNextPage
                && parsed.Scope is null && query.ActionId is null && query.OriginatingSession is null;
            pageStatus = HasNextPage
                ? (inventory.Grants.IsEmpty ? "Choose Next page to check more saved records."
                    : "More saved records may match. Choose Next page to check.")
                : inventory.Grants.IsEmpty ? (first ? "No saved permissions match this view."
                    : "No matches on this last page. Choose Refresh to return to the first page.")
                : "No more saved records in this view.";
            ShowPageStatus();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && IsRetiredFilter(filters))
        {
            Failed(exception.GetType().Name);
        }
        finally { EndOperation(); }
    }

    public Task InspectAsync(CancellationToken token = default) => InspectAsync(null, token);

    private async Task InspectAsync(PermissionGrantRow? removal, CancellationToken token)
    {
        var forRemoval = removal is not null;
        ClearBatch();
        ClearHistory();
        if (removal is not null && !CanReviewRowRemoval(removal))
        { throw new InvalidOperationException("The selected permission changed before inspection."); }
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
            RequireCurrent(revision, version, controlRequired: forRemoval, linked.Token);
            if (managementView && (current != target || current.Grant.ApprovedProposal.Binding.Target != target.Grant.ApprovedProposal.Binding.Target))
            {
                RetireChangedPage();
                Message = "This permission changed or ended. Choose Refresh to check the current list.";
                return;
            }
            if (forRemoval && (!ReferenceEquals(removal, SelectedPermission) || current is null || current != target
                || current.Grant.ApprovedProposal.Binding.Target != target.Grant.ApprovedProposal.Binding.Target))
            {
                Message = "This permission changed or is no longer available. Refresh before reviewing removal.";
                return;
            }
            removalRequested = forRemoval;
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
            && (voice || Reviewed || HasAutomaticPermission || HasRemovalReview && access.CanInspect);
        try
        {
            var decision = voice ? await control.RevokeVoiceAsync(exact, Admitted, linked.Token)
                : await control.RevokeAsync(exact, Admitted, linked.Token,
                    HasAutomaticPermission ? check => AuditAutomaticControlAsync("grant.revoke", exact, Admitted, check) : null);
            RequireCurrent(revision, version, controlRequired: true, linked.Token);
            preview = null;
            ClearHistory();
            Reviewed = false;
            if (managementView)
            {
                RetireChangedPage();
                var result = decision.Outcome == HostInteractionOutcome.Revoked
                    ? "Permission removed and verified. Running work isn't stopped or undone."
                    : "This permission changed or ended. Nothing was removed.";
                if (IsConversation) { conversationReceipt = result; }
                Message = result + (decision.Outcome == HostInteractionOutcome.Revoked
                    ? " Choose Refresh to reload the list." : " Choose Refresh to check the current list.");
            }
            else
            {
                Message = decision.Outcome == HostInteractionOutcome.Revoked
                    ? "Exact revocation committed and read back. Subsequent consumes denied. Already-running work: unknown; not stopped or rolled back. Refresh to inspect retained state."
                    : "Exact preview is stale, missing or already terminal. No new revocation applied. Refresh and inspect current authority.";
            }
            OnPropertyChanged(nameof(Inspection));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && IsRetiredFilter(filters))
        {
            Failed(exception.GetType().Name);
        }
        finally { EndOperation(); }
    }

    private void RetireChangedPage()
    {
        next = null;
        Selected = null;
        ClearInventory();
        InventorySummary = "Choose Refresh to read the current permissions.";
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

    public void ReportInventoryFailure(Exception exception) => ReportFailure(exception, reading: true);

    public void ReportFailure(Exception exception) => ReportFailure(exception, reading: false);

    private void ReportFailure(Exception exception, bool reading)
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
        ClearInventory();
        next = null;
        if (!managementView)
        {
            Message = "The permission-grant operation could not be confirmed. No success or rollback is claimed. Close and reopen the grant review, then refresh and inspect the current grant before making another change.";
        }
        else if (reading)
        {
            Message = !access.CanInspect || !nativeAdmission()
                ? "Permissions are private. Reopen Permissions when Kora can show private information."
                : "Kora couldn't read the saved permissions. Choose Refresh to reload the list.";
        }
        else
        {
            Message = "Kora couldn't verify the saved permissions. A change may have been saved. Choose Refresh and check the list before making another change.";
            if (IsConversation) { conversationReceipt = "A change may have been saved. Check the list before making another change."; }
        }
        OnPropertyChanged(nameof(Inspection));
    }

    public event EventHandler? PermissionAccessChanged;

    public void SynchronizeAuthority()
    {
        if (disposed) { return; }
        PermissionAccessChanged?.Invoke(this, EventArgs.Empty);
        if (EditingWebsiteRule && !HasWebsiteAuthority)
        { CancelWebsiteRule(); }
        if (fileAccessReview is { } fileReview && !IsFileAccessRemovalCurrent(fileReview))
        { RetireFileAccessRemovalReview(); }
        if (uriRemoval is not null && (!HasWebsiteAuthority || !Busy && !CanConfirmUriRemoval)) { RetireUriRemoval(); }
        NotifyWebsiteCommands();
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
        conversationReceipt = null;
        FiltersChanged();
        ClearPageSearch();
        UriPatternInput = string.Empty;
        Message = managementView ? "Kora hid the private list when you left Permissions. Choose Refresh to see it again."
            : "Permission presentation ended. Prior results, source bodies and confirmations retired. Refresh before a new inspection.";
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
        ConfirmBatchRemovalCommand.NotifyCanExecuteChanged();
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
        OnPropertyChanged(nameof(HasRemovalReview));
        OnPropertyChanged(nameof(InspectionOverview));
        OnPropertyChanged(nameof(InspectionLimits));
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
        OnPropertyChanged(nameof(SelectedHistoryInitiator));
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
        ClearInventory();
        ClearPageSearch();
        uriPatternInput = string.Empty;
        EditingWebsiteRule = false;
        WebsiteRuleError = string.Empty;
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