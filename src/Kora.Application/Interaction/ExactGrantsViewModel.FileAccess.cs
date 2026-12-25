using System.Collections.Immutable;
using System.Globalization;

using Kora.Application.Infrastructure;
using Kora.Application.Interaction.FileAccess;
using Kora.Core.Auditing;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Storage;

namespace Kora.Application.Interaction;

public sealed partial class ExactGrantsViewModel
{
    private readonly FileAccessManagement? fileAccess;
    private AsyncCommand? revokeFileAccessRule;
    private AsyncCommand? narrowFileAccessRule;
    private AsyncCommand? previewFileAccessRemoval;
    private AsyncCommand? confirmFileAccessRemoval;
    private AsyncCommand? cancelFileAccessRemoval;
    private ImmutableArray<FileAccessRule> fileAccessSelection = [];
    private FileAccessRemovalReview? fileAccessReview;
    private Func<bool>? fileAccessVoiceCurrent;

    public sealed record FileAccessRemovalReview(Guid Id, long SelectionVersion, long ControlRevision,
        RequestOrigin Origin, ImmutableArray<FileAccessRule> Rules, bool Batch);

    public AsyncCommand PreviewFileAccessRemovalCommand => previewFileAccessRemoval ??= new(
        () => { PreviewFileAccessRemoval(true); return Task.CompletedTask; }, ReportFailure,
        () => CanReviewFileAccessRemoval);
    public AsyncCommand ConfirmFileAccessRemovalCommand => confirmFileAccessRemoval ??= new(
        () => AnswerFileAccessRemovalAsync(true, static () => true), ReportFailure,
        () => CanConfirmFileAccessRemoval);
    public AsyncCommand CancelFileAccessRemovalCommand => cancelFileAccessRemoval ??= new(
        () => AnswerFileAccessRemovalAsync(false, static () => true), ReportFailure,
        () => !Busy && fileAccessReview is not null);
    public bool CanReviewFileAccessRemoval => !disposed && !Busy && fileAccess is not null && nativeAdmission()
        && access.CanInspect && access.CanControl && !fileAccessSelection.IsEmpty;
    public bool CanConfirmFileAccessRemoval => fileAccessReview is { } review && !Busy
        && IsFileAccessRemovalCurrent(review) && (review.Origin == RequestOrigin.LocalUi || fileAccessVoiceCurrent?.Invoke() == true);
    public string FileAccessRemovalInspection => fileAccessReview is { } review && IsFileAccessRemovalCurrent(review)
        ? FileAccessRemovalReadback(review) : "Select only file-access rows, then review the frozen selection before a separate confirmation.";
    public bool HasFileAccessRemoval => fileAccessReview is { } review && IsFileAccessRemovalCurrent(review);
    public string FileAccessRemovalTargets => fileAccessReview is { Batch: false, Origin: RequestOrigin.LocalUi } review
        && IsFileAccessRemovalCurrent(review)
        ? string.Join(Environment.NewLine, review.Rules.Select(rule =>
            rule.Scope.Location.Path.Value + " — " + new FileAccessPermissionGrant(rule).Detail))
        : string.Empty;

    private void SetFileAccessSelection(IEnumerable<PermissionGrantRow> rows)
    {
        var exact = rows.ToImmutableArray();
        fileAccessSelection = exact.Length <= FileAccessRulePage.MaximumRules
            && exact.All(row => row.Grant is FileAccessPermissionGrant)
            ? exact.Select(row => ((FileAccessPermissionGrant)row.Grant).Rule).ToImmutableArray() : [];
        RetireFileAccessRemovalReview();
    }

