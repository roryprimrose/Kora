using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Microsoft.Extensions.Logging;

namespace Kora.Application.Memory;

/// <summary>Original-user session proposals and management only. No use, model tool or disclosure entry point.</summary>
internal sealed partial class MemoryManagementService : IAsyncDisposable, IMemoryBatchActions
{
    private readonly SessionWorkspaceService sessions;
    private readonly ISessionWorkspaceStore workspace;
    private readonly ManagementAccess access;
    internal MemoryAdmissionService Admission { get; }
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly Lock stateGate = new();
    private readonly Dictionary<HostId<MemoryIdentity>, (MemoryRecord Record, long Control)> inspections = [];
    private bool disposed;
    private Task? disposal;
    private long? observedControl;
    internal long ControlRevision => access.ControlRevision;
    internal sealed record SelectedVoiceRow(MemorySummary Summary, MemoryContentClass ContentClass);

    public MemoryManagementService(SessionWorkspaceService sessions, ISessionWorkspaceStore workspace,
        ISessionWorkspaceAccess access, ICapabilityHostAccess host, IMemoryStore store,
        ISecurityAuditLog audit, ILogger<MemoryAdmissionService> logger, TimeProvider time)
    {
        this.sessions = sessions;
        this.workspace = workspace;
        this.access = new(access);
        contextSource = new(sessions, workspace, access, host, store, audit);
        contextTime = time;
        Admission = new(workspace, this.access, host, new SessionMemoryScopeAccess(store, this.access, host),
            audit, logger, time, store);
        profileAdmission = new(workspace, this.access, host, new SessionMemoryScopeAccess(store, this.access, host),
            audit, logger, time, store, MemoryScopeKind.DeviceProfile);
        profileContextSource = new(sessions, workspace, access, host, store, audit, MemoryScopeKind.DeviceProfile);
        sessions.SessionRetired += ExpireSession;
        sessions.SessionLifecycleChanged += ClearSession;
    }

    internal void ClearInspection()
    {
        lock (stateGate) { inspections.Clear(); }
    }

    internal void ClearVolatile()
    {
        contextSource.Invalidate();
        profileContextSource.Invalidate();
        Admission.ClearCache();
        profileAdmission.ClearCache();
        ClearInspection();
    }

    internal void ClearSessionDrafts(HostId<SessionIdentity> session)
    {
        contextSource.Invalidate();
        profileContextSource.Invalidate();
        Admission.ClearSessionCache(session);
        profileAdmission.ClearCache();
        ClearInspection();
    }

    internal void ExpireSession(HostId<SessionIdentity> session)
    {
        contextSource.Invalidate();
        profileContextSource.Invalidate();
        Admission.ExpireSession(session);
        profileAdmission.ClearCache();
        ClearInspection();
    }

    private void ClearSession(HostId<SessionIdentity> session)
    {
        contextSource.Invalidate();
        profileContextSource.Invalidate();
        Admission.ClearSessionCache(session);
        profileAdmission.ClearCache();
        ClearInspection();
    }

    internal Task<MemoryCommandResult> ExecuteAsync(MemoryCommand command, RequestOrigin origin,
        Func<bool> admission, CancellationToken token, MemoryRecord? exactRecord = null,
        Action<MemoryResult>? completed = null, IReadOnlyList<MemorySummary>? exactSnapshot = null,
        Action<IReadOnlyList<SelectedVoiceRow>>? selectedVoiceRows = null) =>
        ExecuteCoreAsync(command, origin, admission, MemoryScopeKind.Session, token, exactRecord, completed,
            exactSnapshot, selectedVoiceRows);

