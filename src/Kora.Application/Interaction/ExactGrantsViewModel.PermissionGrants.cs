using System.Collections.Immutable;

using Kora.Application.Infrastructure;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.Interaction;

public sealed partial class ExactGrantsViewModel
{
    private readonly PermissionGrantManagementService permissions;
    private readonly Func<bool> uriAdmission;
    private readonly bool managementView;
    private readonly HostId<SessionIdentity>? managementSession;
    private readonly string managementSessionName;
    private bool showRetainedHistory;
    private ImmutableArray<PermissionGrantRecord> permissionRecords = [];
    private ImmutableArray<PermissionGrantRow> permissionRows = [];
    private PermissionGrantRow? selectedPermission;
    private int permissionSelectionCount;
    private string uriPatternInput = string.Empty;
    private UriPermissionGrant? uriRemoval;
    private long uriRemovalRevision;
    private long uriRemovalSelection;

    public ImmutableArray<PermissionGrantRow> PermissionRows => permissionRows;
    public bool ShowRetainedHistory
    {
        get => showRetainedHistory;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!SetProperty(ref showRetainedHistory, value)) { return; }
            statusFilter = value || !managementView ? "Any" : "Active";
            OnPropertyChanged(nameof(StatusFilter));
            OnPropertyChanged(nameof(CanFilterStoredStatus));
            FiltersChanged();
        }
    }
    public bool CanFilterStoredStatus => !managementView || ShowRetainedHistory;
    private const string DeviceScope = "Across conversations on this device";
    private string ConversationScope => "Only in " + managementSessionName;
    public string PermissionContext => !managementView ? "Retained grant inventory"
        : managementSession is not null ? ConversationScope : DeviceScope;
    public bool HasInspection => inspectedHistoryTarget is not null;
    public bool HasExactSelection => Selected is not null && permissionSelectionCount == 1;
    public bool HasExactBatchSelection => !batchSelection.IsEmpty && batchSelection.All(item => item.Grant.Status == OperationGrantStatus.Active);
    public bool HasFileAccessRemovalSelection => !fileAccessSelection.IsEmpty && fileAccess is not null;
    public bool CanManageWebsiteRules => permissions.CanManageUriRules;
    public bool HasBatchInspection => batchPreview is not null;
    public bool HasActiveInspection => preview?.Grant.Status == OperationGrantStatus.Active;
    public bool ShowTechnicalDetailsByDefault => !managementView;
    public string InspectionOverview => inspectedHistoryTarget is { } exact
        ? DescribeExact(exact) + (HasActiveInspection
            ? Environment.NewLine + (exact.Grant.Scope == OperationGrantScope.Never
                ? "Removing this choice ends the saved refusal. It doesn't give the script permission or change running work."
                : "Removing this permission prevents its future use. It doesn't stop or undo running work.")
            : string.Empty)
        : string.Empty;
    public string BatchOverview => batchPreview is { } reviewedBatch
        ? string.Join(Environment.NewLine, reviewedBatch.Records.Select(DescribeExact))
            + Environment.NewLine + "Remove all listed permissions together, or change none. Running work isn't stopped or undone."
        : string.Empty;
    public bool HasFileAccessSelection => SelectedFileAccessRule is not null;
    public bool HasUriRemoval => uriRemoval is not null;
    public bool CanConfirmUriRemoval => access.CanInspect && uriRemoval is not null
        && access.ControlRevision == uriRemovalRevision && selectionVersion == uriRemovalSelection
        && ReferenceEquals(uriRemoval, RemovableUriRule);
    public string UriRemovalReview => uriRemoval is { } rule
        ? $"Remove the website rule for {rule.Pattern}?{Environment.NewLine}{DeviceScope}."
            + " Kora will stop using this rule for future address matches. Page permissions and running work are unchanged."
        : string.Empty;
    public AsyncCommand AddUriRuleCommand { get; }
    public AsyncCommand RemoveUriRuleCommand { get; }
    public AsyncCommand ClearUriRulesCommand { get; }
    public AsyncCommand CancelRemovalCommand { get; }
    public bool CanChangeUriRules => !disposed && !Busy && permissions.CanManageUriRules
        && access.CanControl && nativeAdmission() && uriAdmission();
    public bool CanRemoveUriRule => RemovableUriRule is not null;
    private UriPermissionGrant? RemovableUriRule => CanChangeUriRules && permissionSelectionCount == 1
        ? SelectedPermission?.Grant as UriPermissionGrant : null;
    public string UriPatternInput
    {
        get => uriPatternInput;
        set { ObjectDisposedException.ThrowIf(disposed, this); SetProperty(ref uriPatternInput, value); NotifyPermissionCommands(); }
    }
    public PermissionGrantRow? SelectedPermission
    {
        get => selectedPermission;
        set
        {
            if (value is not null && !PermissionRows.Any(row => ReferenceEquals(row, value)))
            { throw new InvalidOperationException("Select a permission from the current inventory."); }
            if (!SetProperty(ref selectedPermission, value)) { return; }
            permissionSelectionCount = value is null ? 0 : 1;
            Selected = (value?.Grant as ExactOperationPermissionGrant)?.Inspection;
            SetBatchSelection([]);
            SetFileAccessSelection(value is null ? [] : [value]);
            OnPropertyChanged(nameof(FileAccessInspection));
            OnPropertyChanged(nameof(HasFileAccessSelection));
            NotifyPermissionCommands();
        }
    }

    public void SetPermissionSelection(IEnumerable<PermissionGrantRow> selection)
    {
        var rows = selection.ToImmutableArray();
        if (rows.Distinct().Count() != rows.Length || rows.Any(row => !PermissionRows.Any(current => ReferenceEquals(current, row))))
        { throw new InvalidOperationException("Select unique permissions only from the current inventory."); }
        permissionSelectionCount = rows.Length;
        SetBatchSelection(rows.All(row => row.Grant is ExactOperationPermissionGrant)
            ? rows.Select(row => ((ExactOperationPermissionGrant)row.Grant).Inspection) : []);
        SetFileAccessSelection(rows);
        NotifyPermissionCommands();
    }

    private void SetPermissionRecords(ImmutableArray<PermissionGrantRecord> values)
    {
        permissionRecords = values;
        selectedPermission = null;
        permissionSelectionCount = 0;
        RetireUriRemoval();
        SetFileAccessSelection([]);
        RebuildPermissionRows();
        OnPropertyChanged(nameof(SelectedPermission));
        OnPropertyChanged(nameof(FileAccessInspection));
        OnPropertyChanged(nameof(HasFileAccessSelection));
        NotifyPermissionCommands();
    }

    private void RebuildPermissionRows()
    {
        permissionRows = !managementView
            ? permissionRecords.Select(record => new PermissionGrantRow(record, string.Empty)).ToImmutableArray()
            : permissionRecords.GroupBy(IsConversationPermission).OrderByDescending(group => group.Key)
                .SelectMany(group => group.Select((record, index) => new PermissionGrantRow(record,
                    index != 0 ? string.Empty : group.Key ? ConversationScope : DeviceScope))).ToImmutableArray();
        OnPropertyChanged(nameof(PermissionRows));
    }

    private static bool IsConversationPermission(PermissionGrantRecord record) => record switch
    {
        ExactOperationPermissionGrant exact => exact.Inspection.Grant.Scope is OperationGrantScope.Session or OperationGrantScope.Once,
        FileAccessPermissionGrant file => file.Rule.Lifetime == OperationGrantScope.Session,
        _ => false,
    };

    private string DescribeExact(ExactGrantInspection exact)
    {
        var grant = new ExactOperationPermissionGrant(exact);
        var scope = IsConversationPermission(grant)
            ? managementSession is not null ? ConversationScope : "Original conversation"
            : DeviceScope;
        var row = new PermissionGrantRow(grant, string.Empty);
        return $"{row.Name} — {row.Kind}. {row.Limits}. {scope}.";
    }

    public async Task ReviewRowRemovalAsync(PermissionGrantRow row, CancellationToken token = default)
    {
        if (!CanReviewRowRemoval(row))
        { throw new InvalidOperationException("Select one current permission in the private view before reviewing removal."); }
        CancelRemoval();
        switch (row.Grant)
        {
            case ExactOperationPermissionGrant:
                batchSelection = [];
                await InspectAsync(true, token);
                break;
            case UriPermissionGrant uri:
                ReviewUriRemoval(row, uri);
                break;
            case FileAccessPermissionGrant file:
                using (var linked = Begin(token))
                {
                    var revision = access.ControlRevision;
                    var version = selectionVersion;
                    try
                    {
                        var current = await permissions.IsCurrentAsync(file.Rule, linked.Token);
                        RequireCurrent(revision, version, true, linked.Token);
                        if (!current)
                        {
                            Message = "This file-access rule changed or ended. Refresh before reviewing removal.";
                            return;
                        }
                    }
                    finally { EndOperation(); }
                }
                if (!CanReviewRowRemoval(row))
                { throw new InvalidOperationException("The selected file-access rule changed before presentation."); }
                PreviewFileAccessRemoval(false);
                break;
        }
    }

    // Rechecked after synchronous notifications so a changed selection or authority never retargets the review.
    private bool CanReviewRowRemoval(PermissionGrantRow row) => !disposed && !Busy && !HostActivity.HasScope
        && access.CanInspect && access.CanControl && nativeAdmission() && row.CanReviewRemoval
        && ReferenceEquals(SelectedPermission, row) && permissionSelectionCount == 1;

    private void CancelRemoval()
    {
        selectionVersion++;
        preview = null;
        Reviewed = false;
        ClearHistory();
        ClearBatch();
        OnPropertyChanged(nameof(Inspection));
        Message = "Removal review cancelled. No permissions changed.";
        NotifyCommands();
    }

    private void ReviewUriRemoval(PermissionGrantRow row, UriPermissionGrant uri)
    {
        if (!CanReviewRowRemoval(row) || !CanRemoveUriRule)
        { throw new InvalidOperationException("Select one current website rule before reviewing removal."); }
        RetireUriRemoval();
        if (!permissions.IsCurrent(uri))
        {
            Message = "This website rule changed or was removed. Refresh before reviewing removal.";
            return;
        }
        uriRemoval = uri;
        uriRemovalRevision = access.ControlRevision;
        uriRemovalSelection = selectionVersion;
        NotifyUriRemoval();
    }

    private void RetireUriRemoval()
    {
        uriRemoval = null;
        NotifyUriRemoval();
    }

    private void NotifyUriRemoval()
    {
        OnPropertyChanged(nameof(HasUriRemoval));
        OnPropertyChanged(nameof(UriRemovalReview));
        RemoveUriRuleCommand.NotifyCanExecuteChanged();
    }

    public Task AddUriRuleAsync(CancellationToken token = default)
    {
        if (!CanChangeUriRules) { throw new InvalidOperationException("URI permission control is unavailable."); }
        var pattern = UriPatternInput;
        var canonical = Kora.Core.Network.PreapprovedUriSettings.Create([pattern]).Patterns.Single();
        return ChangeUriRulesAsync(admitted => permissions.AddUriRule(canonical, admitted), "uri-rule.add", canonical, token);
    }

    public Task RemoveUriRuleAsync(CancellationToken token = default)
    {
        if (!CanConfirmUriRemoval || uriRemoval is not { } uri)
        { throw new InvalidOperationException("Review one current website rule before confirming removal."); }
        RetireUriRemoval();
        return ChangeUriRulesAsync(admitted => permissions.RemoveUriRule(uri, admitted), "uri-rule.remove", uri.Pattern, token);
    }

    public Task ClearUriRulesAsync(CancellationToken token = default) =>
        ChangeUriRulesAsync(permissions.ClearUriRules, "uri-rule.clear",
            string.Join("\n", permissionRecords.OfType<UriPermissionGrant>().Select(record => record.Pattern)), token);

    private async Task ChangeUriRulesAsync(Action<Func<bool>> change, string action, string target, CancellationToken token)
    {
        if (!CanChangeUriRules) { throw new InvalidOperationException("URI permission control is unavailable."); }
        var version = selectionVersion;
        using (var linked = Begin(token))
        {
            var revision = access.ControlRevision;
            bool Admitted() => !disposed && !linked.IsCancellationRequested && access.CanControl
                && access.ControlRevision == revision && selectionVersion == version && nativeAdmission() && uriAdmission();
            try
            {
                await AuditAutomaticControlAsync(action, target, Admitted, linked.Token);
                change(Admitted);
                RequireCurrent(revision, version, controlRequired: true, linked.Token);
                UriPatternInput = string.Empty;
            }
            finally { EndOperation(); }
        }
        await RefreshAsync(token);
        Message = "URI permission rule saved and read back; inventory refreshed. Exact operation authority and running work are unchanged.";
    }

    private void NotifyPermissionCommands()
    {
        OnPropertyChanged(nameof(CanChangeUriRules));
        OnPropertyChanged(nameof(CanRemoveUriRule));
        OnPropertyChanged(nameof(HasExactSelection));
        OnPropertyChanged(nameof(HasExactBatchSelection));
        OnPropertyChanged(nameof(HasFileAccessRemovalSelection));
        RemoveUriRuleCommand.NotifyCanExecuteChanged();
        AddUriRuleCommand.NotifyCanExecuteChanged();
        RemoveUriRuleCommand.NotifyCanExecuteChanged();
        ClearUriRulesCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanChangeFileAccessRule));
        RevokeFileAccessRuleCommand.NotifyCanExecuteChanged();
        NarrowFileAccessRuleCommand.NotifyCanExecuteChanged();
    }
}
