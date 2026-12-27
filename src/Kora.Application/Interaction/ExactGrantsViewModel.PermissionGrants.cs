using System.Collections.Immutable;
using System.Text;

using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Network;

namespace Kora.Application.Interaction;

public sealed partial class ExactGrantsViewModel
{
    private readonly PermissionGrantManagementService permissions;
    private readonly Func<bool> uriAdmission;
    private readonly Func<string?>? uriBlocker;
    private readonly bool managementView;
    private readonly HostId<SessionIdentity>? managementSession;
    private readonly string managementSessionName;
    private ImmutableArray<PermissionGrantRecord> permissionRecords = [];
    private ImmutableArray<PermissionGrantRow> permissionRows = [];
    private PermissionGrantRow? selectedPermission;
    private int permissionSelectionCount;
    private string uriPatternInput = string.Empty;
    private UriPermissionGrant? uriRemoval;
    private long uriRemovalRevision;
    private long uriRemovalSelection;
    private string permissionSearch = string.Empty;
    private PermissionTypeChoice permissionType;
    private string pageStatus = string.Empty;
    private bool verifiedEmpty;
    private bool removalRequested;

    public ImmutableArray<PermissionGrantRow> PermissionRows => permissionRows;
    public string PermissionSearch
    {
        get => permissionSearch;
        set
        {
            if (SetProperty(ref permissionSearch, value)) { FilterPage(); }
        }
    }
    public ImmutableArray<PermissionTypeChoice> PermissionTypes { get; } = PermissionGrantRow.CreateTypeChoices();
    public ImmutableArray<PermissionTypeChoice> SectionsBeforeWebsites { get; }
    public PermissionTypeChoice Websites { get; }
    public ImmutableArray<PermissionTypeChoice> SectionsAfterWebsites { get; }
    public PermissionTypeChoice PermissionType
    {
        get => permissionType;
        set
        {
            if (value is not { IsSelectable: true } || !PermissionTypes.Contains(value))
            {
                OnPropertyChanged(nameof(PermissionType));
                return;
            }
            if (SetProperty(ref permissionType, value)) { FilterPage(); }
        }
    }
    public bool HasRemovalReview => removalRequested && HasActiveInspection && access.CanInspect
        && permissionSelectionCount == 1 && SelectedPermission?.Grant is ExactOperationPermissionGrant exact
        && ReferenceEquals(Selected, exact.Inspection) && preview == exact.Inspection;
    public bool ShowBatchAction => permissionSelectionCount > 1 && HasExactBatchSelection;
    public bool ShowFileBatchAction => permissionSelectionCount > 1 && HasFileAccessRemovalSelection;
    public bool HasMixedSelection => permissionSelectionCount > 1 && !ShowBatchAction && !ShowFileBatchAction;

    private void FilterPage()
    {
        if (disposed) { return; }
        if (EditingWebsiteRule) { CancelWebsiteRule(); }
        SelectedPermission = null;
        SetPermissionSelection([]);
        RebuildPermissionRows();
        if (pageStatus.Length > 0) { ShowPageStatus(); }
    }

    private void ShowPageStatus()
    {
        var filtered = !string.IsNullOrWhiteSpace(PermissionSearch) || PermissionType != PermissionTypes[0];
        IsVerifiedEmpty = verifiedEmpty && !filtered;
        Message = IsVerifiedEmpty
            ? IsConversation ? "No permissions saved for this conversation."
                : "No saved permissions on this device. Choose Always when Kora asks about an action to save one here."
            : filtered && PermissionRows.IsEmpty && !permissionRecords.IsEmpty
                ? "Nothing on this page matches your search. Clear the search to see every permission on this page."
            : pageStatus;
    }

    public bool IsVerifiedEmpty
    {
        get;
        private set => SetProperty(ref field, value);
    }