    private async Task<MemoryCommandResult> ExecuteCoreAsync(MemoryCommand command, RequestOrigin origin,
        Func<bool> admission, MemoryScopeKind scopeKind, CancellationToken token,
        MemoryRecord? exactRecord = null, Action<MemoryResult>? completed = null,
        IReadOnlyList<MemorySummary>? exactSnapshot = null,
        Action<IReadOnlyList<SelectedVoiceRow>>? selectedVoiceRows = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(admission);
        if (Kora.Core.Diagnostics.HostActivity.HasScope && Kora.Core.Diagnostics.HostActivity.Current is null)
        {
            throw new InvalidOperationException("Memory management requires live original local user input.");
        }
        if (Kora.Core.Diagnostics.HostActivity.Current is { } current)
        {
            if (current.Activity!.IsStopped || current.Outcome != Kora.Core.Diagnostics.HostOperationOutcome.Unknown)
            {
                throw new InvalidOperationException("Memory management requires live original local user input.");
            }
            origin = current.Request.Origin;
        }
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
        {
            throw new InvalidOperationException("Memory management requires fresh original local user input.");
        }
        if (command.Operation == MemoryCommandOperation.Invalid) { throw new InvalidOperationException(command.Error); }
        if (command.IsSelectedChoice)
        { throw new InvalidOperationException("Resolve the exact selected memory choice before management."); }
        var mutating = command.Operation is not (MemoryCommandOperation.Help or MemoryCommandOperation.List or MemoryCommandOperation.Inspect);
        if (mutating)
        { contextSource.Invalidate(); profileContextSource.Invalidate(); }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        token = linked.Token;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (mutating)
            {
                contextSource.SetMutationInProgress(true);
                profileContextSource.SetMutationInProgress(true);
            }
            ObjectDisposedException.ThrowIf(disposed, this);
            var control = access.ControlRevision;
            if (observedControl is { } previous && previous != control) { ClearVolatile(); }
            observedControl = control;
            bool Eligible() => !disposed && !token.IsCancellationRequested && admission()
                && access.Underlying.CanControl && access.ControlRevision == control;
            access.Admitted = Eligible;
            if (!Eligible()) { throw new InvalidOperationException("Kora can't open memory right now. Try again in a moment."); }
            if (command.Operation == MemoryCommandOperation.Help)
            {
                return new("observed", MemoryCommand.Syntax);
            }
            var session = new HostId<SessionIdentity>(command.SessionId
                ?? throw new InvalidOperationException("An exact active session ID is required."));
            session.Validate();
            return await sessions.ExecuteMemoryControlAsync(session, origin, Eligible, async (_, eligible) =>
            {
                var owner = scopeKind == MemoryScopeKind.DeviceProfile ? profileAdmission : Admission;
                var rows = await owner.ObserveSessionAsync(token).ConfigureAwait(false);
                if (exactSnapshot is not null && !rows.Select(Summary).SequenceEqual(exactSnapshot))
                { throw new InvalidOperationException("The numbered memory list changed. Request memory list selected again."); }
                MemoryCommandResult result;
                if (command.Operation == MemoryCommandOperation.Propose)
                {
                    if (command.MemoryId is not null || command.Revision != 0 || command.Accept)
                    {
                        throw new InvalidOperationException("A new user proposal cannot supply memory identity, revision or review authority.");
                    }
                    var scope = scopeKind == MemoryScopeKind.DeviceProfile
                        ? await owner.ResolveDeviceProfileScopeAsync(token).ConfigureAwait(false) : MemoryScope.Session(session);
                    var proposed = await owner.ProposeAsync(command.Candidate, scope,
                        MemoryProposalOrigin.User, token).ConfigureAwait(false);
                    result = new(proposed.Outcome.ToString(), proposed.Reason.ToString())
                    { Memories = proposed.Record is { } created ? [Summary(created)] : [] };
                }
                else if (command.Operation == MemoryCommandOperation.List)
                {
                    result = new("observed", "Explicit " + scopeKind + " metadata only; no recall or disclosure.")
                    { Memories = [.. rows.Select(Summary)] };
                }
                else
                {
                    var id = new HostId<MemoryIdentity>(command.MemoryId
                        ?? throw new InvalidOperationException("An exact memory ID is required."));
                    id.Validate();
                    var revision = new HostRevision(command.Revision);
                    var record = rows.FirstOrDefault(row => row.Id == id);
                    if (record is null)
                    {
                        result = new("NotFound", "No such memory belongs to the exact active session.");
                        completed?.Invoke(new(MemoryOutcome.NotFound, MemoryReason.Missing));
                    }
                    else if (record.Revision != revision)
                    {
                        result = new("RevisionConflict", "Inspect the exact current revision before a fresh action.");
                        completed?.Invoke(new(MemoryOutcome.RevisionConflict, MemoryReason.RevisionMismatch));
                    }
                    else if (command.Operation == MemoryCommandOperation.Inspect)
                    {
                        lock (stateGate) { inspections[id] = (record, control); }
                        result = new("observed", "Exact content and classification for original user's review; inspection does not review or admit.")
                        { Memories = [Summary(record)], Inspected = record };
                    }
                    else
                    {
                        if (record.Lineage.CopiedFromSession is not null
                            && record.Review is MemoryReviewState.Proposed or MemoryReviewState.Reviewed
                            && command.Operation is MemoryCommandOperation.Review or MemoryCommandOperation.Admit or MemoryCommandOperation.Edit)
                        {
                            throw new InvalidOperationException("Use the exact Session-to-profile copy review; ordinary memory commands cannot bypass source revalidation.");
                        }
                        if (record.Lineage.Origin == MemoryProposalOrigin.Model
                            && record.Review is MemoryReviewState.Proposed or MemoryReviewState.Reviewed
                            && command.Operation is MemoryCommandOperation.Review or MemoryCommandOperation.Admit)
                        {
                            throw new InvalidOperationException("Use the source-bound model-memory review to accept or admit this candidate; ordinary memory commands cannot bypass retained-source validation.");
                        }
                        if (command.Operation == MemoryCommandOperation.Review)
                        {
                            lock (stateGate)
                            {
                                if (!inspections.TryGetValue(id, out var inspected) || inspected.Record != record
                                    || inspected.Control != control)
                                {
                                    throw new InvalidOperationException("Inspect this exact candidate and classification under current private admission before review.");
                                }
                            }
                        }
                        var mutation = command.Operation switch
                        {
                            MemoryCommandOperation.Review => owner.ReviewAsync(id, revision, command.Accept, token),
                            MemoryCommandOperation.Admit => owner.AdmitAsync(id, revision, token),
                            MemoryCommandOperation.Edit => owner.EditAsync(id, revision, command.Candidate, token),
                            MemoryCommandOperation.Disable => owner.DisableAsync(id, revision, token, exactRecord),
                            MemoryCommandOperation.Forget => owner.ForgetAsync(id, revision, token, exactRecord),
                            _ => throw new InvalidOperationException("Unsupported memory management operation."),
                        };
                        var changed = await mutation.ConfigureAwait(false);
                        completed?.Invoke(changed);
                        lock (stateGate) { inspections.Remove(id); }
                        result = new(changed.Outcome.ToString(), changed.Reason.ToString())
                        { Memories = changed.Record is { } updated ? [Summary(updated)] : [] };
                    }
                }
                token.ThrowIfCancellationRequested();
                if (!eligible()) { throw new InvalidOperationException("Memory management admission changed before presentation. Inspect durable state before retrying; no rollback is claimed."); }
                MemoryCommandResult.Serialize(result);
                if (command.Operation == MemoryCommandOperation.List)
                { selectedVoiceRows?.Invoke([.. rows.Select(row => new SelectedVoiceRow(Summary(row), row.Candidate?.ContentClass ?? MemoryContentClass.Unknown))]); }
                return result;
            }, token).ConfigureAwait(false);
        }
        finally
        {
            access.Admitted = static () => false;
            try
            {
                if (mutating)
                {
                    contextSource.SetMutationInProgress(false);
                    profileContextSource.SetMutationInProgress(false);
                }
            }
            finally { gate.Release(); }
        }
    }

    private static MemorySummary Summary(MemoryRecord record) =>
        new(record.Id.Value, record.Revision.Value, record.Scope, record.Review, record.Retention, record.CreatedAt);

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        lock (stateGate) { return new(disposal ??= CloseAsync()); }
    }

    private async Task CloseAsync()
    {
        disposed = true;
        contextSource.Close();
        profileContextSource.Close();
        sessions.SessionRetired -= ExpireSession;
        sessions.SessionLifecycleChanged -= ClearSession;
        Admission.Dispose();
        profileAdmission.Dispose();
        ClearInspection();
        await lifetime.CancelAsync().ConfigureAwait(false);
        await gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        gate.Dispose();
        lifetime.Dispose();
    }

    private sealed class ManagementAccess(ISessionWorkspaceAccess underlying) : ISessionWorkspaceAccess
    {
        internal ISessionWorkspaceAccess Underlying => underlying;
        internal Func<bool> Admitted { get; set; } = static () => false;
        public bool CanInspect => underlying.CanInspect && Admitted();
        public bool CanControl => underlying.CanControl && Admitted();
        public long ControlRevision => underlying.ControlRevision;
    }
}
