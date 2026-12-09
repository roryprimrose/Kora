using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionQueueService
{
    private readonly Dictionary<HostId<SessionIdentity>, SessionQueueCancelReview> cancelReviews = [];

    private DecisionAnswer CaptureCancellationAnswer(HostId<SessionIdentity> session, RequestOrigin origin, bool accepted)
    {
        SessionQueueCancelReview review;
        lock (causeGate)
        {
            review = cancelReviews.GetValueOrDefault(session)
                ?? throw new InvalidOperationException("The exact selected-set review is no longer current; no pending work changed.");
        }
        // Direct trusted host entry points may establish their own input scope; an existing caller is never relabelled.
        using var input = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Presentation, origin);
        var answer = DecisionAnswer.Capture(review.Id, review.Queue.SessionId, review.Queue.Revision, review.ReviewOrigin, accepted);
        if (answer.AnswerChannel != origin)
        {
            throw new InvalidOperationException("The answer channel must match the original user input.");
        }
        return answer;
    }

    private async Task<SessionCommandResult> ReviewCancellationAsync(SessionCommand command, HostId<SessionIdentity> session,
        long admissionRevision, RequestOrigin origin, Func<bool> eligible, CancellationToken token)
    {
        lock (causeGate) { cancelReviews.Clear(); }
        var snapshot = await store.ReadQueueAsync(session, token).ConfigureAwait(false);
        RequireEligible(eligible);
        if (snapshot.SessionId != session || snapshot.Generation.Value != command.Generation || snapshot.Revision != command.QueueRevision
            || snapshot.DispatchControl is not { } control || control.RunId != command.QueueRunId
            || control.Revision != command.QueueControlRevision
            || control.Revision > 0 && control.ControlRevision != admissionRevision)
        {
            throw new InvalidOperationException("Refresh the exact generation, queue, run and pause receipt before reviewing selected cancellation.");
        }
        var entries = SessionQueueCancellation.Select(snapshot, command.QueueSelection);
        var preview = new SessionQueueCancelReview(Guid.NewGuid(), snapshot, entries, admissionRevision, time.GetUtcNow())
            { ReviewOrigin = origin };
        var result = new SessionCommandResult("reviewed",
            "Review every selected pending ID in dispatch order. Cancel these pending entries only requires separate exact confirmation. "
            + "Unselected work and dependents remain; dependents of cancelled prerequisites block under existing policy, not an automatic cascade. "
            + "No dispatch, pause change, deadline/activity renewal, running-work termination or history deletion.")
        { Queue = snapshot, QueueCancelReview = preview };
        _ = SessionCommandResult.Serialize(result);
        token.ThrowIfCancellationRequested();
        RequireEligible(eligible);
        lock (causeGate) { cancelReviews[session] = preview; }
        return result;
    }

    private SessionQueueCancelReview ConsumeCancellationReview(SessionCommand command, HostId<SessionIdentity> session,
        long admissionRevision, DecisionAnswer answer)
    {
        lock (causeGate)
        {
            if (!cancelReviews.Remove(session, out var pending) || answer.DecisionId != pending.Id
                || pending.Id != command.QueueCancelReviewId || pending.AdmissionRevision != admissionRevision
                || pending.Queue.Generation.Value != command.Generation || pending.Queue.Revision != command.QueueRevision
                || pending.Queue.DispatchControl!.RunId != command.QueueRunId
                || pending.Queue.DispatchControl.Revision != command.QueueControlRevision
                || !pending.Entries.Select(entry => new SessionQueueSelection(entry.Request.TaskId, entry.Revision))
                    .SequenceEqual(command.QueueSelection))
            {
                throw new InvalidOperationException("The whole exact selected-set review is stale or changed. Refresh and review again; no partial cancellation.");
            }
            return pending;
        }
    }

    private void DiscardCancellationReview(SessionCommand command, HostId<SessionIdentity> session,
        long admissionRevision, DecisionAnswer answer)
    {
        lock (causeGate)
        {
            if (!cancelReviews.TryGetValue(session, out var pending) || answer.DecisionId != pending.Id
                || pending.AdmissionRevision != admissionRevision || pending.Id != command.QueueCancelReviewId)
            {
                throw new InvalidOperationException("The exact selected-set review is no longer current; no pending work changed.");
            }
            cancelReviews.Remove(session);
        }
    }
}