    public FileAccessRemovalReview PreviewFileAccessRemoval(bool batch)
    {
        if (!CanReviewFileAccessRemoval || !batch && fileAccessSelection.Length != 1)
        { throw new InvalidOperationException("Select only current file-access rules for this bounded removal review."); }
        var origin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || HostActivity.Current?.Request.InvocationId is not null)
        { throw new InvalidOperationException("Only original-user input may prepare a file-access removal."); }
        fileAccessReview = new(Guid.NewGuid(), selectionVersion, access.ControlRevision, origin, fileAccessSelection, batch);
        fileAccessVoiceCurrent = null;
        NotifyFileAccessRemoval();
        return fileAccessReview;
    }

    public FileAccessRemovalReview? CaptureFileAccessRemoval(bool batch) =>
        !Busy && fileAccessReview is { } review && review.Batch == batch && IsFileAccessRemovalCurrent(review) ? review : null;

    public bool IsFileAccessRemovalCurrent(FileAccessRemovalReview review) =>
        !disposed && nativeAdmission() && access.CanInspect && access.CanControl && fileAccess is not null
        && ReferenceEquals(fileAccessReview, review) && review.SelectionVersion == selectionVersion
        && review.ControlRevision == access.ControlRevision && fileAccessSelection.SequenceEqual(review.Rules);

    public string FileAccessRemovalReadback(FileAccessRemovalReview review)
    {
        if (!IsFileAccessRemovalCurrent(review)) { throw new InvalidOperationException("The file-access removal selection changed."); }
        var details = string.Join("; ", review.Rules.Select((rule, index) =>
            (index + 1).ToString(CultureInfo.InvariantCulture) + ": " + rule.Access + ", " + rule.Effect + ", " + rule.Scope.Coverage));
        return "Remove the frozen selection of " + review.Rules.Length.ToString(CultureInfo.InvariantCulture)
            + " file-access rules. Access, effect and coverage: " + details
            + ". All selected rules end together or none change. New handles are refused; already opened handles stay usable until closed."
            + " Separately say file access rule " + (review.Batch ? "batch " : "") + "removal confirm or file access rule "
            + (review.Batch ? "batch " : "") + "removal cancel.";
    }

    public void CompleteFileAccessVoiceReview(FileAccessRemovalReview review, Func<bool> current)
    {
        if (Busy || !IsFileAccessRemovalCurrent(review) || !current())
        { throw new InvalidOperationException("The spoken file-access removal review changed."); }
        fileAccessVoiceCurrent = current;
        NotifyFileAccessRemoval();
    }

    public void RetireFileAccessRemovalReview()
    {
        fileAccessReview = null;
        fileAccessVoiceCurrent = null;
        NotifyFileAccessRemoval();
    }

    private void NotifyFileAccessRemoval()
    {
        OnPropertyChanged(nameof(FileAccessRemovalInspection));
        OnPropertyChanged(nameof(HasFileAccessRemoval));
        OnPropertyChanged(nameof(FileAccessRemovalTargets));
        OnPropertyChanged(nameof(CanReviewFileAccessRemoval));
        OnPropertyChanged(nameof(CanConfirmFileAccessRemoval));
        previewFileAccessRemoval?.NotifyCanExecuteChanged();
        confirmFileAccessRemoval?.NotifyCanExecuteChanged();
        cancelFileAccessRemoval?.NotifyCanExecuteChanged();
    }

    public async Task AnswerFileAccessRemovalAsync(bool accepted, Func<bool> eligible, CancellationToken token = default)
    {
        var review = fileAccessReview;
        if (review is null || Busy || !IsFileAccessRemovalCurrent(review) || !eligible()
            || accepted && !CanConfirmFileAccessRemoval)
        { throw new InvalidOperationException("A current complete file-access review and separate answer are required."); }
        using var input = HostActivity.Current is null ? HostActivity.BeginRoot(
            HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request) : null;
        var answer = DecisionAnswer.CaptureHost(review.Id, review.SelectionVersion, review.Origin, accepted);
        if (!accepted)
        {
            RetireFileAccessRemovalReview();
            Message = "File-access removal cancelled. No rules changed.";
            return;
        }
        using (var linked = Begin(token))
        {
            bool Admitted() => !linked.IsCancellationRequested && IsFileAccessRemovalCurrent(review) && eligible()
                && (review.Origin == RequestOrigin.LocalUi || fileAccessVoiceCurrent?.Invoke() == true);
            try
            {
                var result = await fileAccess!.Control.RevokeAnswerAsync(review.Id, review.SelectionVersion,
                    review.Rules, answer, Admitted, linked.Token);
                RequireCurrent(review.ControlRevision, review.SelectionVersion, true, linked.Token);
                RetireFileAccessRemovalReview();
                if (managementView) { RetireChangedPage(); }
                Message = result.Outcome == SecurityAuditOutcome.Succeeded
                    ? "Entire file-access selection removed. Files already open can still be used until they're closed. Choose Refresh to reload the list."
                    : "A file-access rule changed or ended. NONE removed by this decision. Choose Refresh and review the selection again.";
                if (IsConversation)
                {
                    conversationReceipt = result.Outcome == SecurityAuditOutcome.Succeeded
                        ? "File access removed. Files already open can still be used until they're closed."
                        : "A file-access rule changed or ended. Nothing was removed by this decision.";
                }
            }
            finally { EndOperation(); }
        }
    }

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
