using System.Diagnostics;
using System.Text;

using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Presentation;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

namespace Kora.Application.Hosting;

public sealed partial class SessionWorkspaceService(
    ISessionWorkspaceStore store, HostTaskCoordinator tasks,
    ISessionWorkspaceAccess access, ILogger<SessionWorkspaceService> logger,
    SessionQueueService? queue = null, TimeProvider? overviewTime = null)
{
    public event Action<HostTaskObservation>? WaitingTaskCancelled;
    public event Action<HostId<SessionIdentity>>? SessionRetired;
    public event Action<HostId<SessionIdentity>>? SessionLifecycleChanged;
    internal event Action<HostId<SessionIdentity>, WorkSessionAuthorization?>? LifecyclePresentationChanged;
    internal Func<WorkSessionAuthorization, Func<bool>>? CaptureLifecycleInput { get; set; }
    public event Action<HostId<SessionIdentity>>? SessionMetadataChanging;
    private readonly Lock nameControlGate = new();
    private readonly Dictionary<HostId<SessionIdentity>, (long Revision, int Pending)> nameControls = [];

    internal (long Revision, bool Pending) ObserveNameControl(HostId<SessionIdentity> session)
    {
        (long Revision, int Pending) state;
        lock (nameControlGate) { nameControls.TryGetValue(session, out state); }
        lock (dispositionGate)
        { return (state.Revision, state.Pending != 0 || pendingDisposition?.Preview.Session.Authority.SessionId == session); }
    }

    private NameControlLease BeginNameControl(HostId<SessionIdentity> session)
    {
        lock (nameControlGate)
        {
            nameControls.TryGetValue(session, out var state);
            nameControls[session] = (checked(state.Revision + 1), checked(state.Pending + 1));
        }
        return new(this, session);
    }

    private sealed class NameControlLease(SessionWorkspaceService owner, HostId<SessionIdentity> session) : IDisposable
    {
        public void Dispose()
        {
            lock (owner.nameControlGate)
            {
                var state = owner.nameControls[session];
                owner.nameControls[session] = (state.Revision, state.Pending - 1);
            }
        }
    }

    /// <summary>Raised after any route adds, renames, finishes, resumes or removes a session, so session lists stay current.</summary>
    public event EventHandler? SessionListChanged
    {
        add { if (store is ISessionListChangeSource source) { source.SessionListChanged += value; } }
        remove { if (store is ISessionListChangeSource source) { source.SessionListChanged -= value; } }
    }
    private SessionRetentionService? retention;
    public void BindRetention(SessionRetentionService service)
    {
        retention = service;
        service.Revoking += InvalidateWorkOverview;
    }
    private Kora.Application.Interaction.LocalEventBroker? localEvents;
    public void BindLocalEvents(Kora.Application.Interaction.LocalEventBroker broker) => localEvents = broker;

    private void NotifyCancellation(HostTaskObservation observation) => WaitingTaskCancelled?.Invoke(observation);
    public Task<SessionWorkSnapshot> ReadWorkAsync(HostId<SessionIdentity> session, CancellationToken token) =>
        ReadAsync(async () =>
        {
            var snapshot = queue is not null ? await queue.ReadWorkAsync(session, access.ControlRevision, token).ConfigureAwait(false)
                : await (store as ISessionWorkStore
                ?? throw new InvalidOperationException("The authoritative work snapshot service is unavailable."))
                .ReadWorkAsync(session, access.ControlRevision, new SessionQueueLimits(), token).ConfigureAwait(false);
            snapshot.RequireSubject(session);
            return snapshot;
        }, token);
    public Task<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken token) =>
        ReadAsync(() => store.ReadSessionsAsync(after, limit, token), token);

    public Task<SessionPage<SessionWorkspaceEntry>> ReadMetadataAsync(Guid? after, int limit, CancellationToken token) =>
        ReadAsync(() => store.ReadMetadataPageAsync(after, limit, token), token);

    public Task<SessionWorkspaceEntry> CreateAsync(SessionName name, RequestOrigin origin, CancellationToken token,
        IEnumerable<ActivityLink>? activityLinks = null) =>
        ControlAsync(new(Guid.NewGuid()), origin,
            (request, eligible) => store.CreateNamedSessionAsync(request, name, eligible, token), token,
            activityLinks: activityLinks);

    public async Task<SessionWorkspaceEntry> CreateAutomaticChatAsync(RequestOrigin origin, CancellationToken token,
        IEnumerable<ActivityLink>? activityLinks = null) =>
        (await CreateAutomaticChatWithReceiptAsync(origin, token, activityLinks).ConfigureAwait(false)).Session;

    public Task<NewChatReceipt> CreateAutomaticChatWithReceiptAsync(RequestOrigin origin, CancellationToken token,
        IEnumerable<ActivityLink>? activityLinks = null) =>
        ControlAsync(new(Guid.NewGuid()), origin, async (request, eligible) =>
        {
            var receipt = await store.CreateAutomaticSessionAsync(request, eligible, token).ConfigureAwait(false);
            ValidateNewChatReceipt(request, receipt);
            return receipt;
        }, token, activityLinks: activityLinks);

    public Task<NewChatReceipt?> CreateAutomaticChatIfNoActiveAsync(RequestOrigin origin, Func<bool> admitted,
        CancellationToken token, IEnumerable<ActivityLink>? activityLinks = null) =>
        ControlAsync(new(Guid.NewGuid()), origin, async (request, eligible) =>
        {
            var receipt = await store.CreateAutomaticSessionIfNoActiveAsync(request, eligible, token).ConfigureAwait(false);
            if (receipt is not null) { ValidateNewChatReceipt(request, receipt); }
            return receipt;
        }, token, additionalAdmission: admitted, activityLinks: activityLinks,
            terminalState: receipt => receipt is null ? HostTaskState.Denied : HostTaskState.Succeeded);

    /// <summary>Records no task. Call it before <see cref="CreateAutomaticChatIfNoActiveAsync"/> so an ordinary
    /// delete that leaves an Active chat does not record a refused creation.</summary>
    public Task<bool> HasListedActiveChatAsync(CancellationToken token) =>
        ReadAsync(() => store.HasListedActiveConversationAsync(token), token);

    private static void ValidateNewChatReceipt(HostRequest request, NewChatReceipt receipt)
    {
        if (receipt.Session.Authority.SessionId != request.SessionId)
        { throw new InvalidDataException("The creation receipt belongs to a different session."); }
        receipt.Permission.Validate(receipt.Session.Authority);
    }

    internal Task<SessionWorkspaceEntry> SetAutomaticNameAsync(SessionWorkspaceEntry expected, SessionName name,
        SessionNameSource source, string? prompt, Core.Conversation.ConversationMessage? answer,
        RequestOrigin origin, Func<bool> admitted, CancellationToken token)
    {
        return ControlAsync(expected.Authority.SessionId, origin, Apply, token, admitted,
            existingSubject: true, terminalCommitted: true, finalizeIncompleteOnFailure: true, automaticName: true);

        async ValueTask<SessionWorkspaceEntry> Apply(HostRequest request, Func<bool> eligible)
        {
            try
            {
                return await store.SetAutomaticSessionNameAsync(request, expected, name, source, prompt, answer,
                    eligible, token).ConfigureAwait(false);
            }
            catch (IOException exception) when (eligible())
            {
                var actual = await store.ReadMetadataAsync(request.SessionId, CancellationToken.None).ConfigureAwait(false);
                var observed = await store.ReadTaskAsync(request.SessionId, request.TaskId, CancellationToken.None).ConfigureAwait(false);
                if (!eligible()) { throw; }
                if (observed?.Task.Request == request && observed.Task.State == HostTaskState.Succeeded
                    && observed.Task.Revision.Value == 2 && actual.Authority == expected.Authority
                    && actual.Metadata is { } metadata && expected.Metadata is { } previous
                    && metadata.Revision.Value == previous.Revision.Value + 1
                    && metadata.NameSource == source && metadata.Name == name)
                { return actual; }
                if (actual == expected && observed?.Task.Request == request
                    && observed.Task.State == HostTaskState.IntentRecorded && observed.Task.Revision.Value == 1)
                { throw new InvalidOperationException("The automatic name write did not commit; its original source is unchanged.", exception); }
                throw;
            }
        }
    }

    public Task<SessionWorkspaceEntry> RenameAsync(HostId<SessionIdentity> session, HostRevision expectedGeneration,
        long expectedMetadataRevision, SessionName name, RequestOrigin origin, CancellationToken token)
    {
        SessionMetadataChanging?.Invoke(session);
        return ControlAsync(session, origin,
            (request, eligible) => store.RenameSessionAsync(request, expectedGeneration, expectedMetadataRevision, name, eligible, token), token);
    }

    public Task<SessionPage<HostQuestionRecord>> ReadQuestionsAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) =>
        ReadAsync(() => store.ReadQuestionPageAsync(session, after, limit, token), token);

    public Task<SessionPage<HostTaskRecord>> ReadTasksAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) =>
        ReadAsync(() => store.ReadTaskPageAsync(session, after, limit, token), token);

    public Task<SessionHistoryPage> ReadHistoryAsync(HostId<SessionIdentity> session, SessionHistoryCursor? cursor,
        int limit, CancellationToken token) =>
        ReadAsync(() => History.ReadHistoryAsync(session, cursor, limit, token), token);

    public Task<SessionHistoryEvent?> ReadHistoryEventAsync(HostId<SessionIdentity> session, Guid eventId, CancellationToken token) =>
        ReadAsync(() => History.ReadHistoryEventAsync(session, eventId, token), token);

    public Task<AdmittedDetailContent> ReadHistoryDetailAsync(HostId<SessionIdentity> session, Guid eventId, CancellationToken token) =>
        ReadAsync(async () =>
        {
            var record = await History.ReadHistoryEventAsync(session, eventId, token).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The exact retained history receipt is unavailable. Refresh history.");
            token.ThrowIfCancellationRequested();
            if (record.SessionId != session || record.Id != eventId)
            {
                throw new InvalidDataException("History detail ownership does not match the exact requested receipt.");
            }
            return new AdmittedDetailContent(new(new(record.Id), record.Sequence), DetailContentKind.PlainText,
                DetailContentOrigin.SessionHistory, DetailSensitivity.DisclosureConfirmationRequired,
                "Host-committed history receipt",
                "Persisted session history; availability, baseline and provenance are recorded metadata, not an artifact body or execution authority.",
                Encoding.UTF8.GetString(SessionCommandResult.Serialize(new("observed", SessionHistoryPage.Scope)
                { HistoryEvent = record })), historySession: session);
        }, token);

    private ISessionHistoryStore History => store as ISessionHistoryStore
        ?? throw new InvalidOperationException("The admitted store does not provide durable history.");

    public async Task<HostTaskObservation> CancelTaskAsync(HostTaskCancellationTarget target, RequestOrigin origin,
        Func<bool> admission, CancellationToken token)
    {
        var result = await ControlAsync(target.SessionId, origin,
            (request, eligible) => store.CancelWaitingTaskAsync(request, target, eligible, token),
            token, admission, inspection: true, existingSubject: true).ConfigureAwait(false);
        NotifyCancellation(result);
        return result;
    }

    private async Task<T> ReadAsync<T>(Func<ValueTask<T>> read, CancellationToken token,
        bool retentionStatusOnly = false, Func<T, long?>? committedAuditSequence = null)
    {
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Storage);
        try
        {
            RequireInspection();
            var revision = access.ControlRevision;
            retention?.RequirePassiveInspection();
            var retentionRevision = retention is not null && !retentionStatusOnly
                ? await RetentionControls.ValidatePassiveInspectionAsync(token).ConfigureAwait(false) : (long?)null;
            var page = await read().ConfigureAwait(false);
            RequireInspection();
            retention?.RequirePassiveInspection();
            if (retentionRevision is { } before)
            {
                var after = await RetentionControls.ValidatePassiveInspectionAsync(token).ConfigureAwait(false);
                // A display write must be both the next audit and still the head. Reads and no-ops cannot advance it.
                var matches = committedAuditSequence?.Invoke(page) is { } audit
                    ? audit == checked(before + 1) && after == audit
                    : after == before;
                if (!matches)
                {
                    throw new InvalidOperationException("Session source authority changed during inspection. Refresh before disclosing content.");
                }
            }
            if (access.ControlRevision != revision)
            {
                throw new InvalidOperationException("Session inspection requires unchanged private admission during retrieval.");
            }
            activity.Complete(HostOperationOutcome.Completed);
            return page;
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch (Exception exception)
        {
            Failure(logger, exception.GetType().Name);
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
    }

    private void RequireInspection()
    {
        if (!access.CanInspect)
        {
            throw new InvalidOperationException("Sessions inspection requires live private desktop ownership.");
        }
    }

    internal Task<bool> HasExplicitLifecycleHoldAsync(SessionWorkspaceEntry target, CancellationToken token, bool forDeletion = false) =>
        ReadAsync(() => store.HasExplicitLifecycleHoldAsync(target, token, forDeletion), token);

    public async Task<WorkSessionAuthorization> ChangeLifecycleAsync(HostId<SessionIdentity> session,
        HostRevision expectedGeneration, bool active, RequestOrigin origin, CancellationToken token)
    {
        var current = CaptureLifecycleInput?.Invoke(new(session, expectedGeneration, !active));
        var result = await ControlAsync(session, origin,
            (request, eligible) => store.ChangeIdleLifecycleAsync(request, expectedGeneration, active, eligible, token), token,
            current).ConfigureAwait(false);
        InvalidateWorkOverview(session);
        NotifyLifecycleChanged(session, result);
        return result;
    }

    private void NotifyLifecycleChanged(HostId<SessionIdentity> session, WorkSessionAuthorization? successor)
    {
        LifecyclePresentationChanged?.Invoke(session, successor);
        SessionLifecycleChanged?.Invoke(session);
    }

    internal Task<MemoryCommandResult> ExecuteMemoryControlAsync(HostId<SessionIdentity> session, RequestOrigin origin,
        Func<bool> admission, Func<HostRequest, Func<bool>, ValueTask<MemoryCommandResult>> operation, CancellationToken token)
    {
        // A callback cannot relabel its existing host/model context as a new local user action.
        if (HostActivity.Current is { } current) { origin = current.Request.Origin; }
        return ControlAsync(session, origin, operation, token, admission, existingSubject: true,
            resolveTerminalReceipt: true,
            terminalState: result => result.Outcome is "observed" or "Succeeded" ? HostTaskState.Succeeded : HostTaskState.Denied);
    }

    private async Task<T> ControlAsync<T>(HostId<SessionIdentity> session, RequestOrigin origin,
        Func<HostRequest, Func<bool>, ValueTask<T>> mutation, CancellationToken token,
        Func<bool>? additionalAdmission = null, bool inspection = false, bool existingSubject = false,
        bool terminalCommitted = false, Func<T, HostTaskState>? terminalState = null,
        bool resolveTerminalReceipt = false, HostId<TaskIdentity>? originalTask = null, HostRequest? originalRequest = null,
        bool finalizeIncompleteOnFailure = false, IEnumerable<ActivityLink>? activityLinks = null,
        bool automaticName = false)
    {
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
        {
            throw new InvalidOperationException("Only explicit original trusted user input may control a session.");
        }
        using var nameControl = automaticName ? null : BeginNameControl(session);
        var revision = access.ControlRevision;
        bool Eligible() => (inspection ? access.CanInspect : access.CanControl)
            && access.ControlRevision == revision && (additionalAdmission?.Invoke() ?? true);
        if (existingSubject)
        {
            if (!Eligible()) { throw new InvalidOperationException("Task control requires current private host admission."); }
            var resolved = await store.ReadMetadataAsync(session, token).ConfigureAwait(false);
            if (resolved.Authority.SessionId != session)
            {
                throw new InvalidDataException("The exact existing task session could not be resolved.");
            }
            token.ThrowIfCancellationRequested();
            if (!Eligible()) { throw new InvalidOperationException("Task session admission changed during resolution."); }
        }
        var request = originalRequest ?? new HostRequest(new(Guid.NewGuid()), session, originalTask ?? new(Guid.NewGuid()), origin);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request, activityLinks);
        HostTaskRecord? intent = null;
        var terminalAttempted = false;
        var completed = false;
        try
        {
            if (!Eligible())
            {
                throw new InvalidOperationException("Session control denied by privacy, call or ownership admission.");
            }
            intent = await store.RecordControlIntentAsync(request, token).ConfigureAwait(false);
            async Task RecordTerminalAsync(HostTaskState state)
            {
                terminalAttempted = true;
                if (resolveTerminalReceipt)
                {
                    var observed = await store.ReadTaskAsync(request.SessionId, request.TaskId, CancellationToken.None).ConfigureAwait(false);
                    var current = observed?.Task
                        ?? throw new InvalidDataException("The memory control intent could not be resolved.");
                    if (current != intent)
                    {
                        if (current.Request != request || !current.IsTerminal || current != intent.Next(current.State))
                        {
                            throw new InvalidDataException("The authoritative memory control receipt conflicts with its exact intent.");
                        }
                        // Memory and its successful terminal receipt share one durable transaction.
                        return;
                    }
                }
                await tasks.RecordOutcomeAsync(intent, state, CancellationToken.None).ConfigureAwait(false);
            }
            T result;
            try
            {
                result = await mutation(request, Eligible).ConfigureAwait(false);
            }
            catch (InvalidOperationException)
            {
                await RecordTerminalAsync(HostTaskState.Denied).ConfigureAwait(false);
                throw;
            }
            // The authoritative lifecycle/audit transaction already committed. A receipt failure
            // must remain visible; it cannot be described as a rollback or replayed automatically.
            if (!terminalCommitted)
            {
                await RecordTerminalAsync(terminalState?.Invoke(result) ?? HostTaskState.Succeeded).ConfigureAwait(false);
            }
            activity.Complete(HostOperationOutcome.Completed);
            completed = true;
            return result;
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch (Exception exception)
        {
            Failure(logger, exception.GetType().Name);
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
        finally
        {
            if (!completed && finalizeIncompleteOnFailure && intent is not null && !terminalAttempted)
            {
                await tasks.RecordOutcomeAsync(intent, HostTaskState.Unknown, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }
}
