using System.Collections.Immutable;

using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    private sealed class LifecycleSubmission(SessionConversationService owner, SessionWorkspaceEntry target,
        string description, Func<bool> sourceCurrent) : IDisposable
    {
        internal SessionWorkspaceEntry Target { get; } = target;
        internal string Description { get; } = description;
        internal Func<bool> SourceCurrent { get; set; } = sourceCurrent;
        internal readonly TaskCompletionSource Completed = NewSignal();
        public void Dispose()
        {
            lock (owner.cancellationGate)
            {
                owner.lifecycleSubmissions.Remove(this);
                owner.lifecycleRevision++;
                Completed.TrySetResult();
            }
        }
    }

    private sealed record UnconfirmedRelease(ConversationCancellationTarget Target, bool ResourcesJoined);

    private readonly HashSet<LifecycleSubmission> lifecycleSubmissions = [];
    private readonly Dictionary<HostRequest, UnconfirmedRelease> unconfirmedReleases = [];
    private ApplicationLifecycleReview? lifecycleReview;
    private bool lifecycleHeld;
    // Derived from the exact unconfirmed originals plus any release that no single original accounts for.
    private bool lifecycleUnconfirmed;
    private bool unattributedUnconfirmed;
    private long lifecycleRevision;

    private void RecordUnconfirmedRelease(ConversationCancellationTarget target, bool resourcesJoined)
    {
        unconfirmedReleases[target.Request] = new(target, resourcesJoined);
        lifecycleUnconfirmed = true;
    }

    private void RecordUnattributedUnconfirmed()
    {
        unattributedUnconfirmed = true;
        lifecycleUnconfirmed = true;
    }

    private void ExpireLifecycleBarrier()
    {
        if (lifecycleReview is { Consumed: false } review && time.GetUtcNow() >= review.ExpiresAt)
        { review.Dispose(); }
    }

    private LifecycleSubmission EnterLifecycleSubmission(SessionWorkspaceEntry target, string description, Func<bool> sourceCurrent)
    {
        lock (cancellationGate)
        {
            RequireConversationDispatchOpen(target.Authority.SessionId);
            var submission = new LifecycleSubmission(this, target, description, sourceCurrent);
            lifecycleSubmissions.Add(submission);
            lifecycleRevision++;
            return submission;
        }
    }

    public async Task<ApplicationLifecycleReview> ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation operation,
        RequestOrigin origin, Func<bool> admitted, CancellationToken token)
    {
        RequireOriginalSource(origin);
        ArgumentNullException.ThrowIfNull(admitted);
        if (!Enum.IsDefined(operation)) { throw new ArgumentOutOfRangeException(nameof(operation)); }
        var control = access.ControlRevision;
        var expires = time.GetUtcNow().AddMinutes(1);
        ApplicationLifecycleReview? review = null;
        // Joined receipts survive voluntary input closure, not changes to their private control source.
        // Exit discloses nothing, so the held-privacy exit route may stop work it cannot show.
        bool SourceCurrent() => !token.IsCancellationRequested && admitted() && (access.CanControl || review is { Joined: true }
            || operation == ApplicationLifecycleOperation.Exit && origin == RequestOrigin.LocalUi
                && access.CanReviewApplicationExit)
            && access.ControlRevision == control && time.GetUtcNow() < expires;
        await ReconcileUnconfirmedReleasesAsync(SourceCurrent, token).ConfigureAwait(false);
        var exit = operation == ApplicationLifecycleOperation.Exit;
        lock (cancellationGate)
        {
            ExpireLifecycleBarrier();
            // Exit stops current work; earlier unconfirmed outcomes stay recorded for restart recovery instead of vetoing it.
            var refusal = !SourceCurrent() ? ApplicationLifecycleRefusal.SourceNotCurrent
                : lifecycleHeld ? ApplicationLifecycleRefusal.ReviewActive
                : pendingClosed ? ApplicationLifecycleRefusal.ConversationsClosed
                : lifecycleUnconfirmed && !exit ? ApplicationLifecycleRefusal.UnconfirmedEarlierWork
                : titleCommits.Count != 0 ? ApplicationLifecycleRefusal.TitleCommitRunning
                : conversationLanes.Values.Any(item => item.PendingClearHeld || item.MarkDoneHeld) ? ApplicationLifecycleRefusal.ClearHeld
                : (ApplicationLifecycleRefusal?)null;
            if (refusal is { } refused)
            { throw Refuse(refused, "Application work review is unavailable or earlier work has unconfirmed release. No work was stopped."); }
            if (exit && lifecycleUnconfirmed)
            { ExitPastUnconfirmedEarlierWork(logger, unconfirmedReleases.Count, unattributedUnconfirmed); }
            var running = runningConversations.Values.Select(item => item.Status).ToImmutableArray();
            var pending = conversationLanes.Select(item => Snapshot(item.Key, item.Value)).ToImmutableArray();
            var entries = conversationLanes.Values.SelectMany(item => item.Entries).ToArray();
            var represented = entries.Length + running.Count(item => !entries.Any(entry =>
                entry.Retained?.Message.Request == item.Target.Request));
            if (entries.Any(item => item.Retained is null
                || item.Phase == ConversationPendingPhase.Dispatching
                    && !running.Any(value => value.Target.Request == item.Retained.Message.Request))
                || represented != lifecycleSubmissions.Count)
            { throw Refuse(ApplicationLifecycleRefusal.SubmissionNotSettled, "A submission is still being admitted or completing. Wait for its exact acceptance/completion and review again."); }
            var work = entries.Select(item => new ApplicationLifecycleWork(item.Target, item.Retained!.Message.Request,
                running.FirstOrDefault(value => value.Target.Request == item.Retained.Message.Request)?.Phase, item.Phase,
                item.Retained.Message.Body))
                .Concat(running.Where(item => !entries.Any(entry => entry.Retained!.Message.Request == item.Target.Request))
                    .Select(item => new ApplicationLifecycleWork(lifecycleSubmissions.Single(entry =>
                        entry.Target.Authority.SessionId == item.Target.Request.SessionId).Target,
                        item.Target.Request, item.Phase, null, lifecycleSubmissions.Single(entry =>
                            entry.Target.Authority.SessionId == item.Target.Request.SessionId).Description))).ToImmutableArray();
            if (!access.CanControl && !work.IsEmpty && !exit)
            { throw Refuse(ApplicationLifecycleRefusal.PrivateReviewRequired, "Submitted work requires its original private review. No work was stopped."); }
            lifecycleHeld = true;
            review = lifecycleReview = new(operation, origin, control, lifecycleRevision, expires, SourceCurrent,
                work, running, pending, ReleaseApplicationLifecycle);
        }
        try
        {
            await ValidateLifecycleSourcesAsync(review, token).ConfigureAwait(false);
            lock (cancellationGate) { RequireLifecycleCurrent(review, exactWork: true); }
            return review;
        }
        catch
        {
            review.Dispose();
            throw;
        }
    }

    private ApplicationLifecycleRefusedException Refuse(ApplicationLifecycleRefusal reason, string message)
    {
        LifecycleReviewRefused(logger, reason);
        return new(reason, message);
    }

    // Only a physically joined original whose exact terminal is durably current leaves the unconfirmed set. Nothing is retried.
    private async Task ReconcileUnconfirmedReleasesAsync(Func<bool> sourceCurrent, CancellationToken token)
    {
        UnconfirmedRelease[] candidates;
        lock (cancellationGate)
        {
            if (unattributedUnconfirmed || !access.CanControl || !sourceCurrent()) { return; }
            candidates = unconfirmedReleases.Values.Where(item => item.ResourcesJoined).ToArray();
        }
        foreach (var candidate in candidates)
        {
            if (!await IsDurablyTerminalAsync(candidate.Target, token).ConfigureAwait(false)) { continue; }
            lock (cancellationGate)
            {
                // The readback is accepted only under the same private control and source that admitted it.
                if (!access.CanControl || !sourceCurrent()) { continue; }
                unconfirmedReleases.Remove(candidate.Target.Request);
                lifecycleUnconfirmed = unattributedUnconfirmed | unconfirmedReleases.Count != 0;
                UnconfirmedReleaseReconciled(logger, unconfirmedReleases.Count);
            }
        }
    }

    private async Task<bool> IsDurablyTerminalAsync(ConversationCancellationTarget target, CancellationToken token)
    {
        var request = target.Request;
        try
        {
            var metadata = await store.ReadMetadataAsync(request.SessionId, token).ConfigureAwait(false);
            var observed = await store.ReadTaskAsync(request.SessionId, request.TaskId, token).ConfigureAwait(false);
            var message = await conversations.ReadConversationMessageAsync(request.SessionId, request.RequestId, token).ConfigureAwait(false);
            var fenced = await store.ReadTaskAsync(request.SessionId, request.TaskId, token).ConfigureAwait(false);
            var current = await store.ReadMetadataAsync(request.SessionId, token).ConfigureAwait(false);
            message.Validate();
            return metadata is { Authority.IsActive: true } && current == metadata
                && metadata.Authority.Generation == target.Generation
                && observed is { CurrentSource: true } && observed == fenced && observed.Generation == target.Generation
                && observed.Task.Request == request && observed.Task.IsTerminal
                && observed.Task.Revision.Value > target.TaskRevision.Value
                && message.Request == request && message.Generation == target.Generation && message.Outcome is not null
                && message.Revision == observed.Task.Revision.Value
                && message.ExpectedTaskState == observed.Task.State;
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
        {
            Failure(logger, exception.GetType().Name);
            return false;
        }
    }

    public bool IsApplicationLifecycleCurrent(ApplicationLifecycleReview review)
    {
        lock (cancellationGate)
        {
            return ReferenceEquals(lifecycleReview, review) && lifecycleHeld && !review.ReleasePending && review.SourceCurrent()
                && !pendingClosed && (review.Operation == ApplicationLifecycleOperation.Exit || !lifecycleUnconfirmed)
                && lifecycleSubmissions.All(item => item.SourceCurrent());
        }
    }

    private void RequireLifecycleCurrent(ApplicationLifecycleReview review, bool exactWork)
    {
        if (!IsApplicationLifecycleCurrent(review) || exactWork && (review.Consumed
            || lifecycleRevision != review.WorkRevision
            || !review.Running.SequenceEqual(runningConversations.Values.Select(item => item.Status))
            || review.Pending.Any(expected => Snapshot(expected.Session, conversationLanes[expected.Session]).Revision != expected.Revision)))
        { throw new InvalidOperationException("The exact submitted work, original channel or private authority changed. Review again; no new stop was authorized."); }
    }

    private async Task ValidateLifecycleSourcesAsync(ApplicationLifecycleReview review, CancellationToken token)
    {
        foreach (var target in review.Work.Select(item => item.Session).Distinct())
        {
            var actual = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
            if (actual != target || !actual.Authority.IsActive)
            { throw new InvalidOperationException("A reviewed session's generation or ownership changed."); }
            lock (cancellationGate) { RequireLifecycleCurrent(review, exactWork: true); }
        }
        foreach (var work in review.Work)
        {
            var revision = review.Running.FirstOrDefault(item => item.Target.Request == work.Request)?.Target.TaskRevision
                ?? review.Pending.SelectMany(item => item.Turns)
                    .Single(item => item.Submission.Message.Request == work.Request).Submission.Task.Revision;
            var actual = await store.ReadTaskAsync(work.Request.SessionId, work.Request.TaskId, token).ConfigureAwait(false);
            if (actual is null || !actual.CurrentSource || actual.Generation != work.Session.Authority.Generation
                || actual.Task.Request != work.Request || actual.Task.Revision != revision)
            { throw new InvalidOperationException("The exact reviewed submitted task changed. No stop was accepted."); }
            lock (cancellationGate) { RequireLifecycleCurrent(review, exactWork: true); }
        }
        token.ThrowIfCancellationRequested();
    }

    public async Task ConfirmApplicationLifecycleAsync(ApplicationLifecycleReview review, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(review);
        RequireOriginalSource(review.Origin);
        await ValidateLifecycleSourcesAsync(review, token).ConfigureAwait(false);
        ConversationCancellationLease[] running = [];
        PendingConversation[] pending = [];
        LifecycleSubmission[] submissions = [];
        var signals = new List<Task>();
        Exception? stopFailure = null;
        // Only the call that accepts this Exit stop may close past an unconfirmed outcome it physically joined.
        var exitAccepted = false;
        try
        {
            lock (cancellationGate)
            {
                RequireLifecycleCurrent(review, exactWork: true);
                // Every audit and exact-set check precedes any continuation withdrawal.
                foreach (var work in review.Work)
                {
                    using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), work.Request.SessionId,
                        work.Request.TaskId, review.Origin), HostActivityLayer.Application, HostOperation.Request);
                    AuditPendingControl(review.Operation == ApplicationLifecycleOperation.StopAllWork
                        ? "work.stop-all-submitted" : "application.lifecycle-stop",
                        () => IsApplicationLifecycleCurrent(review), review.Origin);
                    RequireLifecycleCurrent(review, exactWork: true);
                    activity.Complete(HostOperationOutcome.Completed);
                }
                running = runningConversations.Values.ToArray();
                pending = conversationLanes.Values.SelectMany(item => item.Entries).ToArray();
                submissions = lifecycleSubmissions.ToArray();
                review.Consumed = true;
                review.Joining = true;
                exitAccepted = review.Operation == ApplicationLifecycleOperation.Exit;
                foreach (var entry in pending.Where(item => item.Phase == ConversationPendingPhase.Pending))
                {
                    entry.CancelRequested = true;
                    var lane = conversationLanes[entry.Target.Authority.SessionId];
                    lane.Paused = true;
                    lane.Pulse();
                }
                foreach (var lease in running)
                {
                    if (lease.Status.Phase is not (ConversationExecutionPhase.Waiting or ConversationExecutionPhase.Running)) { continue; }
                    try
                    {
                        signals.Add(lease.RequestCancellationAsync(() =>
                        {
                            if (!IsApplicationLifecycleCurrent(review))
                            { throw new InvalidOperationException("Original lifecycle authority was revoked before exact stop acceptance."); }
                        }));
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        stopFailure = exception;
                        if (review.Operation is not (ApplicationLifecycleOperation.StopAllWork or ApplicationLifecycleOperation.Exit))
                        { throw; }
                    }
                }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            stopFailure = exception;
        }
        if (review.Consumed)
        {
            try
            {
#pragma warning disable VSTHRD003 // These captured host-owned tasks finish off the UI context and must be physically joined.
                await Task.WhenAll(signals.Concat(running.Select(item => item.JoinPhysicalCompletionAsync()))
                    .Concat(submissions.Select(item => item.Completed.Task))
                    .Concat(pending.Select(item => item.Worker))).ConfigureAwait(false);
                var completed = await Task.WhenAll(pending.Select(item => item.Completed.Task)).ConfigureAwait(false);
                var physical = await Task.WhenAll(running.Select(item => item.JoinPhysicalCompletionAsync())).ConfigureAwait(false);
#pragma warning restore VSTHRD003
                if (physical.Any(item => item.Phase != ConversationExecutionPhase.Terminal)
                    || completed.Any(item => item.Failure is not null || item.Receipt is null))
                { throw new InvalidOperationException("Submitted work release or terminal retention is unconfirmed. No application effect is permitted."); }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                if (!await UnconfirmedReleaseAttributedAsync(signals, pending).ConfigureAwait(false))
                {
                    lock (cancellationGate) { RecordUnattributedUnconfirmed(); }
                }
                if (!exitAccepted)
                {
                    if (stopFailure is not null) { throw new AggregateException(stopFailure, exception); }
                    throw;
                }
                // Every captured resource has joined; Exit closes while the outcome stays unconfirmed for restart recovery.
                ExitWithUnconfirmedOutcome(logger, exception.GetType().Name);
            }
            finally
            {
                var facts = ImmutableArray.CreateBuilder<AllWorkStopResult.Original>();
                foreach (var lease in running)
                {
                    var physical = lease.JoinPhysicalCompletionAsync();
                    var terminal = physical.IsCompletedSuccessfully ? await physical.ConfigureAwait(false) : null;
                    facts.Add(new(lease.Target.Request, lease.CancellationAccepted,
                        terminal?.Phase == ConversationExecutionPhase.Terminal, terminal?.TaskState));
                }
                foreach (var entry in pending.Where(item => !running.Any(lease => lease.Target.Request == item.Retained!.Message.Request)))
                {
#pragma warning disable VSTHRD003 // The captured worker has joined; this reads its exact host-owned terminal result.
                    var terminal = await entry.Completed.Task.ConfigureAwait(false);
#pragma warning restore VSTHRD003
                    facts.Add(new(entry.Retained!.Message.Request, entry.CancelRequested,
                        terminal is { Failure: null, Receipt: not null }, terminal.Receipt?.Task.State));
                }
                review.Results = facts.ToImmutable();
                lock (cancellationGate)
                {
                    review.Joining = false;
                    if (review.ReleasePending) { ReleaseApplicationLifecycle(review); }
                }
            }
        }
        if (stopFailure is not null)
        {
            if (!exitAccepted)
            { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(stopFailure).Throw(); }
            ExitWithUnconfirmedOutcome(logger, stopFailure.GetType().Name);
        }
        foreach (var target in review.Work.Select(item => item.Session).Distinct())
        {
            if (await store.ReadMetadataAsync(target.Authority.SessionId, CancellationToken.None).ConfigureAwait(false) != target)
            { throw new InvalidOperationException("Reviewed session ownership changed during resource joins. No application effect is permitted."); }
        }
        lock (cancellationGate)
        {
            RequireLifecycleCurrent(review, exactWork: false);
            review.Joined = true;
        }
    }

    // Every unconfirmed running original records its own release. A failed signal, worker or other pending outcome stays unattributed.
    private async Task<bool> UnconfirmedReleaseAttributedAsync(List<Task> signals, PendingConversation[] pending)
    {
        var attributed = signals.TrueForAll(item => item.IsCompletedSuccessfully);
        foreach (var entry in pending)
        {
#pragma warning disable VSTHRD003 // The captured worker has joined; this reads its exact host-owned terminal result.
            var terminal = await entry.Completed.Task.ConfigureAwait(false);
#pragma warning restore VSTHRD003
            lock (cancellationGate)
            {
                attributed &= entry.Worker.IsCompletedSuccessfully & (terminal is { Failure: null, Receipt: not null }
                    | unconfirmedReleases.ContainsKey(entry.Retained!.Message.Request));
            }
        }
        return attributed;
    }

    private void ReleaseApplicationLifecycle(ApplicationLifecycleReview review)
    {
        lock (cancellationGate)
        {
            if (!ReferenceEquals(lifecycleReview, review)) { return; }
            if (review.Joining) { review.ReleasePending = true; return; }
            lifecycleReview = null;
            lifecycleHeld = false;
            foreach (var lane in conversationLanes.Values) { lane.Pulse(); }
        }
    }
}
