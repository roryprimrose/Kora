using System.Collections.Immutable;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    internal sealed record MarkDoneTarget(SessionWorkspaceEntry Session, long ControlRevision,
        ConversationCancellationTarget? Running, ConversationDispatchControl? Dispatch,
        ImmutableArray<ConversationPendingClearEntry> Waiting);

    internal MarkDoneTarget? CaptureMarkDoneTarget(SessionWorkspaceEntry target)
    {
        lock (cancellationGate)
        {
            if (!access.CanInspect || !access.CanControl || !target.Authority.IsActive) { return null; }
            var session = target.Authority.SessionId;
            var running = runningConversations.GetValueOrDefault(session)?.Target;
            var lane = conversationLanes.GetValueOrDefault(session);
            if (running is null && lane is not { Entries.Count: > 0 }) { return null; }
            return new(target, access.ControlRevision, running,
                lane is null ? null : Snapshot(session, lane).DispatchControl,
                lane is null ? [] : PendingClearEntries(session, lane));
        }
    }

    // Hold the exact session through the caller's lifecycle commit, not just through cancellation acceptance.
    internal async Task<IDisposable> StopForMarkDoneAsync(SessionWorkspaceEntry target, MarkDoneTarget observed,
        Func<bool> admitted, CancellationToken token)
    {
        var session = target.Authority.SessionId;
        bool Current() => !token.IsCancellationRequested && access.CanInspect && access.CanControl
            && access.ControlRevision == observed.ControlRevision && admitted();
        ConversationCancellationLease? lease;
        ConversationLane? lane;
        PendingConversation? producer;
        lock (cancellationGate)
        {
            RequireConversationDispatchOpen(session);
            runningConversations.TryGetValue(session, out lease);
            conversationLanes.TryGetValue(session, out lane);
            producer = lease is null ? null : lane?.Entries.Find(item => ReferenceEquals(item.RunningLease, lease));
            if (pendingClosed || !Current() || !target.Authority.IsActive || observed.Session != target
                || lease?.Target != observed.Running || lease is not null && lease.Target.Generation != target.Authority.Generation
                || lane is null && observed.Dispatch is not null
                || lane is not null && (Snapshot(session, lane).DispatchControl != observed.Dispatch
                    || lane.Entries.Count != observed.Waiting.Length + (producer is null ? 0 : 1)
                    || lane.Entries.Any(item => item.CancelRequested || item.Retained is null)
                    || !observed.Waiting.IsEmpty && (lane.Target != target || lane.ControlRevision != observed.ControlRevision)
                    || !PendingClearEntries(session, lane).SequenceEqual(observed.Waiting)))
            { throw new InvalidOperationException("The running or waiting requests changed before Mark done."); }
            if (lane is not null) { lane.MarkDoneHeld = true; }
            stopAndDeleteHolds.Add(session);
        }
        var hold = new MarkDoneHold(this, session, lane);
        try
        {
            if (lease is not null)
            { await StopAnswerForDoneAsync(target, lease, producer, Current, token).ConfigureAwait(false); }
            if (lane is not null && !observed.Waiting.IsEmpty)
            { await CancelWaitingForDoneAsync(observed, lane, Current, token).ConfigureAwait(false); }
            if (!Current() || await store.ReadMetadataAsync(session, token).ConfigureAwait(false) != target || !Current())
            { throw new InvalidOperationException("The original conversation changed while stopping work."); }
            return hold;
        }
        catch
        {
            hold.Dispose();
            throw;
        }
    }

    private async Task StopAnswerForDoneAsync(SessionWorkspaceEntry target, ConversationCancellationLease lease,
        PendingConversation? producer, Func<bool> current, CancellationToken token)
    {
        var observed = lease.Target;
        try
        {
            if (lease.Status.Phase is ConversationExecutionPhase.Waiting or ConversationExecutionPhase.Running)
            {
                await CancelRunningLeaseAsync(lease, observed, current, RequestOrigin.LocalUi, token, target).ConfigureAwait(false);
            }
        }
        catch
        {
            // Revocation or callback failure cannot release ownership of an already accepted stop.
            if (lease.CancellationAccepted) { await lease.JoinPhysicalCompletionAsync().ConfigureAwait(false); }
            throw;
        }
        var completed = await lease.JoinPhysicalCompletionAsync().ConfigureAwait(false);
        if (completed.Phase != ConversationExecutionPhase.Terminal || completed.Target.Request != observed.Request
            || lease.CancellationAccepted && (completed.Outcome != ModelTurnOutcome.Cancelled
                || completed.TaskState is not (HostTaskState.Cancelled or HostTaskState.Unknown)))
        { throw new InvalidOperationException("The original request has no confirmed terminal receipt."); }
        if (producer is not null)
        {
            await producer.Worker.WaitAsync(token).ConfigureAwait(false);
            var completion = await producer.Completed.Task.WaitAsync(token).ConfigureAwait(false);
            if (completion.RequireReceipt().Message.Request != observed.Request)
            { throw new InvalidDataException("The submitted request completed with a different owner."); }
        }
    }

    private async Task CancelWaitingForDoneAsync(MarkDoneTarget observed, ConversationLane lane, Func<bool> current,
        CancellationToken token)
    {
        var target = observed.Session;
        var session = target.Authority.SessionId;
        if (await store.ReadMetadataAsync(session, token).ConfigureAwait(false) != target)
        { throw new InvalidOperationException("The conversation changed before pending cancellation."); }
        PendingConversation[] waiting;
        lock (cancellationGate)
        {
            bool SetCurrent() => current() && !pendingClosed && !lifecycleHeld && lane.MarkDoneHeld && lane.Target == target
                && lane.Entries.Count == observed.Waiting.Length && PendingClearEntries(session, lane).SequenceEqual(observed.Waiting)
                && observed.Waiting.All(entry => time.GetUtcNow() < entry.ExpiresAt);
            if (!SetCurrent())
            { throw new InvalidOperationException("The waiting requests changed before Mark done."); }
            waiting = [.. lane.Entries];
            foreach (var entry in waiting)
            {
                using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), session, entry.Retained!.Task.Request.TaskId,
                    RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request, [entry.Cause]);
                AuditPendingControl("conversation.pending-cancel", SetCurrent, RequestOrigin.LocalUi);
                activity.Complete(HostOperationOutcome.Completed);
            }
            if (!SetCurrent()) { throw new InvalidOperationException("Mark done authority changed during pending cancellation."); }
            foreach (var entry in waiting) { RequestPendingCancellation(entry, target, current); }
            lane.Paused = true;
            lane.Pulse();
        }
        await Task.WhenAll(waiting.Select(item => item.Worker.WaitAsync(token))).ConfigureAwait(false);
        foreach (var entry in waiting)
        {
            var receipt = (await entry.Completed.Task.WaitAsync(token).ConfigureAwait(false)).RequireReceipt();
            if (receipt.Message.Request != entry.Retained!.Message.Request || receipt.Message.Execution is not null
                || !string.Equals(receipt.Message.Body, entry.Retained.Message.Body, StringComparison.Ordinal)
                || receipt.Message.Outcome != ModelTurnOutcome.Cancelled || receipt.Message.Reason != ModelTurnReason.CallerCancelled
                || receipt.Task.Request != receipt.Message.Request || receipt.Task.State != HostTaskState.Cancelled)
            { throw new InvalidDataException("A waiting message has no exact retained cancellation receipt."); }
        }
    }

    private sealed class MarkDoneHold(SessionConversationService owner, HostId<SessionIdentity> session,
        ConversationLane? lane) : IDisposable
    {
        public void Dispose()
        {
            lock (owner.cancellationGate)
            {
                owner.stopAndDeleteHolds.Remove(session);
                if (lane is not null) { lane.MarkDoneHeld = false; lane.Pulse(); }
            }
        }
    }
}