    private void ClearPageSearch()
    {
        permissionSearch = string.Empty;
        permissionType = PermissionTypes[0];
        OnPropertyChanged(nameof(PermissionSearch));
        OnPropertyChanged(nameof(PermissionType));
    }
    private const string DeviceScope = "Across conversations on this device";
    private string ConversationScope => "Only in " + managementSessionName;
    public bool IsConversation => managementView && managementSession is not null;
    public string PermissionContext => !managementView ? "Retained grant inventory"
        : managementSession is not null ? ConversationScope : DeviceScope;
    public string InventoryContext => IsConversation ? "Conversation permissions" : PermissionContext;
    public bool HasInspection => inspectedHistoryTarget is not null;
    public string InspectionLimits => inspectedHistoryTarget is { Grant: var grant }
        ? $"Saved {LocalTimeDisplay.Format(grant.CreatedAt)}. Uses: {grant.UseCount}."
            + (grant.LastUsedAt is { } last ? " Last used " + LocalTimeDisplay.Format(last) + "." : string.Empty)
            + (grant.ApprovedProposal.Binding.ActionId switch
            {
                "script.run" => " Only this exact script. Changes need a separate decision."
                    + (Core.Scripts.SavedScriptInspection.IsModelReview(grant.ApprovedProposal) && HasRemovalReview
                        ? " Removing this choice also deletes its saved script, model and purpose." : string.Empty),
                "script.web" => " Covers every page on this website, not other websites.",
                "script.program" => " The program runs with your Windows account access.",
                _ => string.Empty,
            })
        : string.Empty;
    public bool HasExactSelection => Selected is not null && permissionSelectionCount == 1;
    public bool HasExactBatchSelection => !batchSelection.IsEmpty && batchSelection.All(item => item.Grant.Status == OperationGrantStatus.Active);
    public bool HasFileAccessRemovalSelection => !fileAccessSelection.IsEmpty && fileAccess is not null;
    public bool CanManageWebsiteRules => !IsConversation && permissions.CanManageUriRules;
    public bool EditingWebsiteRule
    {
        get;
        private set => SetProperty(ref field, value);
    }
    public string WebsiteRuleError
    {
        get;
        private set
        {
            if (SetProperty(ref field, value)) { OnPropertyChanged(nameof(HasWebsiteRuleError)); }
        }
    } = string.Empty;
    public bool HasWebsiteRuleError => WebsiteRuleError.Length > 0;
    public bool HasWebsiteRules => permissionRecords.Any(record => record is UriPermissionGrant);
    public const string WebsiteRuleHelp = "Website rules match addresses. Reading a page requires separate permission.";
    public string? WebsiteRuleBlocker => !CanManageWebsiteRules || disposed || Busy || !nativeAdmission()
        || managementView && InventoryPage == 0 ? null
        : !access.CanInspect || !access.CanControl ? "Kora can't verify access to change website rules."
        : uriAdmission() ? null : uriBlocker?.Invoke();
    public bool WebsiteRuleUnavailable => WebsiteRuleBlocker is not null;

    public void BeginWebsiteRule()
    {
        if (!CanChangeUriRules || HostActivity.HasScope)
        { throw new InvalidOperationException("Website rules require this private Permissions view."); }
        Websites.ShowSection = true;
        Websites.IsExpanded = true;
        EditingWebsiteRule = true;
    }

    public void CancelWebsiteRule()
    {
        EditingWebsiteRule = false;
        UriPatternInput = string.Empty;
        Websites.ShowSection = Websites.IsSelectable || permissionType == Websites;
    }

