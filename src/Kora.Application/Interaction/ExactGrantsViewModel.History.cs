using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.Interaction;

public sealed partial class ExactGrantsViewModel
{
    private ExactGrantInspection? inspectedHistoryTarget;
    private HostRequest? historyViewer;
    private string? historyNext;
    private long historyControlRevision;
    private ImmutableArray<string> historyRows = [];
    private ImmutableArray<string> historyOverviewRows = [];
    private bool showHistoryDiagnostics;
    private string historySummary = "Explicitly inspect one actual retained record, then read history for that exact grant ID.";

    public AsyncCommand ReadHistoryCommand { get; }
    public AsyncCommand NextHistoryCommand { get; }
    public ImmutableArray<string> HistoryRows
    {
        get => historyRows;
        private set { SetProperty(ref historyRows, value); OnPropertyChanged(nameof(HistoryDisplayRows)); }
    }
    public ImmutableArray<string> HistoryDisplayRows => ShowHistoryDiagnostics ? HistoryRows : historyOverviewRows;
    public bool ShowHistoryDiagnostics
    {
        get => showHistoryDiagnostics;
        set
        {
            if (SetProperty(ref showHistoryDiagnostics, value)) { OnPropertyChanged(nameof(HistoryDisplayRows)); }
        }
    }
    public string HistoryPageStatus
    {
        get;
        private set => SetProperty(ref field, value);
    } = "Choose Show history for this permission to see its saved history.";
    public string HistorySummary { get => historySummary; private set => SetProperty(ref historySummary, value); }
    public bool CanReadHistory => !disposed && !Busy && inspectedHistoryTarget is not null
        && access.CanInspect && nativeAdmission() && historyControlRevision == access.ControlRevision;

    public Task ReadHistoryAsync(CancellationToken token = default) => ReadHistoryPageAsync(null, token);
    public Task NextHistoryAsync(CancellationToken token = default) => ReadHistoryPageAsync(
        historyNext ?? throw new InvalidOperationException("No exact-ID history continuation is available."), token);

    public ExactGrantInspection? CaptureVoiceHistoryTarget() =>
        CanReadHistory ? inspectedHistoryTarget : null;

    public bool IsVoiceHistoryTargetCurrent(ExactGrantInspection exact) =>
        !disposed && nativeAdmission() && access.CanInspect && historyControlRevision == access.ControlRevision
        && ReferenceEquals(inspectedHistoryTarget, exact);

    public Task ReadHistoryVoiceAsync(bool nextPage, Func<bool> eligible,
        Func<string, Func<bool>, CancellationToken, Task> speak, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(eligible);
        ArgumentNullException.ThrowIfNull(speak);
        return ReadHistoryPageAsync(nextPage
            ? historyNext ?? throw new InvalidOperationException("No next history page is available. Say grant history read first.")
            : null, token, eligible, speak);
    }

