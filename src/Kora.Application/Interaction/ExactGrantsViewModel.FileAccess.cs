using Kora.Application.Infrastructure;
using Kora.Application.Interaction.FileAccess;
using Kora.Core.Authorization.FileAccess;

namespace Kora.Application.Interaction;

public sealed partial class ExactGrantsViewModel
{
    private readonly FileAccessManagement? fileAccess;
    private AsyncCommand? revokeFileAccessRule;
    private AsyncCommand? narrowFileAccessRule;

    public AsyncCommand RevokeFileAccessRuleCommand => revokeFileAccessRule ??= new(() => RevokeFileAccessRuleAsync(),
        ReportFailure, () => CanChangeFileAccessRule);
    public AsyncCommand NarrowFileAccessRuleCommand => narrowFileAccessRule ??= new(() => NarrowFileAccessRuleAsync(),
        ReportFailure, () => CanChangeFileAccessRule && SelectedFileAccessRule?.Effect != FileAccessRuleEffect.Deny);

    public bool CanChangeFileAccessRule => !disposed && !Busy && fileAccess is not null && access.CanControl && nativeAdmission()
        && permissionSelectionCount == 1 && SelectedFileAccessRule is not null;

    public string FileAccessInspection => SelectedFileAccessRule is { } rule
        ? "Path: " + rule.Scope.Location.Path.Value + (rule.Scope.Coverage == FileAccessCoverage.Exact ? " (exact item)" : " (folder and contents)")
            + Environment.NewLine + "Script: " + rule.Script.SkillId + " from " + rule.Script.SourcePartition
            + (rule.Effect == FileAccessRuleEffect.Never ? " (any revision)" : " (this exact script revision)")
            + Environment.NewLine + FileAccessCardViewModel.HandleDisclosure
            + Environment.NewLine + "Remove ends this rule now. Narrow keeps it but limits it to a folder inside its current scope; "
            + "broadening or changing access needs a fresh request card."
        : "Select one file-access rule to inspect, remove or narrow it. File-access rules cannot join exact-grant batches.";

    private FileAccessRule? SelectedFileAccessRule => (SelectedPermission?.Grant as FileAccessPermissionGrant)?.Rule;

    public Task RevokeFileAccessRuleAsync(CancellationToken token = default)
    {
        var rule = RequireFileAccessRule();
        return ChangeFileAccessRuleAsync((admitted, cancellation) => fileAccess!.Control.RevokeAsync(rule, admitted, cancellation),
            "File-access rule removed and inventory refreshed. New handles are refused; already opened handles stay usable until closed.",
            token);
    }

    public async Task NarrowFileAccessRuleAsync(CancellationToken token = default)
    {
        var rule = RequireFileAccessRule();
        var picked = await fileAccess!.Picker.PickFolderAsync(rule.Scope.Location, token);
        if (picked is null) { return; }
        var resolved = await fileAccess.Broker.ResolveAsync(picked, FileAccessTargetKind.Folder, FileAccessKind.Read, token);
        var narrower = resolved is { Status: FileAccessResolutionStatus.Resolved, Exists: true, Location: { } location }
            ? new FileAccessScope(location, FileAccessCoverage.Subtree) : null;
        if (narrower is null || !narrower.IsStrictlyWithin(rule.Scope))
        {
            Message = "Choose an existing local folder inside the rule's current folder. Nothing changed; broadening needs a fresh request card.";
            return;
        }
        await ChangeFileAccessRuleAsync((admitted, cancellation) => fileAccess.Control.NarrowAsync(rule, narrower, admitted, cancellation),
            "File-access rule narrowed in place and inventory refreshed.", token);
    }

    private FileAccessRule RequireFileAccessRule() => CanChangeFileAccessRule ? SelectedFileAccessRule!
        : throw new InvalidOperationException("Select exactly one current file-access rule with native control available.");

    private async Task ChangeFileAccessRuleAsync(Func<Func<bool>, CancellationToken, Task<FileAccessRule>> change, string done,
        CancellationToken token)
    {
        if (!CanChangeFileAccessRule) { throw new InvalidOperationException("File-access rule control is unavailable."); }
        var version = selectionVersion;
        using (var linked = Begin(token))
        {
            var revision = access.ControlRevision;
            bool Admitted() => !disposed && !linked.IsCancellationRequested && access.CanControl
                && access.ControlRevision == revision && selectionVersion == version && nativeAdmission();
            try
            {
                _ = await change(Admitted, linked.Token);
                RequireCurrent(revision, version, controlRequired: true, linked.Token);
            }
            finally { EndOperation(); }
        }
        await RefreshAsync(token);
        Message = done;
    }
}