    private string ValidateWebsiteRule(string value)
    {
        if (value.Length == 0) { return string.Empty; }
        string pattern;
        try { pattern = PreapprovedUriPattern.Parse(value).Value; }
        catch (Exception exception) when (exception is ArgumentException or UriFormatException or NotSupportedException)
        { return "Enter an HTTP or HTTPS address such as https://*.example.com/* without credentials or a # fragment."; }
        var saved = permissionRecords.OfType<UriPermissionGrant>().Select(rule => rule.Pattern).ToArray();
        if (saved.Contains(pattern, StringComparer.Ordinal)) { return "This website rule is already saved."; }
        if (saved.Length >= PreapprovedUriPattern.MaximumPatternCount
            || saved.Append(pattern).Sum(item => Encoding.UTF8.GetByteCount(item)) > PreapprovedUriPattern.MaximumTotalUtf8Bytes)
        { return "Website rules are limited to 64 addresses and 16 KiB in total. Shorten the address or remove an unused rule."; }
        return string.Empty;
    }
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
            + (reviewedBatch.Records.Any(item => Core.Scripts.SavedScriptInspection.IsModelReview(item.Grant.ApprovedProposal))
                ? Environment.NewLine + "Removing a script choice also deletes its saved script, model and purpose." : string.Empty)
            + Environment.NewLine + "Remove all listed permissions together, or change none. Running work isn't stopped or undone."
        : string.Empty;
    public bool HasFileAccessSelection => permissionSelectionCount == 1 && SelectedFileAccessRule is not null;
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
    private bool HasWebsiteAuthority => !disposed && CanManageWebsiteRules && (!managementView || InventoryPage > 0)
        && access.CanInspect && access.CanControl && nativeAdmission() && uriAdmission();
    public bool CanChangeUriRules => !Busy && HasWebsiteAuthority;
    public bool CanRemoveUriRule => RemovableUriRule is not null;
    private UriPermissionGrant? RemovableUriRule => CanChangeUriRules && permissionSelectionCount == 1
        ? SelectedPermission?.Grant as UriPermissionGrant : null;
    public string UriPatternInput
    {
        get => uriPatternInput;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!SetProperty(ref uriPatternInput, value)) { return; }
            WebsiteRuleError = ValidateWebsiteRule(value);
            NotifyPermissionCommands();
        }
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

    private void SetPermissionRecords(ImmutableArray<PermissionGrantRecord> values, PermissionTypeChoice? preferred = null)
    {
        permissionRecords = values;
        if (!disposed && EditingWebsiteRule) { CancelWebsiteRule(); }
        OnPropertyChanged(nameof(HasWebsiteRules));
        pageStatus = string.Empty;
        IsVerifiedEmpty = verifiedEmpty = false;
        selectedPermission = null;
        permissionSelectionCount = 0;
        RetireUriRemoval();
        SetFileAccessSelection([]);
        RebuildPermissionRows(preferred);
        OnPropertyChanged(nameof(SelectedPermission));
        OnPropertyChanged(nameof(FileAccessInspection));
        OnPropertyChanged(nameof(HasFileAccessSelection));
        NotifyPermissionCommands();
    }

    private void RebuildPermissionRows(PermissionTypeChoice? preferred = null)
    {
        var terms = permissionSearch.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = permissionRecords.Select(record => new PermissionGrantRow(record, string.Empty))
            .Where(row => row.Matches(terms, IsConversationPermission(row.Grant) ? ConversationScope : DeviceScope)).ToArray();
        var available = rows.Select(row => row.Category).ToHashSet(StringComparer.Ordinal);
        foreach (var choice in PermissionTypes)
        {
            choice.IsSelectable = choice.Label is PermissionGrantRow.AllTypes || available.Contains(choice.Label);
        }
        var selectedType = preferred ?? permissionType;
        SetProperty(ref permissionType, selectedType.IsSelectable ? selectedType : PermissionTypes[0], nameof(PermissionType));
        var matches = rows.Where(row => permissionType == PermissionTypes[0]
            || string.Equals(row.Category, permissionType.Label, StringComparison.Ordinal));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        permissionRows = [.. matches.Select(row => managementView && !IsConversation && seen.Add(row.Category)
            ? row with { ScopeHeading = DeviceScope } : row)];
        var byType = permissionRows.ToLookup(row => row.Category, StringComparer.Ordinal);
        foreach (var section in PermissionTypes.Skip(1))
        {
            var show = permissionType == PermissionTypes[0]
                ? section.IsSelectable || ReferenceEquals(section, Websites) && EditingWebsiteRule : permissionType == section;
            section.SetRows([.. byType[section.Label]], show, preferred is not null || InventoryPage != 0);
        }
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
        ClearRemovalReview();
        Message = "Checking the selected permission before removal…";
        switch (row.Grant)
        {
            case ExactOperationPermissionGrant:
                if (!CanReviewRowRemoval(row))
                { throw new InvalidOperationException("The selected permission changed before review."); }
                batchSelection = [];
                await InspectAsync(row, token);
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
                        var current = await permissions.IsCurrentAsync(file.Rule, linked.Token, currentFilePage);
                        RequireCurrent(revision, version, true, linked.Token);
                        if (!current)
                        {
                            RetireChangedPage();
                            Message = "This file-access rule changed or ended. Refresh before reviewing removal.";
                            return;
                        }
                    }
                    finally { EndOperation(); }
                }
                if (!CanReviewRowRemoval(row))
                { throw new InvalidOperationException("The selected file-access rule changed before presentation."); }
                PreviewFileAccessRemoval(false);
                Message = "Check the folder or file and the access being removed.";
                break;
        }
    }

    // Rechecked after synchronous notifications so a changed selection or authority never retargets the review.
    private bool CanReviewRowRemoval(PermissionGrantRow row) => !disposed && !Busy && !HostActivity.HasScope
        && access.CanInspect && access.CanControl && nativeAdmission() && row.CanReviewRemoval
        && ReferenceEquals(SelectedPermission, row) && permissionSelectionCount == 1;

    private void CancelRemoval()
    {
        ClearRemovalReview();
        Message = "Removal review cancelled. No permissions changed.";
    }

    private void ClearRemovalReview()
    {
        selectionVersion++;
        preview = null;
        Reviewed = false;
        ClearHistory();
        ClearBatch();
        OnPropertyChanged(nameof(Inspection));
        NotifyCommands();
    }

    public Func<bool> CapturePermissionAccess(PermissionGrantRow row)
    {
        var revision = access.ControlRevision;
        return () => !disposed && access.CanInspect && nativeAdmission() && revision == access.ControlRevision
            && permissionRows.Any(candidate => ReferenceEquals(candidate, row));
    }

    public async Task<bool> IsCurrentComponentAsync(PermissionGrantRow row, CancellationToken token)
    {
        var current = CapturePermissionAccess(row);
        if (HostActivity.HasScope || !current() || row.Grant is not ExactOperationPermissionGrant exact)
        { return false; }
        var saved = await store.InspectExactGrantAsync(exact.Inspection.Grant.Id, token);
        token.ThrowIfCancellationRequested();
        return current() && saved == exact.Inspection
            && saved.Grant.ApprovedProposal.Binding.Target == exact.Target;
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
        Message = "Check the website address before removing this rule.";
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
            bool Admitted() => !disposed && !linked.IsCancellationRequested && access.CanInspect && access.CanControl
                && access.ControlRevision == revision && selectionVersion == version && nativeAdmission() && uriAdmission();
            try
            {
                await AuditAutomaticControlAsync(action, target, Admitted, linked.Token);
                change(Admitted);
                RequireCurrent(revision, version, controlRequired: true, linked.Token);
                CancelWebsiteRule();
            }
            finally { EndOperation(); }
        }
        await RefreshAsync(token);
        Message = "Website rules saved and read back. Page permissions and running work are unchanged.";
    }

    private void NotifyWebsiteCommands()
    {
        OnPropertyChanged(nameof(CanChangeUriRules));
        OnPropertyChanged(nameof(WebsiteRuleBlocker));
        OnPropertyChanged(nameof(WebsiteRuleUnavailable));
        OnPropertyChanged(nameof(CanRemoveUriRule));
        AddUriRuleCommand.NotifyCanExecuteChanged();
        RemoveUriRuleCommand.NotifyCanExecuteChanged();
        ClearUriRulesCommand.NotifyCanExecuteChanged();
    }

    private void NotifyPermissionCommands()
    {
        NotifyWebsiteCommands();
        OnPropertyChanged(nameof(HasExactSelection));
        OnPropertyChanged(nameof(HasExactBatchSelection));
        OnPropertyChanged(nameof(HasFileAccessRemovalSelection));
        OnPropertyChanged(nameof(ShowBatchAction));
        OnPropertyChanged(nameof(ShowFileBatchAction));
        OnPropertyChanged(nameof(HasMixedSelection));
        OnPropertyChanged(nameof(HasFileAccessSelection));
        OnPropertyChanged(nameof(CanChangeFileAccessRule));
        RevokeFileAccessRuleCommand.NotifyCanExecuteChanged();
        NarrowFileAccessRuleCommand.NotifyCanExecuteChanged();
    }
}
