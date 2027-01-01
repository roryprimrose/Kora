using System.Diagnostics;

using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    private sealed class ConversationLane(SessionWorkspaceEntry target, long controlRevision) : IDisposable
    {
        internal Guid AdmissionId = Guid.NewGuid();
        internal SessionWorkspaceEntry Target = target;
        internal readonly SemaphoreSlim Admission = new(1, 1);
        internal readonly List<PendingConversation> Entries = [];
        internal TaskCompletionSource Changed = NewSignal();
        // Signalled when a lane entry registers its running lease, without advancing the user-visible lane revision.
        internal TaskCompletionSource RunningRegistered = NewSignal();
        internal long Revision;
        internal long ControlRevision = controlRevision;
        internal bool Paused
        {
            get;
            set { field = value; FailedPromptPause = null; TimeoutPause = null; ExpiredOnlyPause = false; }
        }
        // Only held messages that expired without being sent paused this lane, so a later timeout can still retry ahead.
        internal bool ExpiredOnlyPause;
        internal HostRequest? UnconfirmedPause;
        internal HostRequest? FailedPromptPause;
        // The settled native timeout that paused this lane; only it may be retried ahead of the held messages.
        internal HostRequest? TimeoutPause;
        internal bool PendingClearHeld;
        internal bool MarkDoneHeld;
        internal ConversationDispatchHoldReason ManualHoldReason;
        public void Dispose() => Admission.Dispose();
        internal void Pulse()
        {
            Revision++;
            var previous = Changed;
            Changed = NewSignal();
            previous.TrySetResult();
        }
    }

    internal sealed class PendingConversation(SessionWorkspaceEntry target, IReadOnlyList<HostRequest> predecessors, Action? accepted,
        RetryIntent? retry, FreshOrdinaryIntent? fresh)
    {
        internal RetryIntent? Retry { get; } = retry;
        internal ConversationRetryReview? NativeRetry { get; init; }
        internal bool IsRetry => Retry is not null || NativeRetry is not null;
        internal ConversationContinuation? Continuation { get; init; }
        internal FreshOrdinaryIntent? Fresh { get; } = fresh;
        internal bool BareOrdinaryText;
        internal bool OrdinaryPrompt { get; init; }
        internal SessionPermissionPolicy? ReadbackPermission;
        internal SessionWorkspaceEntry Target { get; } = target;
        internal IReadOnlyList<HostRequest> Predecessors { get; } = predecessors;
        internal readonly TaskCompletionSource<ConversationQueuedSubmission> Accepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource AdmissionReleased = NewSignal();
        internal readonly TaskCompletionSource<ConversationTurnCompletion> Completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal ConversationSubmissionReceipt? Retained;
        internal DateTimeOffset ExpiresAt;
        internal ConversationPendingPhase Phase;
        internal bool CancelRequested;
        // The running lease registered for this entry's dispatched turn, observed by a later Stop and send.
        internal ConversationCancellationLease? RunningLease;
        // A later Stop and send cancelled this turn; that cancellation alone does not hold later dispatch.
        internal bool Superseded;
        internal Func<bool>? PendingCancellationCurrent;
        internal SessionWorkspaceEntry? PendingCancellationTarget;
        internal ActivityLink Cause;
        internal Action? OnAccepted { get; } = accepted;
        internal Task Worker = Task.CompletedTask;
        internal TaskResponseOutputReview? Output;
        internal ConversationQuestionPresenter? QuestionPresenter;
        internal DateTimeOffset OutputCreatedAt;
        internal DateTimeOffset OutputExpiresAt;
        // The executing turn's clock: paused host waits and check-ins extend output freshness like its context.
        internal ModelTurnLifetime? OutputLifetime;
        internal long OutputControlRevision;
    }

    private readonly Dictionary<HostId<SessionIdentity>, ConversationLane> conversationLanes = [];
    private readonly CancellationTokenSource pendingLifetime = new();
    private readonly List<Task> pendingWorkers = [];
    private bool pendingClosed;
    private Task? pendingDisposal;
    public event Action<ConversationPendingSnapshot>? PendingConversationChanged;
    public event Action<SessionWorkspaceEntry, ConversationTurnCompletion>? SubmittedConversationCompleted;

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD003",
        Justification = "The host-owned worker signals acceptance off the UI context; all continuations are asynchronous.")]
    public Task<ConversationQueuedSubmission> SubmitQueuedAsync(SessionWorkspaceEntry target, string body,
        Func<bool> admitted, CancellationToken token, Func<CancellationToken, Task>? validateSource = null,
        IEnumerable<ActivityLink>? links = null, RequestOrigin origin = RequestOrigin.LocalUi, bool localAnswer = false,
        Action? accepted = null, TaskResponseOutputReview? taskOutput = null,
        ConversationQuestionPresenter? questionPresenter = null, PromptSubmissionMode mode = PromptSubmissionMode.Queue,
        ConversationContinuation? continuation = null) =>
        SubmitQueuedCoreAsync(target, body, admitted, validateSource, links, origin, localAnswer, accepted, null, token,
            taskOutput, questionPresenter: questionPresenter, mode: mode, continuation: continuation);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD003",
        Justification = "The host-owned worker signals acceptance off the UI context; all continuations are asynchronous.")]
    private async Task<ConversationQueuedSubmission> SubmitQueuedCoreAsync(SessionWorkspaceEntry target, string body,
        Func<bool> admitted, Func<CancellationToken, Task>? validateSource,
        IEnumerable<ActivityLink>? links, RequestOrigin origin, bool localAnswer, Action? accepted, RetryIntent? retry,
        CancellationToken token, TaskResponseOutputReview? taskOutput = null, FreshOrdinaryIntent? fresh = null,
        SessionPermissionPolicy? readbackPermission = null, ConversationQuestionPresenter? questionPresenter = null,
        PromptSubmissionMode mode = PromptSubmissionMode.Queue, ConversationRetryReview? nativeRetry = null,
        ConversationContinuation? continuation = null)
    {
        RequireOriginalSource(origin);
        if (!Enum.IsDefined(mode)) { throw new ArgumentOutOfRangeException(nameof(mode)); }
        ConversationLane lane;
        lock (cancellationGate)
        {
            ObjectDisposedException.ThrowIf(pendingClosed, this);
            RequireConversationDispatchOpen(target.Authority.SessionId);
            lane = GetConversationLane(target);
            if (nativeRetry is { Queued: null } && lane.Entries.Count != 0)
            { throw new InvalidOperationException("Native retry cannot hide or resume other submitted work."); }
        }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, pendingLifetime.Token);
        linked.Token.ThrowIfCancellationRequested();
        if (!await lane.Admission.WaitAsync(0, linked.Token).ConfigureAwait(false))
        { throw new InvalidOperationException("This conversation is already accepting a submitted request. Wait for its acceptance before submitting another."); }
        ConversationQueuedSubmission submitted;
        PendingConversation? pending = null;
        PendingConversation? stopTarget;
        try
        {
            lock (cancellationGate)
            {
                ObjectDisposedException.ThrowIf(pendingClosed, this);
                RequireConversationDispatchOpen(target.Authority.SessionId);
                if (retry?.Dispatch is { } reviewed && Snapshot(target.Authority.SessionId, lane).DispatchControl != reviewed)
                { throw new RetryDispatchChangedException(); }
                if (continuation is not null && (ContinuationStore is null || origin != RequestOrigin.LocalUi
                    || !continuation.IsDistinct(body) || !ContinuationCurrent(target, lane, continuation)))
                { throw new InvalidOperationException("The independent request or earlier work changed before submission."); }
                var queuedRetry = nativeRetry?.Queued is not null;
                if (queuedRetry && !QueuedTimeoutTailCurrent(lane, nativeRetry!))
                { throw new InvalidOperationException("The waiting messages changed after retry review."); }
                if (lane.Entries.Count == 0) { lane.ControlRevision = access.ControlRevision; lane.Target = target; }
                if (lane.Entries.Count(item => item.Phase == ConversationPendingPhase.Pending) >= SessionQueueLimits.MaximumPendingPerSession)
                { throw new InvalidOperationException("The conversation queue is full. Remove or defer pending work; nothing was evicted."); }
                // A retry ahead of held messages has no predecessor, so it takes the fresh per-send admission check.
                pending = new(target, queuedRetry ? [] : lane.Entries.Where(item => item.Retained is not null)
                    .Select(item => item.Retained!.Message.Request).ToArray(), accepted, retry, fresh)
                { Output = taskOutput, ReadbackPermission = readbackPermission, QuestionPresenter = questionPresenter,
                    NativeRetry = nativeRetry, Continuation = continuation,
                    OrdinaryPrompt = origin == RequestOrigin.LocalUi && taskOutput is null
                        && (nativeRetry is not null || validateSource is null && continuation is null) };
                // At most one entry dispatches at a time; Stop and send places the new prompt directly behind it.
                stopTarget = mode == PromptSubmissionMode.StopAndSend
                    ? lane.Entries.Find(item => item.Phase == ConversationPendingPhase.Dispatching) : null;
                var waiting = lane.Entries.FindIndex(item => item.Phase == ConversationPendingPhase.Pending);
                lane.Entries.Insert(queuedRetry ? 0
                    : mode == PromptSubmissionMode.StopAndSend && waiting >= 0 ? waiting : lane.Entries.Count, pending);
                // The worker owns the original source token, issuer and terminal join, not the acceptance caller.
                pending.Worker = RunPendingConversationAsync(lane, pending, body, admitted,
                    validateSource, links?.ToArray(), origin, localAnswer, token);
                pendingWorkers.RemoveAll(item => item.IsCompletedSuccessfully);
                pendingWorkers.Add(pending.Worker);
            }
            submitted = await pending.Accepted.Task.ConfigureAwait(false);
        }
        finally
        {
            lane.Admission.Release();
            pending?.AdmissionReleased.TrySetResult();
        }
        if (mode != PromptSubmissionMode.StopAndSend || submitted.Receipt.Message.Outcome is not null) { return submitted; }
        // Only an accepted replacement may stop earlier work; a refused prompt leaves the running turn untouched.
        ConversationStopOutcome stop;
        try { stop = await StopAheadAsync(lane, stopTarget, origin, admitted, linked.Token).ConfigureAwait(false); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The replacement stays accepted; the caller reports that the earlier turn was not stopped.
            Failure(logger, exception.GetType().Name);
            stop = ConversationStopOutcome.NotStopped;
        }
        return new(submitted.Receipt, submitted.Position, submitted.Completion) { Stop = stop };
    }

    /// <summary>Cancels the lane turn that was dispatching when an accepted Stop and send prompt was placed behind it.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD003",
        Justification = "Waits only for this host-owned lane's registration or the earlier turn's completion signal.")]
    private async Task<ConversationStopOutcome> StopAheadAsync(ConversationLane lane, PendingConversation? running,
        RequestOrigin origin, Func<bool> admitted, CancellationToken token)
    {
        if (running is null) { return ConversationStopOutcome.NothingRunning; }
        while (true)
        {
            ConversationCancellationLease? lease;
            Task registered;
            lock (cancellationGate)
            {
                if (running.Completed.Task.IsCompleted) { return ConversationStopOutcome.NothingRunning; }
                running.Superseded = true;
                lease = running.RunningLease;
                registered = lane.RunningRegistered.Task;
            }
            if (lease is not null)
            {
                await CancelRunningLeaseAsync(lease, lease.Target, admitted, origin, token).ConfigureAwait(false);
                return ConversationStopOutcome.Stopped;
            }
            // Dispatch precedes lease registration by source revalidation; wait for either registration or completion.
            await Task.WhenAny(registered, running.Completed.Task).WaitAsync(token).ConfigureAwait(false);
        }
    }

    private async Task<ConversationSubmissionReceipt> SubmitOrdinaryQueuedAndJoinAsync(SessionWorkspaceEntry target,
        string body, Func<bool> admitted, Func<CancellationToken, Task>? validateSource,
        IEnumerable<ActivityLink>? links, RequestOrigin origin, CancellationToken token, bool localAnswer = false,
        Action? accepted = null, TaskResponseOutputReview? taskOutput = null,
        PromptSubmissionMode mode = PromptSubmissionMode.Queue, Action<ConversationStopOutcome>? stopped = null)
    {
        var submitted = await SubmitQueuedAsync(target, body, admitted, token, validateSource, links, origin, localAnswer, accepted,
            taskOutput, mode: mode).ConfigureAwait(false);
        stopped?.Invoke(submitted.Stop);
        if (submitted.Position > 0) { return submitted.Receipt; }
        try { return (await submitted.Completion.WaitAsync(token).ConfigureAwait(false)).RequireReceipt(); }
        catch (OperationCanceledException exception) when (token.IsCancellationRequested)
        { throw new ConversationSubmissionUnconfirmedException(submitted.Receipt.Message.Request, exception); }
    }

    private async Task RunPendingConversationAsync(ConversationLane lane, PendingConversation pending,
        string body, Func<bool> admitted, Func<CancellationToken, Task>? validateSource,
        ActivityLink[]? links, RequestOrigin origin, bool localAnswer, CancellationToken token)
    {
        ConversationTurnCompletion completion;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, pendingLifetime.Token);
        try
        {
            var receipt = await SubmitOrdinaryWithScopeAsync(pending.Target, body, admitted,
                validateSource, links, origin, localAnswer, pending, linked.Token).ConfigureAwait(false);
            await PresentTaskResponseOutputAsync(pending, receipt, admitted, validateSource, linked.Token).ConfigureAwait(false);
            completion = new(receipt, null);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            completion = new(null, exception);
        }
        try
        {
            lock (cancellationGate)
            {
                lane.Entries.Remove(pending);
                var outcome = completion.Receipt?.Message.Outcome;
                if (!lane.Paused && outcome == ModelTurnOutcome.Unknown)
                { lane.UnconfirmedPause = completion.Receipt!.Message.Request; }
                var wasPaused = lane.Paused;
                var timeoutPause = lane.TimeoutPause;
                var expiredOnlyPause = lane.ExpiredOnlyPause;
                if (pending.Retained is not null && outcome != ModelTurnOutcome.Succeeded
                    && !(pending.Superseded && outcome == ModelTurnOutcome.Cancelled))
                {
                    lane.Paused = true;
                    if (!wasPaused && completion.Receipt?.Message is { RetryModel: not null } failed)
                    { lane.FailedPromptPause = failed.Request; }
                }
                if (pending.Retained is not null && completion.Receipt?.Message is { } finished)
                {
                    // A retry sits after the held messages, so only an original timeout can be retried ahead of them.
                    // A held message that expires without being sent keeps that offer; it stays in the chat as expired.
                    // A held message that expires before an earlier timeout pauses the lane keeps the offer for that timeout too.
                    var expiredUnsent = pending.Phase == ConversationPendingPhase.Pending && pending.NativeRetry is null
                        && finished is { Outcome: ModelTurnOutcome.Denied, Reason: ModelTurnReason.ContextExpired, Execution: null };
                    lane.TimeoutPause = pending.NativeRetry?.Queued is not null ? null
                        : (!wasPaused || expiredOnlyPause && timeoutPause is null)
                            && pending.OrdinaryPrompt && pending.Continuation is null && IsNativeTimeout(finished)
                            ? finished.Request
                        : wasPaused && expiredUnsent ? timeoutPause : lane.TimeoutPause;
                    lane.ExpiredOnlyPause = expiredUnsent && (!wasPaused || expiredOnlyPause);
                }
                lane.Pulse();
                if (!pending.Accepted.Task.IsCompleted)
                {
                    if (completion.Failure is { } failure) { pending.Accepted.TrySetException(failure); }
                    else { pending.Accepted.TrySetResult(new(completion.Receipt!, 0, pending.Completed.Task)); }
                }
                PendingConversationChanged?.Invoke(Snapshot(pending.Target.Authority.SessionId, lane));
            }
            if (completion.Receipt is not null || completion.Failure is ConversationSubmissionUnconfirmedException)
            { SubmittedConversationCompleted?.Invoke(pending.Target, completion); }
            if (completion.Receipt is { } receipt)
            { await TryPromoteTitleAsync(pending, receipt, origin, admitted, linked.Token).ConfigureAwait(false); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            completion = completion with { Failure = completion.Failure ?? exception };
            lock (cancellationGate) { lane.Paused = true; lane.Pulse(); }
        }
        pending.Completed.TrySetResult(completion);
    }

    private async Task<ModelTurnReason> AwaitPendingDispatchAsync(PendingConversation pending,
        ConversationSubmissionReceipt retained, ModelContextEnvelope context, Func<bool> live, CancellationToken token)
    {
        ConversationLane lane;
        lock (cancellationGate)
        {
            if (!live()) { throw new InvalidOperationException("Original submitted source authority changed before pending acceptance."); }
            lane = conversationLanes[pending.Target.Authority.SessionId];
            pending.Retained = retained;
            pending.ExpiresAt = context.ExpiresAt;
            pending.Cause = new(HostActivity.RequireCurrent().Activity!.Context);
            pending.OnAccepted?.Invoke();
            // A retry ahead of held messages dispatches while the lane stays paused for them.
            var ahead = pending.NativeRetry?.Queued is not null;
            if ((pending.NativeRetry is { Queued: null } or { Queued.Waiting.Length: 0 } || pending.Continuation is not null
                    && lane.Revision == pending.Continuation.Control.LaneRevision)
                && lane.Entries.Count == 1)
            { lane.Paused = false; lane.UnconfirmedPause = null; }
            if (!lifecycleHeld && (!lane.Paused || ahead) && !lane.PendingClearHeld && !lane.MarkDoneHeld
                && lane.ManualHoldReason == ConversationDispatchHoldReason.None
                && ReferenceEquals(lane.Entries[0], pending))
            { pending.Phase = ConversationPendingPhase.Dispatching; }
            lane.Pulse();
            var snapshot = Snapshot(pending.Target.Authority.SessionId, lane);
            pending.Accepted.TrySetResult(new(retained, snapshot.Turns.Single(item => item.Submission == retained).Position, pending.Completed.Task));
            PendingConversationChanged?.Invoke(Snapshot(pending.Target.Authority.SessionId, lane));
        }
        while (true)
        {
            Task changed;
            TimeSpan remaining;
            lock (cancellationGate)
            {
                ExpireLifecycleBarrier();
                if (pending.CancelRequested) { return ModelTurnReason.CallerCancelled; }
                remaining = pending.ExpiresAt - time.GetUtcNow();
                if (remaining <= TimeSpan.Zero || time.GetUtcNow() < context.CreatedAt) { return ModelTurnReason.ContextExpired; }
                token.ThrowIfCancellationRequested();
                if (!lifecycleHeld && (!lane.Paused || pending.NativeRetry?.Queued is not null)
                    && !lane.PendingClearHeld && !lane.MarkDoneHeld
                    && (lane.ManualHoldReason == ConversationDispatchHoldReason.None || pending.Phase == ConversationPendingPhase.Dispatching)
                    && ReferenceEquals(lane.Entries[0], pending))
                {
                    pending.Phase = ConversationPendingPhase.Dispatching;
                    lane.Pulse();
                    PendingConversationChanged?.Invoke(Snapshot(pending.Target.Authority.SessionId, lane));
                    return ModelTurnReason.None;
                }
                changed = lane.Changed.Task;
            }
            try { await changed.WaitAsync(remaining, time, token).ConfigureAwait(false); }
            catch (TimeoutException) { return ModelTurnReason.ContextExpired; }
        }
    }

    private static ConversationPendingSnapshot Snapshot(HostId<SessionIdentity> session, ConversationLane lane)
    {
        var position = 0;
        return new(session, lane.Revision, lane.Paused,
            [.. lane.Entries.Where(item => item.Retained is not null).Select(item => new ConversationPendingTurn(
                item.Retained!, item.ExpiresAt, item.Phase,
                item.Phase == ConversationPendingPhase.Dispatching ? 0 : ++position))])
        {
            ControlRevision = lane.ControlRevision,
            DispatchControl = new(lane.Target, lane.AdmissionId, lane.Revision, lane.ControlRevision),
            ManualHoldReason = lane.ManualHoldReason,
        };
    }

    private ConversationLane GetConversationLane(SessionWorkspaceEntry target, bool refreshed = false)
    {
        if (conversationLanes.TryGetValue(target.Authority.SessionId, out var lane))
        {
            if (lane.Target.Authority.Generation == target.Authority.Generation) { return lane; }
            if (!refreshed || lane.Entries.Count != 0)
            { throw new InvalidOperationException("Refresh the exact current conversation generation after its preceding submitted work has joined."); }
            lane.AdmissionId = Guid.NewGuid();
            lane.Target = target;
            lane.ManualHoldReason = ConversationDispatchHoldReason.None;
            lane.Pulse();
            return lane;
        }
        lane = new(target, access.ControlRevision);
        conversationLanes[target.Authority.SessionId] = lane;
        return lane;
    }

    private IConversationContinuationStore? ContinuationStore => conversations as IConversationContinuationStore;

    internal async Task<ConversationContinuation?> InspectContinuationAsync(SessionWorkspaceEntry target,
        Func<bool> admitted, CancellationToken token)
    {
        if (ContinuationStore is not { } reader) { return null; }
        var pending = await ReadPendingConversationAsync(target, admitted, token).ConfigureAwait(false);
        if (pending.DispatchControl is not { } control || !pending.Turns.IsEmpty) { return null; }
        var observed = await reader.InspectContinuationAsync(control, token).ConfigureAwait(false);
        lock (cancellationGate)
        {
            return observed is not null && admitted() && conversationLanes.TryGetValue(target.Authority.SessionId, out var lane)
                && ContinuationCurrent(target, lane, observed) ? observed : null;
        }
    }

    private bool ContinuationCurrent(SessionWorkspaceEntry target, ConversationLane lane, ConversationContinuation observed)
    {
        var session = target.Authority.SessionId;
        return access.CanInspect && access.CanControl && !pendingClosed && !lifecycleHeld
            && !stopAndDeleteHolds.Contains(session) && !runningConversations.ContainsKey(session)
            && lane.Entries.Count == 0 && !lane.MarkDoneHeld && !lane.PendingClearHeld
            && lane.ManualHoldReason == ConversationDispatchHoldReason.None
            && (!lane.Paused || lane.UnconfirmedPause is { } previous && observed.Unconfirmed.ContainsKey(previous))
            && observed.Control.Target == target && observed.Control.ControlRevision == access.ControlRevision
            && Snapshot(session, lane).DispatchControl == observed.Control && ProviderAdmitsSession(session);
    }

    public async Task<ConversationPendingSnapshot> ReadPendingConversationAsync(SessionWorkspaceEntry target,
        Func<bool> admitted, CancellationToken token)
    {
        var revision = access.ControlRevision;
        bool Live() => access.CanInspect && access.ControlRevision == revision && admitted();
        var actual = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!Live() || actual != target) { throw new InvalidOperationException("Refresh the exact private conversation before reading its submitted work."); }
        lock (cancellationGate)
        {
            ObjectDisposedException.ThrowIf(pendingClosed, this);
            if (conversationLanes.TryGetValue(target.Authority.SessionId, out var preceding)
                && preceding.Target.Authority.Generation != target.Authority.Generation && preceding.Entries.Count != 0)
            {
                return Snapshot(target.Authority.SessionId, preceding) with { ControlRevision = revision, DispatchControl = null };
            }
            var lane = GetConversationLane(target, refreshed: true);
            lane.Target = target;
            lane.ControlRevision = revision;
            return Snapshot(target.Authority.SessionId, lane);
        }
    }

    public async Task<ConversationPendingSnapshot> SetManualDispatchHoldAsync(ConversationDispatchControl expected,
        ConversationDispatchHoldReason reason, Func<bool> admitted, CancellationToken token,
        RequestOrigin origin = RequestOrigin.LocalUi)
    {
        RequireOriginalSource(origin);
        if (!Enum.IsDefined(reason)) { throw new ArgumentOutOfRangeException(nameof(reason)); }
        var target = expected.Target;
        bool Live() => access.CanInspect && access.CanControl && access.ControlRevision == expected.ControlRevision
            && admitted() && !token.IsCancellationRequested;
        if (!Live()) { throw new InvalidOperationException("Original private dispatch-control admission changed. Refresh exact submitted work."); }
        var actual = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        lock (cancellationGate)
        {
            ObjectDisposedException.ThrowIf(pendingClosed, this);
            RequireConversationDispatchOpen(target.Authority.SessionId);
            if (!Live() || actual != target || !target.Authority.IsActive
                || !conversationLanes.TryGetValue(target.Authority.SessionId, out var lane)
                || lane.Target != target || lane.AdmissionId != expected.AdmissionId
                || lane.Revision != expected.LaneRevision || lane.ManualHoldReason == reason)
            { throw new InvalidOperationException("The exact Active conversation dispatch observation changed. Refresh before a new deliberate decision."); }
            bool Current() => Live() && lane.Revision == expected.LaneRevision;
            using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
                new(Guid.NewGuid()), origin), HostActivityLayer.Application, HostOperation.Request);
            AuditPendingControl(reason == ConversationDispatchHoldReason.None
                ? "conversation.manual-dispatch-release" : "conversation.manual-dispatch-hold", Current, origin);
            lane.ManualHoldReason = reason;
            lane.Pulse();
            var snapshot = Snapshot(target.Authority.SessionId, lane);
            PendingConversationChanged?.Invoke(snapshot);
            activity.Complete(HostOperationOutcome.Completed);
            return snapshot;
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD003",
        Justification = "Joins only the addressed host-owned pending worker off the UI context, never an active provider.")]
    public async Task<ConversationSubmissionReceipt> CancelPendingConversationAsync(SessionWorkspaceEntry target,
        ConversationPendingTurn expected, long revision, Func<bool> admitted, CancellationToken token,
        RequestOrigin origin = RequestOrigin.LocalUi)
    {
        RequireOriginalSource(origin);
        var control = access.ControlRevision;
        bool Live() => access.CanControl && access.ControlRevision == control && admitted();
        var actual = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        PendingConversation pending;
        lock (cancellationGate)
        {
            RequireConversationDispatchOpen(target.Authority.SessionId);
            if (!Live() || actual != target || !target.Authority.IsActive
                || !conversationLanes.TryGetValue(target.Authority.SessionId, out var lane)
                || lane.Revision != revision
                || !Snapshot(target.Authority.SessionId, lane).Turns.Contains(expected)
                || expected.Phase != ConversationPendingPhase.Pending)
            { throw new InvalidOperationException("The exact pending request changed. Refresh before cancelling; active work has its separate stop control."); }
            pending = lane.Entries.Single(item => item.Retained == expected.Submission);
            using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
                expected.Submission.Task.Request.TaskId, origin), HostActivityLayer.Application, HostOperation.Request,
                [pending.Cause]);
            AuditPendingControl("conversation.pending-cancel", Live, origin);
            RequestPendingCancellation(pending, target, Live);
            lane.Paused = true;
            lane.Pulse();
            activity.Complete(HostOperationOutcome.Completed);
        }
        return (await pending.Completed.Task.ConfigureAwait(false)).RequireReceipt();
    }

    private static void RequestPendingCancellation(PendingConversation pending, SessionWorkspaceEntry target, Func<bool> current)
    {
        pending.PendingCancellationCurrent = current;
        pending.PendingCancellationTarget = target;
        pending.CancelRequested = true;
    }

    public async Task ResumePendingConversationAsync(SessionWorkspaceEntry target, long revision,
        Func<bool> admitted, CancellationToken token, RequestOrigin origin = RequestOrigin.LocalUi)
    {
        RequireOriginalSource(origin);
        var control = access.ControlRevision;
        bool Live() => access.CanControl && access.ControlRevision == control && admitted();
        var actual = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        lock (cancellationGate)
        {
            RequireConversationDispatchOpen(target.Authority.SessionId);
            if (!Live() || actual != target || !target.Authority.IsActive
                || !conversationLanes.TryGetValue(target.Authority.SessionId, out var lane)
                || lane.Revision != revision || !lane.Paused)
            { throw new InvalidOperationException("Refresh the exact held queue before explicitly resuming. No authority was renewed."); }
            using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
                new(Guid.NewGuid()), origin), HostActivityLayer.Application, HostOperation.Request);
            AuditPendingControl("conversation.pending-resume", Live, origin);
            lane.Paused = false;
            lane.UnconfirmedPause = null;
            lane.Pulse();
            PendingConversationChanged?.Invoke(Snapshot(target.Authority.SessionId, lane));
            activity.Complete(HostOperationOutcome.Completed);
        }
    }

    private void AuditPendingControl(string action, Func<bool> live, RequestOrigin origin)
    {
        var audit = cancellationAudit ?? throw new InvalidOperationException("Trusted work-control audit is unavailable.");
        var requested = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
            action, SecurityAuditOutcome.Requested,
            origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
            HostActivity.RequireCurrent().Request.TaskId.Value.ToString("D"));
        audit.Write(requested);
        if (!live()) { audit.Write(requested.WithOutcome(SecurityAuditOutcome.Denied)); throw new InvalidOperationException("Original work-control authority changed during audit."); }
        audit.Write(requested.WithOutcome(SecurityAuditOutcome.Succeeded));
        if (!live()) { throw new InvalidOperationException("Original work-control authority changed after audit."); }
    }

    public ValueTask DisposeAsync()
    {
        lock (cancellationGate) { return new(pendingDisposal ??= DisposePendingAsync()); }
    }

    private async Task DisposePendingAsync()
    {
        Task[] workers;
        lock (cancellationGate)
        {
            pendingClosed = true;
            workers = [.. pendingWorkers, .. titleWorkers];
        }
        try { await pendingLifetime.CancelAsync().ConfigureAwait(false); }
        catch (Exception exception)
        {
            Failure(logger, exception.GetType().Name);
            throw;
        }
        finally
        {
            try { await Task.WhenAll(workers).ConfigureAwait(false); }
            finally
            {
                foreach (var lane in conversationLanes.Values)
                {
                    await lane.Admission.WaitAsync().ConfigureAwait(false);
                    lane.Dispose();
                }
                pendingLifetime.Dispose();
            }
        }
    }
}