    private async Task ReadHistoryPageAsync(string? cursor, CancellationToken token,
        Func<bool>? voiceEligible = null, Func<string, Func<bool>, CancellationToken, Task>? speak = null)
    {
        var voice = voiceEligible is not null;
        if (voice ? HostActivity.Current?.Request.Origin != RequestOrigin.ActivatedVoice || !voiceEligible!()
            : HostActivity.HasScope)
        {
            throw new InvalidOperationException("Exact history requires a current original-user viewer action, not an ambient model or historical request.");
        }
        var exact = inspectedHistoryTarget ?? throw new InvalidOperationException("Inspect one actual retained exact ID before reading history.");
        var query = ExactGrantHistoryQuery.FromInput(HistoryOutcomeFilter, HistoryReasonCodeFilter, HistoryInitiatorFilter,
            HistoryRetentionFilter, HistoryCommittedFromUtc, HistoryCommittedUntilUtc, HistoryDueFromUtc, HistoryDueUntilUtc,
            HistoryAuditCorrelationId, HistoryApprovalFilter, HistoryApprovalId, HistorySessionId, HistoryRequestId, HistoryTaskId,
            HistoryMinimumOtherChanges, HistoryMaximumOtherChanges, HistoryMinimumOtherRequestedGrants, HistoryMaximumOtherRequestedGrants);
        var origin = voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
        var viewer = cursor is null ? HostRequest.Create(origin) : historyViewer!;
        if (viewer.Origin != origin)
        {
            throw new InvalidOperationException("History continuation belongs to another input channel. Read the first page again in this channel.");
        }
        using var linked = Begin(token);
        var revision = historyControlRevision;
        var admissionId = historyAdmissionId;
        var version = selectionVersion;
        var filters = filterVersion;
        // Passive navigation retires actionable review, never creates a revoke preview or adopts old request authority.
        preview = null;
        Reviewed = false;
        ClearBatch();
        historyOverviewRows = [];
        HistoryRows = [];
        HistoryPageStatus = "Reading saved history…";
        HistorySummary = "Reading the exact retained committed snapshot; no action is being executed.";
        historyViewer = viewer;
        var active = true;
        bool Admitted() => active && !disposed && nativeAdmission() && access.CanInspect && access.ControlRevision == revision
            && selectionVersion == version && historyAdmissionId == admissionId && ReferenceEquals(inspectedHistoryTarget, exact)
            && (!voice || voiceEligible!());
        using var activity = HostActivity.BeginRoot(viewer, HostActivityLayer.Application, HostOperation.Evidence);
        try
        {
            RequireCurrent(revision, version, controlRequired: false, linked.Token);
            if (!Admitted()) { throw new InvalidOperationException("Exact history viewer admission changed before presentation."); }
            var page = await store.ReadExactGrantHistoryAsync(exact, viewer, query, revision, admissionId, cursor, Admitted, linked.Token);
            RequireCurrent(revision, version, controlRequired: false, linked.Token);
            if (!Admitted()) { throw new InvalidOperationException("Exact history viewer admission changed before presentation."); }
            if (page.Current is { } current && (current.Grant.Id != exact.Grant.Id
                    || !string.Equals(current.StoreIdentity, exact.StoreIdentity, StringComparison.Ordinal))
                || page.Current is null && (!page.Records.IsEmpty || page.Next is not null)
                || page.Records.Length > ExactGrantHistoryPage.MaximumRecords
                || page.ScannedRows is < 0 or > ExactGrantHistoryPage.MaximumScannedRows
                || page.NonmatchingRows < 0 || page.NonmatchingRows > page.ScannedRows
                || page.Records.Any(row => !query.Matches(row))
                || ExactGrantHistoryPage.Serialize(page).Length > ExactGrantHistoryPage.MaximumBytes)
            {
                throw new InvalidDataException("Exact history returned foreign metadata or exceeded its complete page bounds.");
            }
            if (managementView && (page.Current != exact
                || page.Current.Grant.ApprovedProposal.Binding.Target != exact.Grant.ApprovedProposal.Binding.Target))
            {
                RetireChangedPage();
                Message = "This permission changed or ended. Choose Refresh to check the current list.";
                activity.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            if (page.Current is null) { inspectedHistoryTarget = null; }
            historyNext = page.Next;
            historyOverviewRows = page.Records.Select(FormatHistoryOverview).ToImmutableArray();
            HistoryRows = page.Records.Select(FormatHistory).ToImmutableArray();
            HistoryPageStatus = page.Current is null ? "This record is no longer available. Refresh Permissions."
                : page.Next is not null ? (historyOverviewRows.IsEmpty ? "No matches on this page. Choose Next history page to check more."
                    : "Choose Next history page to check for more saved events.")
                : historyOverviewRows.IsEmpty ? "No saved events match this page. History may be incomplete."
                    : "End of this saved history. These events don't prove that work ran or stopped.";
            HistorySummary = page.Current is null
                ? "Exact retained record unavailable. No grant or historical rows are fabricated from prior selection."
                : "Exact grant ID: " + exact.Grant.Id.Value.ToString("D")
                    + "; observed: " + LocalTimeDisplay.Format(page.ObservedAt)
                    + "; finite audit ceiling: " + page.AuditCeiling.ToString(CultureInfo.InvariantCulture)
                    + "; ceiling SHA-256: " + page.AuditCeilingDigest + Environment.NewLine
                    + "Rows in this page: " + page.Records.Length.ToString(CultureInfo.InvariantCulture)
                    + "; scanned rows: " + page.ScannedRows.ToString(CultureInfo.InvariantCulture)
                    + "; nonmatching scanned rows: " + page.NonmatchingRows.ToString(CultureInfo.InvariantCulture)
                    + "; scanned through sequence: " + page.ScannedThrough.ToString(CultureInfo.InvariantCulture)
                    + "; scan bound reached: " + page.ScanLimitReached
                    + "; continuation: " + (page.Next is null ? "none in this snapshot" : "more prefix to scan, including zero-match pages")
                    + Environment.NewLine + "Stored use count: " + page.Current.Grant.UseCount.ToString(CultureInfo.InvariantCulture)
                    + "; not reconstructed or compared as exhaustive action history." + Environment.NewLine + ExactGrantHistoryPage.Disclosure;
            Message = page.Current is null ? "Exact record unavailable; refresh current inventory."
                : managementView ? "Showing saved history for this permission. Choose Remove… to start a new removal review."
                : "Passive exact-ID committed history only. Revocation confirmation cleared; inspect afresh before a new explicit review.";
            OnPropertyChanged(nameof(Inspection));
            if (speak is not null && page.Current is not null)
            {
                var scope = exact.Grant.Scope switch
                {
                    OperationGrantScope.Once => "one use",
                    OperationGrantScope.Session => "this session",
                    OperationGrantScope.Perpetual => "no automatic expiry",
                    _ => "refusal",
                };
                var summary = "History for the inspected permission grant. "
                        + page.Records.Length.ToString(CultureInfo.InvariantCulture) + " entries in this page. "
                        + string.Join(" ", page.Records.Select(row => "On " + LocalTimeDisplay.Format(row.CommittedAt)
                            + ", recorded outcome " + row.Audit.Outcome.ToString().ToLowerInvariant()
                            + ", scope " + scope + "."))
                        + (page.Next is null ? " No more pages in this snapshot." : " More history remains to scan. Say grant history next.")
                        + " Retained history is not proof of execution or complete use history. Full details are in Permissions.";
                await speak(summary, Admitted, linked.Token);
                if (!Admitted()) { throw new InvalidOperationException("Exact history changed during spoken presentation."); }
            }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && IsRetiredFilter(filters))
        {
            Failed(exception.GetType().Name);
            activity.Complete(HostOperationOutcome.Cancelled);
        }
        catch (OperationCanceledException)
        {
            ClearHistory();
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch
        {
            ClearHistory();
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
        finally { active = false; EndOperation(); }
    }

    private void ClearHistory()
    {
        inspectedHistoryTarget = null;
        historyViewer = null;
        historyAdmissionId = Guid.Empty;
        historyNext = null;
        historyOverviewRows = [];
        HistoryRows = [];
        HistoryPageStatus = "Choose Show history for this permission to see its saved history.";
        HistorySummary = "Explicitly inspect one actual retained record, then read history for that exact grant ID.";
    }

    private static string FormatHistoryOverview(ExactGrantHistoryEntry entry) =>
        LocalTimeDisplay.Format(entry.CommittedAt) + " · " + entry.Audit.Outcome + " · " + (entry.Audit.Initiator switch
        {
            SecurityAuditInitiator.LocalUser => "On screen",
            SecurityAuditInitiator.TypedCommand => "Typed command",
            SecurityAuditInitiator.VoiceCommand => "Voice command",
            SecurityAuditInitiator.ModelSuggestion => "Model suggestion",
            _ => "Kora",
        });

    private static string FormatHistory(ExactGrantHistoryEntry entry)
    {
        var p = entry.Provenance;
        var text = new StringBuilder()
            .AppendLine("Source: " + p.Table + "; schema: " + p.SchemaVersion.ToString(CultureInfo.InvariantCulture)
                + "; sequence: " + p.Sequence.ToString(CultureInfo.InvariantCulture))
            .AppendLine("Committed: " + LocalTimeDisplay.Format(entry.CommittedAt)
                + "; retention deadline: " + LocalTimeDisplay.Format(entry.DueAt) + "; " + entry.Retention)
            .AppendLine("Recorded action: " + entry.Audit.ActionId + "; committed event outcome: " + entry.Audit.Outcome
                + "; committed event initiator: " + entry.Audit.Initiator
                + "; interaction: " + p.InteractionOutcome + "; reason: " + entry.Audit.ReasonCode)
            .AppendLine("Correlation ID: " + entry.Audit.CorrelationId.ToString("D") + "; commit SHA-256: " + p.CommitDigest)
            .AppendLine("Original request/session/task/invocation: " + entry.Request.RequestId.Value.ToString("D") + " / "
                + entry.Request.SessionId.Value.ToString("D") + " / " + entry.Request.TaskId.Value.ToString("D") + " / "
                + entry.Request.InvocationId?.Value.ToString("D"))
            .AppendLine("Origin: " + entry.Request.Origin + " (provenance, not viewer authority); intent revision: "
                + p.IntentRevision.Value.ToString(CultureInfo.InvariantCulture) + "; generation: "
                + p.SessionGeneration.Value.ToString(CultureInfo.InvariantCulture))
            .AppendLine("Original trace/span: " + p.TraceId + " / " + p.SpanId)
            .AppendLine("Original question ID/revision: " + p.QuestionId?.Value.ToString("D") + " / "
                + p.QuestionRevision?.Value.ToString(CultureInfo.InvariantCulture))
            .AppendLine("Requested audit: " + (p.RequestedAudit?.Outcome.ToString() ?? "not separately retained")
                + "; requested exact revision: " + p.RequestedGrantRevision?.Value.ToString(CultureInfo.InvariantCulture));
        foreach (var change in p.RequestedGrants ?? [])
        {
            text.AppendLine("Requested (not committed change): " + change.Id + "; revision: "
                + change.Revision.ToString(CultureInfo.InvariantCulture) + "; SHA-256: " + change.Digest);
        }
        foreach (var change in p.Changes)
        {
            text.AppendLine("Committed exact grant change: " + change.Id + "; revision: "
                + change.Revision.ToString(CultureInfo.InvariantCulture) + "; SHA-256: " + change.Digest);
        }
        return text.Append("Unrelated change references omitted: " + entry.OtherChanges.ToString(CultureInfo.InvariantCulture)
            + "; unrelated requested references omitted: " + entry.OtherRequestedGrants.ToString(CultureInfo.InvariantCulture)
            + ". No execution, cancellation or rollback proof is inferred.").ToString();
    }
}
