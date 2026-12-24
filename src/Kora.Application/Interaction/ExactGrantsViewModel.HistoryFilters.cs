using System.Collections.Immutable;

using Kora.Application.Infrastructure;
using Kora.Core.Authorization;

namespace Kora.Application.Interaction;

public sealed partial class ExactGrantsViewModel
{
    private string historyOutcomeFilter = "Any";
    private string historyInitiatorFilter = "Any";
    private string historyReasonCodeFilter = string.Empty;
    private string historyRetentionFilter = "Any";
    private string historyCommittedFromUtc = string.Empty;
    private string historyCommittedUntilUtc = string.Empty;
    private string historyDueFromUtc = string.Empty;
    private string historyDueUntilUtc = string.Empty;
    private string historyAuditCorrelationId = string.Empty;
    private string historyApprovalFilter = "Any";
    private string historyApprovalId = string.Empty;
    private string historySessionId = string.Empty;
    private string historyRequestId = string.Empty;
    private string historyTaskId = string.Empty;
    private string historyMinimumOtherChanges = string.Empty;
    private string historyMaximumOtherChanges = string.Empty;
    private string historyMinimumOtherRequestedGrants = string.Empty;
    private string historyMaximumOtherRequestedGrants = string.Empty;
    private Guid historyAdmissionId;

    public static ImmutableArray<string> HistoryOutcomeFilters { get; } =
        ["Any", "Requested", "Succeeded", "Failed", "Denied", "Cancelled", "Unknown"];
    public static ImmutableArray<ExactGrantHistoryInitiatorOption> HistoryInitiatorFilters => ExactGrantHistoryQuery.InitiatorOptions;
    public static ImmutableArray<string> HistoryRetentionFilters => ExactGrantHistoryQuery.RetentionOptions;
    public static ImmutableArray<string> HistoryApprovalFilters => ExactGrantHistoryQuery.ApprovalOptions;
    public AsyncCommand ClearHistoryFiltersCommand { get; }
    public string HistoryOutcomeFilter
    {
        get => historyOutcomeFilter;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyOutcomeFilter, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryReasonCodeFilter
    {
        get => historyReasonCodeFilter;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyReasonCodeFilter, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryInitiatorFilter
    {
        get => historyInitiatorFilter;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyInitiatorFilter, value))
            {
                OnPropertyChanged(nameof(SelectedHistoryInitiator));
                HistoryFiltersChanged();
            }
        }
    }
    public ExactGrantHistoryInitiatorOption? SelectedHistoryInitiator
    {
        get => HistoryInitiatorFilters.SingleOrDefault(option =>
            string.Equals(option.Label, HistoryInitiatorFilter, StringComparison.Ordinal));
        set
        {
            // A selector has no item while its template attaches. Only a real choice edits the query.
            if (value is not null) { HistoryInitiatorFilter = value.Label; }
        }
    }
    public string HistoryRetentionFilter
    {
        get => historyRetentionFilter;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyRetentionFilter, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryCommittedFromUtc
    {
        get => historyCommittedFromUtc;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyCommittedFromUtc, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryCommittedUntilUtc
    {
        get => historyCommittedUntilUtc;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyCommittedUntilUtc, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryDueFromUtc
    {
        get => historyDueFromUtc;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyDueFromUtc, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryDueUntilUtc
    {
        get => historyDueUntilUtc;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyDueUntilUtc, value)) { HistoryFiltersChanged(); }
        }
    }

    public string HistoryAuditCorrelationId
    {
        get => historyAuditCorrelationId;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyAuditCorrelationId, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryApprovalFilter
    {
        get => historyApprovalFilter;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyApprovalFilter, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryApprovalId
    {
        get => historyApprovalId;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyApprovalId, value)) { HistoryFiltersChanged(); }
        }
    }

    public string HistorySessionId
    {
        get => historySessionId;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historySessionId, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryRequestId
    {
        get => historyRequestId;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyRequestId, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryTaskId
    {
        get => historyTaskId;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyTaskId, value)) { HistoryFiltersChanged(); }
        }
    }

    public string HistoryMinimumOtherChanges
    {
        get => historyMinimumOtherChanges;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyMinimumOtherChanges, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryMaximumOtherChanges
    {
        get => historyMaximumOtherChanges;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyMaximumOtherChanges, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryMinimumOtherRequestedGrants
    {
        get => historyMinimumOtherRequestedGrants;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyMinimumOtherRequestedGrants, value)) { HistoryFiltersChanged(); }
        }
    }
    public string HistoryMaximumOtherRequestedGrants
    {
        get => historyMaximumOtherRequestedGrants;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (SetProperty(ref historyMaximumOtherRequestedGrants, value)) { HistoryFiltersChanged(); }
        }
    }

    private void ClearHistoryCollateralInputs()
    {
        historyMinimumOtherChanges = historyMaximumOtherChanges = string.Empty;
        historyMinimumOtherRequestedGrants = historyMaximumOtherRequestedGrants = string.Empty;
        OnPropertyChanged(nameof(HistoryMinimumOtherChanges));
        OnPropertyChanged(nameof(HistoryMaximumOtherChanges));
        OnPropertyChanged(nameof(HistoryMinimumOtherRequestedGrants));
        OnPropertyChanged(nameof(HistoryMaximumOtherRequestedGrants));
    }

    public void ClearHistoryFilters()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        historyOutcomeFilter = "Any";
        historyInitiatorFilter = "Any";
        historyReasonCodeFilter = string.Empty;
        historyRetentionFilter = "Any";
        historyCommittedFromUtc = string.Empty;
        historyCommittedUntilUtc = string.Empty;
        historyDueFromUtc = string.Empty;
        historyDueUntilUtc = string.Empty;
        historyAuditCorrelationId = historyApprovalId = string.Empty;
        historySessionId = historyRequestId = historyTaskId = string.Empty;
        historyApprovalFilter = "Any";
        ClearHistoryCollateralInputs();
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
        HistoryFiltersChanged();
    }

    private void HistoryFiltersChanged()
    {
        var exact = inspectedHistoryTarget;
        var revision = historyControlRevision;
        FiltersChanged();
        // Keep only the explicitly inspected inert target, never actionable inventory selection or review.
        inspectedHistoryTarget = exact;
        historyControlRevision = revision;
        historyAdmissionId = Guid.NewGuid();
        HistorySummary = "History filters changed. Read explicitly for the inspected exact ID; typing performs no read. "
            + "Outcome, initiator, exact canonical reason, retention, inclusive UTC/count ranges and audit/approval/request correlation metadata match the complete committed envelope, "
            + "not separately retained Requested review.";
        Message = "History filters changed. Rows, continuation and actionable selection/reviews retired. Fresh explicit Read required.";
        OnPropertyChanged(nameof(Inspection));
        NotifyCommands();
    }
}
