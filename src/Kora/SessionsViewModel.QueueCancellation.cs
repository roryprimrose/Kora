using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;

using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private ImmutableArray<SessionQueueSelection> pendingCancellationSelection = [];
    private SessionQueueCancelReview? queueCancelReview;
    private long pendingCancellationEpoch;
    private long cancellationSessionEpoch;
    private Func<bool> queueCancellationAdmission = static () => true;
    public IReadOnlyList<SessionQueueEntry> PendingCancellationEntries => queueSnapshot is { DispatchControl: { } control } snapshot
        ? snapshot.Entries.Where(entry => entry.RunId == control.RunId && entry.Generation == snapshot.Generation
            && entry.State is SessionQueueState.Pending or SessionQueueState.Expired).ToArray() : [];
    public bool CanSelectPendingCancellation => CanControlQueue && !changingQueueControl
        && queueSnapshot?.Generation == selected?.Authority.Generation && queueSnapshot?.DispatchControl is not null;
    public bool CanReviewPendingCancellation => CanSelectPendingCancellation && !pendingCancellationSelection.IsDefaultOrEmpty;
    public bool CanConfirmPendingCancellation => CanReviewPendingCancellation && queueCancelReview is { } review
        && queueCancellationAdmission()
        && cancellationSessionEpoch == selectionEpoch && review.AdmissionRevision == access.ControlRevision
        && review.Queue.SessionId == selected?.Authority.SessionId && review.Queue.Generation == selected.Authority.Generation
        && review.Queue.Revision == queueSnapshot?.Revision && review.Queue.DispatchControl == queueSnapshot.DispatchControl
        && review.Entries.Select(entry => new SessionQueueSelection(entry.Request.TaskId, entry.Revision)).SequenceEqual(pendingCancellationSelection);
    public bool CanDiscardPendingCancellation => queueCancelReview is not null;
    private static string Describe(SessionQueueEntry entry) => SessionQueueReadProfiles.Describe(entry.ReadProfile, entry.Target)
        + " task " + entry.Request.TaskId.Value.ToString("D") + " revision " + entry.Revision.Value.ToString(CultureInfo.InvariantCulture)
        + " original arrival " + entry.Position.ToString(CultureInfo.InvariantCulture)
        + " enqueued " + LocalTimeDisplay.Format(entry.EnqueuedAt)
        + " expires " + LocalTimeDisplay.Format(entry.ExpiresAt);
    public string PendingCancellationStatus => queueCancelReview is { } review
        ? (CanConfirmPendingCancellation ? "Review complete selected pending subset: " : "Stale review; refresh and review the complete subset again: ")
            + review.Entries.Length.ToString(CultureInfo.InvariantCulture) + "\n"
            + string.Join("\n", review.Entries.Select((entry, index) => (index + 1).ToString(CultureInfo.InvariantCulture) + ". " + Describe(entry)
                + " | original source " + entry.Request.Origin + " | request " + entry.Request.RequestId.Value.ToString("D")
                + " | prerequisite " + (entry.Dependency?.Value.ToString("D") ?? "None")))
            + "\nReview " + review.Id.ToString("D") + " | session " + review.Queue.SessionId.Value.ToString("D")
            + " | generation " + review.Queue.Generation.Value.ToString(CultureInfo.InvariantCulture)
            + " | queue revision " + review.Queue.Revision.ToString(CultureInfo.InvariantCulture)
            + " | run " + review.Queue.DispatchControl!.RunId.ToString("D")
            + " | pause revision " + review.Queue.DispatchControl.Revision.ToString(CultureInfo.InvariantCulture)
            + " | paused " + review.Queue.DispatchControl.Paused + " | held " + review.Queue.DispatchControl.Held
            + " | private control epoch " + review.AdmissionRevision.ToString(CultureInfo.InvariantCulture)
            + "\nUnselected entries/dependents retained in order; cancelled prerequisites block dependents, not a cascade. "
            + "No pause/resume/dispatch, running-work termination, deadline renewal or history deletion."
        : "Selected " + pendingCancellationSelection.Length.ToString(CultureInfo.InvariantCulture)
            + " waiting messages. Review them before you cancel them.";

    public void SelectPendingCancellationEntries(IReadOnlyList<SessionQueueEntry> entries)
    {
        if (!CanSelectPendingCancellation || entries.Count > SessionQueueLimits.MaximumPendingPerSession
            || entries.Distinct().Count() != entries.Count || entries.Any(entry => !PendingCancellationEntries.Contains(entry))) { return; }
        SetPendingCancellationEntries(entries);
    }

    private void SetPendingCancellationEntries(IReadOnlyList<SessionQueueEntry> entries)
    {
        var selectedIds = entries.Select(entry => entry.Request.TaskId).ToHashSet();
        var next = PendingCancellationEntries.Where(entry => selectedIds.Contains(entry.Request.TaskId))
            .Select(entry => new SessionQueueSelection(entry.Request.TaskId, entry.Revision)).ToImmutableArray();
        if (next.SequenceEqual(pendingCancellationSelection)) { return; }
        pendingCancellationSelection = next;
        pendingCancellationEpoch++;
        queueCancelReview = null;
        queueCancellationAdmission = static () => true;
        NotifyPendingCancellation();
    }

    internal Func<Task> CaptureQueueDecision(bool confirm)
    {
        var expected = queueCancelReview;
        return () => expected is null || !ReferenceEquals(queueCancelReview, expected) ? Task.CompletedTask
            : confirm ? ConfirmPendingCancellationAsync() : DiscardPendingCancellationAsync();
    }

    internal void RetireQueueReview()
    {
        pendingCancellationEpoch++;
        pendingCancellationSelection = [];
        queueCancelReview = null;
        queueCancellationAdmission = static () => true;
        NotifyPendingCancellation();
    }

    public Task ReviewPendingCancellationAsync(Func<bool>? presented = null)
    {
        queueCancellationAdmission = presented ?? (static () => true);
        return RunAsync(() => ReviewPendingCancellationCoreAsync(lifetime.Token), dispatchControl: true);
    }

    private async Task ReviewPendingCancellationCoreAsync(CancellationToken token, RequestOrigin origin = RequestOrigin.LocalUi)
    {
        var snapshot = queueSnapshot;
        var members = pendingCancellationSelection;
        var sessionEpoch = selectionEpoch;
        var subsetEpoch = pendingCancellationEpoch;
        if (snapshot is null || members.IsDefaultOrEmpty) { throw new InvalidOperationException("Select exact current pending IDs first."); }
        var command = CancellationCommand(SessionCommandOperation.QueueCancelSelectedReview, snapshot, members);
        var result = await service.ExecuteCommandAsync(command, origin,
            () => CancellationEligible(snapshot, sessionEpoch, subsetEpoch), token);
        if (!CancellationEligible(snapshot, sessionEpoch, subsetEpoch)) { throw new OperationCanceledException("Pending selection changed during review."); }
        queueCancelReview = result.QueueCancelReview ?? throw new InvalidDataException("Complete selected cancellation review is missing.");
        cancellationSessionEpoch = sessionEpoch;
        status = "Nothing has been cancelled yet. Check the messages, then confirm or cancel.";
        NotifyPendingCancellation();
    }

    public Task ConfirmPendingCancellationAsync() => ConfirmPendingCancellationAsync(RequestOrigin.LocalUi, static () => true);

    internal async Task<bool> ConfirmPendingCancellationAsync(RequestOrigin origin, Func<bool> admitted)
    {
        var review = queueCancelReview;
        var canConfirm = CanConfirmPendingCancellation;
        var sessionEpoch = selectionEpoch;
        var subsetEpoch = pendingCancellationEpoch;
        var completed = false;
        ActivityLink[] links = HostActivity.Current?.Activity is { } cause ? [new(cause.Context)] : [];
        await RunAsync(async () =>
        {
            if (!canConfirm || review is null || !admitted()) { throw new InvalidOperationException("Refresh and review the exact complete pending subset first."); }
            var command = CancellationCommand(SessionCommandOperation.QueueCancelSelectedConfirm, review.Queue, pendingCancellationSelection)
                with { QueueCancelReviewId = review.Id };
            var result = await service.ExecuteCommandAsync(command, origin,
                () => admitted() && ReferenceEquals(queueCancelReview, review)
                    && CancellationEligible(review.Queue, sessionEpoch, subsetEpoch), lifetime.Token);
            if (!CancellationEligible(review.Queue, sessionEpoch, subsetEpoch))
            {
                throw new OperationCanceledException("Selection changed after commit; refresh that exact session for the retained cancellation receipt.");
            }
            queueCancelReview = null;
            pendingCancellationSelection = [];
            await RefreshSelectedWorkAsync();
            if (closed || selectionEpoch != sessionEpoch || selected?.Authority.SessionId != review.Queue.SessionId) { return; }
            status = result.Message;
            completed = true;
            NotifyPendingCancellation();
        }, activitySession: review?.Queue.SessionId, dispatchControl: true, origin: origin, activityLinks: links);
        return completed;
    }

    public Task DiscardPendingCancellationAsync() => DiscardPendingCancellationAsync(RequestOrigin.LocalUi, static () => true);

    internal async Task<bool> DiscardPendingCancellationAsync(RequestOrigin origin, Func<bool> admitted)
    {
        var review = queueCancelReview;
        var epoch = selectionEpoch;
        var completed = false;
        ActivityLink[] links = HostActivity.Current?.Activity is { } cause ? [new(cause.Context)] : [];
        await RunAsync(async () =>
        {
            if (review is null) { return; }
            await service.ExecuteCommandAsync(new(SessionCommandOperation.QueueCancelSelectedDiscard, review.Queue.SessionId.Value)
                { QueueCancelReviewId = review.Id }, origin,
                () => admitted() && ReferenceEquals(queueCancelReview, review) && !closed && access.CanControl
                    && selectionEpoch == epoch && selected?.Authority.SessionId == review.Queue.SessionId,
                lifetime.Token);
            if (!closed && selectionEpoch == epoch)
            {
                queueCancelReview = null;
                queueCancellationAdmission = static () => true;
                status = string.Empty;
                completed = true;
                NotifyPendingCancellation();
            }
        }, activitySession: review?.Queue.SessionId, dispatchControl: true, origin: origin, activityLinks: links);
        return completed;
    }

    private bool CancellationEligible(SessionQueueSnapshot snapshot, long epoch, long subsetEpoch) =>
        !closed && access.CanControl && queueCancellationAdmission() && selectionEpoch == epoch && pendingCancellationEpoch == subsetEpoch
        && selected?.Authority.SessionId == snapshot.SessionId && selected.Authority.Generation == snapshot.Generation;

    private static SessionCommand CancellationCommand(SessionCommandOperation operation, SessionQueueSnapshot snapshot,
        ImmutableArray<SessionQueueSelection> selection) => new(operation, snapshot.SessionId.Value, snapshot.Generation.Value)
    {
        QueueRevision = snapshot.Revision, QueueRunId = snapshot.DispatchControl!.RunId,
        QueueControlRevision = snapshot.DispatchControl.Revision, QueueSelection = selection,
    };

    private void NotifyPendingCancellation()
    {
        OnPropertyChanged(nameof(CanSelectPendingCancellation));
        OnPropertyChanged(nameof(CanReviewPendingCancellation));
        OnPropertyChanged(nameof(CanConfirmPendingCancellation));
        OnPropertyChanged(nameof(CanDiscardPendingCancellation));
        OnPropertyChanged(nameof(PendingCancellationStatus));
    }
}
