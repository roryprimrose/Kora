using System.Text;
using Kora.Application.Memory;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Memory;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private MemoryBatchWorkflow? memoryBatchWorkflow;
    private MemoryBatchReview? memoryBatchReview;
    private MemorySummary[] memoryBatchSelection = [];
    private string memoryBatchDetail = string.Empty;
    private string chatBatchReadback = string.Empty;
    private long memoryBatchEpoch;
    private CancellationTokenSource? memoryBatchCancellation;
    private MemoryBatchOperation memoryBatchOperation;
    private long? memoryBatchCancelledEpoch;
    private bool memoryBatchNotificationRetired;

    public IReadOnlyList<MemoryBatchOperation> MemoryBatchOperations { get; } =
        [MemoryBatchOperation.Disable, MemoryBatchOperation.Forget];
    public MemoryBatchOperation MemoryBatchOperation
    {
        get => memoryBatchOperation;
        set
        {
            if (value == memoryBatchOperation) { return; }
            if (notifying) { RetireReentrantMemoryBatch(); return; }
            if (!CanReadMemories) { return; }
            RetireMemorySelection();
            memoryBatchOperation = value;
            NotifyMemories();
        }
    }
    public string MemoryBatchReviewLabel => $"Review selected {memoryBatchOperation.ToString().ToLowerInvariant()} subset";
    public string MemoryBatchConfirmLabel => $"Confirm sequential {memoryBatchOperation.ToString().ToUpperInvariant()}";

    public IReadOnlyList<MemorySummary> MemoryBatchSelection => MemorySourceCurrent ? memoryBatchSelection : [];
    public string ChatBatchConfirmation => memoryBatchOperation == MemoryBatchOperation.Forget
        ? "Forget selected memories" : "Turn off selected memories";
    public string ChatBatchReadback => MemorySourceCurrent ? chatBatchReadback : string.Empty;

    internal Func<Task> CaptureChatBatch(bool confirm, Func<bool> presented)
    {
        var current = CaptureMemoryPresentation();
        var epoch = memoryBatchEpoch;
        var review = memoryBatchReview;
        return () =>
        {
            if (!current() || !presented() || memoryBatchEpoch != epoch || !ReferenceEquals(review, memoryBatchReview))
            { return Task.CompletedTask; }
            if (confirm) { return CanConfirmMemoryBatch ? ConfirmMemoryBatchAsync() : Task.CompletedTask; }
            return CanReviewMemoryBatch ? RunAsync(() => ReviewMemoryBatchCoreAsync(presented)) : Task.CompletedTask;
        };
    }
    public string MemoryBatchDetail
    {
        get
        {
            if (!MemorySourceCurrent) { RetireMemoryBatch(); }
            return memoryBatchDetail;
        }
    }
    public bool CanReviewMemoryBatch => !deviceProfileMemory && CanReadMemories && MemorySourceCurrent && memoryBatchSelection.Length > 0;
    public bool CanConfirmMemoryBatch => !deviceProfileMemory && CanReadMemories && MemorySourceCurrent && memoryBatchReview is not null;
    public bool CanCancelMemoryBatch => MemorySourceCurrent
        && (memoryBatchReview is not null || memoryBatchCancellation is not null || memoryBatchSelection.Length > 0);

    public void SelectMemoryBatch(IReadOnlyList<MemorySummary> selection)
    {
        if (notifying) { RetireReentrantMemoryBatch(); return; }
        if (!CanReadMemories || !MemorySourceCurrent) { return; }
        RetireMemorySelection();
        if (selection.Count > MemoryPolicy.MaximumEntries || selection.Any(row => !MemoryRecords.Contains(row)))
        {
            status = "The memory list changed. Refresh it and choose the memories again.";
        }
        else { memoryBatchSelection = selection.ToArray(); }
        NotifyMemories();
    }

    public Task ReviewMemoryBatchAsync()
    {
        if (notifying) { RetireReentrantMemoryBatch(); return Task.CompletedTask; }
        return RunAsync(() => ReviewMemoryBatchCoreAsync(null));
    }

    private async Task ReviewMemoryBatchCoreAsync(Func<bool>? presented)
    {
        if (deviceProfileMemory) { throw new InvalidOperationException("Device-profile memories use exact individual management, not session batches."); }
        var authority = RequireSelected().Authority;
        var control = access.ControlRevision;
        var epoch = memoryBatchEpoch;
        var selection = memoryBatchSelection.ToArray();
        var operation = memoryBatchOperation;
        memoryBatchReview?.Retire();
        memoryBatchReview = null;
        memoryBatchDetail = string.Empty;
        chatBatchReadback = string.Empty;
        bool Eligible() => !closed && MemorySourceCurrent && selected?.Authority == authority
            && memoryBatchEpoch == epoch && access.ControlRevision == control && presented?.Invoke() != false;
        var workflow = memoryBatchWorkflow ??= new(memories
            ?? throw new InvalidOperationException("Memory management is unavailable."));
        var review = await workflow.ReviewAsync(RequestOrigin.LocalUi, operation, authority.SessionId, selection, Eligible, lifetime.Token);
        if (!Eligible()) { throw new OperationCanceledException("The selected memory subset changed."); }
        var records = review.Records;
        if (records.IsEmpty) { throw new OperationCanceledException("The memory review is no longer available."); }
        var text = new StringBuilder()
            .AppendLine(System.Globalization.CultureInfo.InvariantCulture,
                $"Check these {records.Length} memories before you {operation.ToString().ToLowerInvariant()} them.")
            .AppendLine(MemoryBatchPolicy.Disclosure(operation));
        foreach (var record in records)
        {
            text.AppendLine(Encoding.UTF8.GetString(MemoryCommandResult.Serialize(new("observed",
                "Memory content. Looking at it doesn't change anything.")
                { Inspected = record })));
        }
        memoryBatchReview = review;
        memoryBatchDetail = text.ToString();
        chatBatchReadback = $"{ChatBatchConfirmation} ({records.Length}) in this conversation?\n"
            + (operation == MemoryBatchOperation.Forget
                ? "This permanently removes the values from Kora, not messages, backups, other copies or traces on disk. Only a record of removal remains."
                : "The memories stay saved but Kora will stop using them.")
            + "\nKora changes one memory at a time. Stopping won't undo earlier changes. Kora won't retry automatically.\n\n"
            + string.Join("\n\n", records.Select((item, index) =>
                $"{index + 1}. {LocalTimeDisplay.Format(item.CreatedAt)} · {item.Candidate!.ContentClass} · {item.Retention}\n{item.Candidate.Value}"));
        status = "Check each selected memory, then confirm or cancel.";
    }

    public Task ConfirmMemoryBatchAsync()
    {
        if (notifying) { RetireReentrantMemoryBatch(); return Task.CompletedTask; }
        return RunAsync(ConfirmMemoryBatchCoreAsync);
    }

    private async Task ConfirmMemoryBatchCoreAsync()
    {
        var authority = RequireSelected().Authority;
        var control = access.ControlRevision;
        var epoch = memoryBatchEpoch;
        var review = memoryBatchReview ?? throw new InvalidOperationException("Review the exact selected subset first.");
        var workflow = memoryBatchWorkflow ?? throw new InvalidOperationException("The memory review is unavailable.");
        memoryBatchReview = null;
        memoryBatchDetail = string.Empty;
        chatBatchReadback = string.Empty;
        inspectedMemory = null;
        memoryDetail = string.Empty;
        memoryDraft = string.Empty;
        memoryMutationReady = false;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        memoryBatchCancellation = cancellation;
        NotifyMemoryBatch();
        try
        {
            var outcome = await workflow.ConfirmAsync(RequestOrigin.LocalUi, review, () => !closed && MemorySourceCurrent
                && selected?.Authority == authority && access.ControlRevision == control
                && memoryBatchEpoch == epoch, cancellation.Token);
            if (closed || !MemorySourceCurrent || selected?.Authority != authority || access.ControlRevision != control
                || memoryBatchEpoch != epoch && memoryBatchCancelledEpoch != epoch)
            {
                return;
            }
            RetireMemoryBatch();
            foreach (var item in outcome.Items)
            {
                if (item.State == MemoryBatchState.Succeeded && item.ActionResult?.Record is { } record)
                {
                    var updated = new MemorySummary(record.Id.Value, record.Revision.Value, record.Scope,
                        record.Review, record.Retention, record.CreatedAt);
                    memoryRows = [.. memoryRows.Select(row => row.Id == item.Id ? updated : row)];
                }
            }
            ApplyMemoryFilters();
            memoryBatchDetail = $"{review.Operation} results for {outcome.Items.Length} selected memories.\n"
                + (outcome.StoppedBy is { } stopped ? $"Sequence stopped: {stopped}.\n" : string.Empty)
                + MemoryBatchPolicy.Disclosure(review.Operation) + "\n"
                + string.Join("\n", outcome.Items.Select(item =>
                    $"{item.Id:D} reviewed revision {item.ReviewedRevision}: {item.State}"
                    + (item.ActionResult is { } result ? $" ({result.Outcome}/{result.Reason})" : string.Empty)));
            chatBatchReadback = $"{ChatBatchConfirmation}: results in review order\n"
                + string.Join("\n", outcome.Items.Select((item, index) => $"{index + 1}. " + (item.State switch
                {
                    MemoryBatchState.Succeeded => review.Operation == MemoryBatchOperation.Forget ? "Forgotten" : "Turned off",
                    MemoryBatchState.Conflict => "Memory changed",
                    MemoryBatchState.Cancelled => "Cancelled",
                    MemoryBatchState.NotAttempted => "Not attempted",
                    _ => "Change not confirmed",
                })));
            status = outcome.StoppedBy is null ? string.Empty
                : "Kora stopped. Earlier changes remain. Open This conversation in Memories to check any unconfirmed changes.";
            if (status.Length > 0) { chatBatchReadback += "\n" + status; }
        }
        finally
        {
            memoryBatchCancellation = null;
            NotifyMemoryBatch();
        }
    }

    public void CancelMemoryBatch()
    {
        if (notifying) { RetireReentrantMemoryBatch(); return; }
        if (closed) { return; }
        var epoch = memoryBatchCancelledEpoch ?? memoryBatchEpoch;
        memoryBatchCancellation?.Cancel();
        RetireMemoryBatch();
        memoryBatchCancelledEpoch = epoch;
        status = "Cancelled. Changes already made to some memories stay made; refresh the list to check them.";
        NotifyMemories();
        OnPropertyChanged(nameof(Status));
    }

    private void RetireMemoryBatch()
    {
        memoryBatchEpoch++;
        memoryBatchCancelledEpoch = null;
        if (memoryBatchReview is not null || memoryBatchCancellation is not null) { memories?.ClearInspection(); }
        memoryBatchReview?.Retire();
        memoryBatchWorkflow?.Retire();
        if (closed) { memoryBatchWorkflow?.Dispose(); }
        memoryBatchReview = null;
        memoryBatchSelection = [];
        memoryBatchDetail = string.Empty;
        chatBatchReadback = string.Empty;
    }

    private void RetireReentrantMemoryBatch()
    {
        memoryBatchNotificationRetired |= memoryBatchReview is not null || memoryBatchSelection.Length > 0
            || memoryBatchDetail.Length > 0;
        RetireMemoryBatch();
    }

    private void NotifyMemoryBatch()
    {
        var previous = notifying;
        notifying = true;
        try
        {
            do
            {
                // A callback can retire authority, never confirm it. Refresh bindings that saw the earlier body.
                memoryBatchNotificationRetired = false;
                OnPropertyChanged(nameof(MemoryBatchSelection));
                OnPropertyChanged(nameof(MemoryBatchOperation));
                OnPropertyChanged(nameof(MemoryBatchReviewLabel));
                OnPropertyChanged(nameof(MemoryBatchConfirmLabel));
                OnPropertyChanged(nameof(MemoryBatchDetail));
                OnPropertyChanged(nameof(ChatBatchReadback));
                OnPropertyChanged(nameof(ChatBatchConfirmation));
                OnPropertyChanged(nameof(CanReviewMemoryBatch));
                OnPropertyChanged(nameof(CanConfirmMemoryBatch));
                OnPropertyChanged(nameof(CanCancelMemoryBatch));
            }
            while (memoryBatchNotificationRetired);
        }
        finally { notifying = previous; }
    }
}
