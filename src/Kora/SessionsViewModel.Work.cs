using System.Globalization;
using System.Collections.ObjectModel;

using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionWorkSnapshot? workSnapshot;
    private readonly ObservableCollection<SessionWorkRow> workRecords = [];
    private SessionWorkRow? selectedWork;
    private long selectionEpoch;
    private bool presentingWork;
    private TaskCompletionSource? foregroundSettled;
    public IReadOnlyList<SessionWorkRow> WorkRecords => workRecords;
    public IReadOnlyList<SessionWorkQuestion> PendingQuestions => workSnapshot?.PendingQuestions ?? [];
    public SessionWorkRow? SelectedWorkRecord => selectedWork;
    public string WorkStatus => workSnapshot is { } snapshot
        ? snapshot.Queue.DispatchControl is null
            ? $"{AssistantNameDisplay.Current.Name} can't tell whether this session's queue is paused. Refresh before pausing or resuming it."
            : string.Empty
        : $"{AssistantNameDisplay.Current.Name} hasn't loaded this session's work yet. Refresh to see it.";
    public bool CanRefreshWork => !changingConversationNotice && !passiveObservationHeld
        && (CanRead || conversationBusy && !closed && access.CanInspect) && selected is not null;

    internal Task HoldPassiveObservationAsync()
    {
        passiveObservationHeld = true;
        OnPropertyChanged(nameof(CanRefreshWork));
        return passiveObservationIdle?.Task ?? Task.CompletedTask;
    }

    internal void ReleasePassiveObservation()
    {
        if (!passiveObservationHeld) { return; }
        passiveObservationHeld = false;
        OnPropertyChanged(nameof(CanRefreshWork));
    }

    // Exit right after startup or while a session opens waits for that foreground step instead of refusing to close.
    // Readiness is still decided by CanRead afterwards; a timeout or closed/unowned model leaves that check to refuse.
    internal async Task JoinForegroundOperationAsync(TimeSpan limit)
    {
        if (ForegroundSettled) { return; }
        foregroundSettled ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
        try { await foregroundSettled.Task.WaitAsync(limit); }
        catch (TimeoutException) { }
    }

    private bool ForegroundSettled => !busy && !protectingComposer && !confirmingRowDelete || closed || !access.CanInspect;

    private void SignalForegroundSettled()
    {
        if (foregroundSettled is not { } settled || !ForegroundSettled) { return; }
        foregroundSettled = null;
        settled.TrySetResult();
    }
    public bool CanInspectWork => CanRead && selectedWork is not null;
    public bool CanCancelWork => CanCancelQueueEntry || CanCancelTask;
    public bool CanRemoveQueueEntry => CanCancelQueueEntry;
    public bool CanClearQueue => CanControlQueue && queueSnapshot!.Entries.Any(entry => entry.State is SessionQueueState.Pending or SessionQueueState.Expired);

    public void SelectWorkRecord(SessionWorkRow? row)
    {
        if (closed || presentingWork || row is not null && !workRecords.Contains(row)) { return; }
        selectionEpoch++;
        selectedWork = row;
        selectedQueueEntry = row?.Queue?.Entry;
        selectedTask = row?.Task?.Task;
        inspectedTask = row?.Task;
        Notify();
    }

    public Task InspectWorkAsync() => selectedQueueEntry is not null
        ? RunQueueCommandAsync(SessionCommandOperation.QueueStatus) : InspectTaskAsync();
    public Task CancelWorkAsync() => selectedQueueEntry is not null ? CancelQueueEntryAsync() : CancelTaskAsync();
    public Task RemoveQueueEntryAsync() => RunQueueCommandAsync(SessionCommandOperation.QueueRemove);
    public Task RefreshWorkAsync() => RunAsync(() => RefreshSelectedWorkAsync(concurrent: true), passive: true);

    private async Task RefreshSelectedWorkAsync(bool concurrent = false)
    {
        var choiceEpoch = ClearLocalEvents();
        var target = RequireSelected();
        var epoch = selectionEpoch;
        var observedAdmission = access.ControlRevision;
        var snapshot = await service.ReadWorkAsync(target.Authority.SessionId, lifetime.Token);
        if (concurrent && (busy && !conversationBusy || selectionEpoch != epoch || selected?.Authority.SessionId != target.Authority.SessionId)) { return; }
        if (selectionEpoch != epoch || selected?.Authority.SessionId != target.Authority.SessionId)
        {
            throw new OperationCanceledException("The selected session changed during observation.");
        }
        ApplyWork(snapshot, observedAdmission);
        await RefreshLocalEventsAsync(target.Authority.SessionId, epoch, choiceEpoch);
        if (concurrent) { await RefreshAttentionAsync(); }
    }

    private void ApplyWork(SessionWorkSnapshot? snapshot, long observedAdmission)
    {
        if (snapshot is null) { throw new InvalidOperationException("The authoritative work snapshot service is unavailable."); }
        if (listSearchMode && sessions?.Records.Contains(snapshot.Session) != true)
        {
            InvalidateListSearch();
            status = $"This session changed while {AssistantNameDisplay.Current.Name} was refreshing it. Search again to see it.";
            Notify();
            return;
        }
        var previousSelection = selectedWork;
        workSnapshot = snapshot;
        selected = snapshot.Session;
        var cancellationSnapshotChanged = queueSnapshot?.SessionId != snapshot.Queue.SessionId
            || queueSnapshot.Generation != snapshot.Queue.Generation || queueSnapshot.Revision != snapshot.Queue.Revision
            || queueSnapshot.DispatchControl != snapshot.Queue.DispatchControl
            || !queueSnapshot.Entries.SequenceEqual(snapshot.Queue.Entries);
        queueSnapshot = snapshot.Queue;
        if (cancellationSnapshotChanged)
        {
            pendingCancellationSelection = [];
            queueCancelReview = null;
            queueCancellationAdmission = static () => true;
            pendingCancellationEpoch++;
            OnPropertyChanged(nameof(PendingCancellationEntries));
        }
        SessionWorkRow[] observations = [.. snapshot.QueueRecords.Select(record => new SessionWorkRow(record, null, snapshot.ObservedAt)),
            .. snapshot.Tasks.Select(task => new SessionWorkRow(null, task, snapshot.ObservedAt))];
        presentingWork = true;
        try
        {
            var retained = new List<SessionWorkRow>(observations.Length);
            foreach (var observation in observations)
            {
                var row = workRecords.FirstOrDefault(existing => existing.TaskId == observation.TaskId
                    && (existing.Queue is null) == (observation.Queue is null));
                if (row is null) { row = observation; }
                else { row.Update(observation); }
                retained.Add(row);
            }
            for (var index = workRecords.Count - 1; index >= 0; index--)
            {
                if (!retained.Contains(workRecords[index])) { workRecords.RemoveAt(index); }
            }
            for (var index = 0; index < retained.Count; index++)
            {
                var existing = workRecords.IndexOf(retained[index]);
                if (existing < 0) { workRecords.Insert(index, retained[index]); }
                else if (existing != index) { workRecords.Move(existing, index); }
            }
        }
        finally { presentingWork = false; }
        selectedWork = previousSelection is not null && workRecords.Contains(previousSelection) ? previousSelection : null;
        selectedQueueEntry = selectedWork?.Queue?.Entry;
        selectedTask = selectedWork?.Task?.Task;
        // New observations never silently renew an inspected cancellation target.
        inspectedTask = null;
        NotifyWork();
        NotifyConversation();
    }

    private void NotifyWork()
    {
        NotifyStopAll();
        NotifyMetrics();
        OnPropertyChanged(nameof(CanAnswerRemainingWork));
        OnPropertyChanged(nameof(RemainingWorkStatus));
        NotifyConversationSearch();
        presentingWork = true;
        try
        {
            OnPropertyChanged(nameof(WorkRecords));
            OnPropertyChanged(nameof(SelectedWorkRecord));
            OnPropertyChanged(nameof(PendingQuestions));
            OnPropertyChanged(nameof(WorkStatus));
            OnPropertyChanged(nameof(CanRefreshWork));
            OnPropertyChanged(nameof(CanInspectWork));
            OnPropertyChanged(nameof(CanCancelWork));
            OnPropertyChanged(nameof(CanRemoveQueueEntry));
            OnPropertyChanged(nameof(CanClearQueue));
        }
        finally { presentingWork = false; }
    }
}