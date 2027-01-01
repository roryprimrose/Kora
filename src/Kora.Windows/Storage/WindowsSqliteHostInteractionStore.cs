using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Configuration;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Memory;
using Kora.Core.Storage;
using Kora.Core.Providers;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

/// <summary>
/// Host-only durable authority. This stores decisions, not executable tokens or effect receipts.
/// Tasks, questions and required authority audit share one lease and transaction.
/// The legacy task ledger is frozen before validated schema migration; it is never an execution source afterwards.
/// </summary>
public sealed partial class WindowsSqliteHostInteractionStore : IHostInteractionStore, ISessionWorkspaceStore, ISessionListChangeSource, ISessionStopAndDeleteStore, ISessionHistoryStore, ISessionQueueStore, ISessionWorkStore, ISessionRetentionStore, ICommittedAuthorityAuditReader, IMemoryStore, ISessionFileStore
{
    private static readonly string EmptyHash = new('0', 64);
    private readonly RestrictedSqliteDatabase database;
    private readonly WindowsSqliteHostTaskStore tasks;
    private readonly Guid runId = Guid.NewGuid();
    private readonly TimeProvider time;
    private readonly EvidenceRetentionPolicy retentionPolicy;
    private readonly AuditRetentionPolicy? auditPolicy;
    private readonly SessionRetentionPolicy sessionRetentionPolicy;
    private readonly IApplicationDataPaths paths;
    private readonly HashSet<HostId<SessionIdentity>> liveControlSessions = [];
    private readonly IHostInteractionTransactionCheckpoint? checkpoint;
    private string? inspectionIdentity;
    private IHostAuthorizationPolicyGate? livePolicyGate;

    public void BindAuthorizationPolicyGate(IHostAuthorizationPolicyGate gate)
    {
        ArgumentNullException.ThrowIfNull(gate);
        if (Interlocked.CompareExchange(ref livePolicyGate, gate, null) is not null)
        { throw new InvalidOperationException("The live authorization policy gate is already bound."); }
    }

    public WindowsSqliteHostInteractionStore(IApplicationDataPaths paths, WindowsSqliteHostTaskStore tasks,
        TimeProvider? timeProvider = null, EvidenceRetentionPolicy? retentionPolicy = null,
        AuditRetentionPolicy? auditPolicy = null, SessionRetentionPolicy? sessionRetentionPolicy = null)
        : this(paths, tasks, timeProvider, checkpoint: null, retentionPolicy, auditPolicy, sessionRetentionPolicy)
    {
    }

    internal WindowsSqliteHostInteractionStore(IApplicationDataPaths paths, WindowsSqliteHostTaskStore tasks,
        TimeProvider? timeProvider, IHostInteractionTransactionCheckpoint? checkpoint,
        EvidenceRetentionPolicy? retentionPolicy = null, AuditRetentionPolicy? auditPolicy = null,
        SessionRetentionPolicy? sessionRetentionPolicy = null)
    {
        this.tasks = tasks;
        this.paths = paths;
        time = timeProvider ?? TimeProvider.System;
        this.retentionPolicy = retentionPolicy ?? new EvidenceRetentionPolicy();
        this.auditPolicy = auditPolicy;
        this.sessionRetentionPolicy = sessionRetentionPolicy ?? new();
        this.checkpoint = checkpoint;
        database = new(paths, HostInteractionSchema.Partition, HostInteractionSchema.FileName,
            HostInteractionSchema.ApplicationId, HostInteractionSchema.CurrentTables,
            new(1, 2, HostInteractionSchema.Tables, MigrateMetadata),
            new(2, 3, HostInteractionSchema.MetadataTables, ConsolidateTasks),
            new(3, 4, HostInteractionSchema.AuthorityTables, MigrateHistory),
            new(4, 5, HostInteractionSchema.HistoryTables, MigrateQueue),
            new(5, 6, HostInteractionSchema.QueueTables, MigrateRetention),
            memoryMigration: new(6, 7, HostInteractionSchema.RetentionTables, MigrateMemory),
            attachmentMigration: new(7, 8, HostInteractionSchema.MemoryTables, MigrateAttachments),
            migrationAdmission: ValidateAttachmentMigrationAdmission,
            providerProfileMigration: new(8, 9, HostInteractionSchema.AttachmentTables, MigrateProviderProfiles),
            queueOrderMigration: new(9, 10, HostInteractionSchema.ProviderProfileTables, MigrateQueueOrder),
            conversationMigration: new(10, 11, HostInteractionSchema.QueueOrderTables, MigrateConversation),
            conversationExecutionMigration: new(11, 12,
                HostInteractionSchema.LegacyConversationTables, MigrateConversationExecution),
            sessionPermissionMigration: new(12, 13,
                HostInteractionSchema.ConversationTables, MigrateSessionPermission),
            answerReviewMigration: new(13, 14,
                HostInteractionSchema.SessionPermissionTables, MigrateAnswerReviews),
            auditRetentionMigration: new(14, 15,
                HostInteractionSchema.AnswerReviewTables, MigrateAuditRetention),
            modelUsageMigration: new(15, 16,
                HostInteractionSchema.AuditRetentionTables, MigrateModelUsage),
            knowledgeSourceBindingMigration: new(16, 17,
                HostInteractionSchema.ModelUsageTables, MigrateKnowledgeSourceBindings),
            koraEntryMigration: new(17, 18,
                HostInteractionSchema.KnowledgeSourceBindingTables, MigrateKoraEntries),
            screenshotMigration: new(18, 19,
                HostInteractionSchema.KoraEntryTables, MigrateScreenshots),
            observationMigration: new(19, 20,
                HostInteractionSchema.ScreenshotTables, MigrateObservations),
            fileAccessMigration: new(20, 21,
                HostInteractionSchema.ObservationTables, MigrateFileAccessRules),
            providerBindingMigration: new(21, 22,
                HostInteractionSchema.FileAccessTables, MigrateProviderBindings),
            conversationMessageMigration: new(22, 23,
                HostInteractionSchema.FileAccessTables, MigrateConversationMessageLimit),
            providerProcessingMigration: new(23, 24,
                HostInteractionSchema.ConversationMessageTables, MigrateProviderProcessing),
            conversationRetryMigration: new(24, 25,
                HostInteractionSchema.ProviderProcessingTables, MigrateConversationRetry),
            providerBaselineMigration: new(25, 26, HostInteractionSchema.ConversationRetryTables, MigrateProviderBaselines),
            savedScriptMigration: new(26, 27, HostInteractionSchema.ProviderBaselineTables,
                static (connection, transaction, _) => Execute(connection, transaction, HostInteractionSchema.SavedScriptTable)),
            presentationMigration: new(27, 28, HostInteractionSchema.SavedScriptTables, MigratePresentation),
            currentAuthorityMigration: new(28, 29, HostInteractionSchema.PresentationTables, MigrateCurrentAuthority),
            conversationRecoveryMigration: new(29, 30, HostInteractionSchema.OperationalTables,
                MigrateConversationRecovery),
            attachmentStateMigration: new(30, HostInteractionSchema.Version, HostInteractionSchema.ConversationRecoveryTables,
                MigrateAttachmentStates), currentVersion: HostInteractionSchema.Version);
    }

    public ValueTask InitializeAsync(CancellationToken cancellationToken) =>
        new(Task.Run(() =>
        {
            if (!database.HasExistingPartition()) { tasks.RequireFreshAuthority(cancellationToken); }
            using var lease = database.AcquireLease(out var created, cancellationToken);
            using var connection = Open(created, cancellationToken);
            tasks.BindAuthority(database, RequireDeferredValidatedAuthority, runId, ObserveTaskActivity);
            var identity = database.ReadIdentity();
            if (inspectionIdentity is not null && !Same(inspectionIdentity, identity))
            {
                throw new InvalidDataException("The initialized authority store was replaced.");
            }
            inspectionIdentity = identity;
            InitializeAttachmentCatalogue(connection);
            using var retirement = connection.BeginTransaction();
            RetireDetailsOffers(connection, retirement, session: null, previousRunOnly: true);
            retirement.Commit();
        }, cancellationToken));

    private void ConsolidateTasks(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateAudit(connection);
        ValidateRows(connection);
        ValidateMetadata(connection);
        Execute(connection, transaction, string.Join(';', WindowsSqliteHostTaskStore.Schema) + ";"
            + HostInteractionSchema.RunTable + ";" + HostInteractionSchema.WaitTable);
        tasks.ImportAuthority(connection, transaction, token);
        ValidateConsolidatedAuthority(connection);
        checkpoint?.BeforeCommit(connection, transaction);
    }

    public ValueTask<WorkSessionAuthorization?> ReadSessionAsync(HostId<SessionIdentity> sessionId,
        CancellationToken cancellationToken)
    {
        sessionId.Validate();
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            var session = ReadSession(connection, sessionId);
            return session?.Authority;
        }, cancellationToken));
    }

    /// <summary>Passive typed history only; reading never refreshes a session or admits a reply or effect.</summary>
    public ValueTask<ImmutableArray<HostQuestionRecord>> ReadQuestionsAsync(HostId<SessionIdentity> sessionId,
        CancellationToken cancellationToken)
    {
        sessionId.Validate();
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            return ReadQuestions(connection).Where(q => q.Key.Request.SessionId == sessionId).ToImmutableArray();
        }, cancellationToken));
    }

    public ValueTask<ImmutableArray<OperationGrant>> ReadGrantsAsync(CancellationToken cancellationToken) =>
        new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            return ReadGrants(connection);
        }, cancellationToken));

    public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit,
        CancellationToken cancellationToken)
    {
        WindowsSqliteHostTaskStore.ValidatePage(after, limit);
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT session_id,generation,state FROM work_sessions WHERE state<>2 AND session_id>$after ORDER BY session_id LIMIT $limit;";
            command.Parameters.AddWithValue("$after", after?.ToString("D") ?? string.Empty);
            command.Parameters.AddWithValue("$limit", limit + 1);
            using var reader = command.ExecuteReader();
            var rows = new List<WorkSessionAuthorization>();
            while (reader.Read()) { rows.Add(DecodeSession(reader).Authority); }
            database.VerifyFiles();
            return new SessionPage<WorkSessionAuthorization>([.. rows.Take(limit)],
                rows.Count > limit ? rows[limit - 1].SessionId.Value : null);
        }, cancellationToken));
    }

    public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session,
        Guid? after, int limit, CancellationToken cancellationToken)
    {
        session.Validate();
        WindowsSqliteHostTaskStore.ValidatePage(after, limit);
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            var rows = ReadQuestions(connection, session, after, limit + 1);
            database.VerifyFiles();
            return new SessionPage<HostQuestionRecord>([.. rows.Take(limit)],
                rows.Length > limit ? rows[limit - 1].Key.QuestionId.Value : null);
        }, cancellationToken));
    }

    public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session,
        Guid? after, int limit, CancellationToken cancellationToken) =>
        tasks.ReadSessionPageAsync(session, after, limit, cancellationToken);

    public async ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken cancellationToken)
    {
        RequireLive(request);
        await Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
        }, cancellationToken).ConfigureAwait(false);
        var intent = new HostTaskRecord(request, new(1), HostTaskState.IntentRecorded);
        await tasks.CommitControlIntentAsync(intent, cancellationToken).ConfigureAwait(false);
        return intent;
    }

    public ValueTask<bool> HasExplicitLifecycleHoldAsync(SessionWorkspaceEntry target, CancellationToken cancellationToken,
        bool forDeletion = false) =>
        new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            using var transaction = connection.BeginTransaction(deferred: true);
            var session = target.Authority.SessionId;
            if (RequireDispositionTarget(connection, session, target.Authority.Generation, target.Metadata?.Revision.Value ?? 0) != target)
            { throw new InvalidOperationException("The session changed before its lifecycle check."); }
            var check = forDeletion ? WorkHoldCheck.ReviewedDeletion : WorkHoldCheck.ExplicitLifecycle;
            var held = HasWorkHold(connection, session, null, null, check);
            cancellationToken.ThrowIfCancellationRequested();
            database.VerifyFiles();
            return held;
        }, cancellationToken));

    public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request,
        HostRevision expectedGeneration, bool active, Func<bool> canControl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(canControl);
        return SetLifecycleAsync(request, expectedGeneration, active, remove: false, canControl, cancellationToken,
            explicitLifecycle: request.InvocationId is null);
    }

    /// <summary>Legacy-shaped unnamed creation retained for storage fixtures; production hosts use the named overload.</summary>
    public ValueTask<WorkSessionAuthorization> CreateSessionAsync(HostRequest request,
        CancellationToken cancellationToken) =>
        RunHostMutationAsync(request, "session.create", (connection, transaction, intent, audit) =>
        {
            if (ReadSession(connection, request.SessionId) is not null)
            {
                throw new InvalidOperationException("The durable work-session identity already exists.");
            }
            var session = new WorkSessionAuthorization(request.SessionId, new(1), true);
            var baseline = CaptureProviderBaseline();
            var policy = InitialSessionPermission(session);
            var sequence = AppendAudit(connection, transaction, intent, session, audit,
                permissionPolicy: policy,
                changes: baseline is null ? [SessionChange(session, 0)] : [SessionChange(session, 0), BaselineChange(session.SessionId, baseline)]);
            WriteSession(connection, transaction, session, state: 0, sequence, policy);
            WriteProviderBaseline(connection, transaction, session.SessionId, baseline, sequence);
            return session;
        }, cancellationToken);

    public ValueTask<WorkSessionAuthorization> CreateSessionAsync(HostRequest request, SessionName name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        return RunHostMutationAsync(request, "session.create", (connection, transaction, intent, audit) =>
        {
            if (ReadSession(connection, request.SessionId) is not null)
            {
                throw new InvalidOperationException("The durable work-session identity already exists.");
            }
            return WriteNamedHostSession(connection, transaction, intent, audit, request.SessionId, name.Value, CaptureProviderBaseline());
        }, cancellationToken);
    }

    /// <summary>Done/resume invalidates questions and scoped grants. Removed identities are tombstoned, never reused.</summary>
    public ValueTask<WorkSessionAuthorization> SetSessionLifecycleAsync(HostRequest request,
        HostRevision expectedGeneration, bool active, bool remove, CancellationToken cancellationToken)
    {
        if (remove)
        {
            throw new InvalidOperationException("Removal requires the guarded explicit disposition preview and confirmation path.");
        }
        return SetLifecycleAsync(request, expectedGeneration, active, remove: false, canControl: null, cancellationToken);
    }

    private async ValueTask<WorkSessionAuthorization> SetLifecycleAsync(HostRequest request,
        HostRevision expectedGeneration, bool active, bool remove, Func<bool>? canControl, CancellationToken cancellationToken,
        SessionRetentionApplyReview? retentionReview = null, bool explicitLifecycle = false)
    {
        var markingDone = explicitLifecycle && !active;
        List<Guid> retiredOffers = [];
        if (!markingDone)
        { await WithdrawDetailsOffersAsync(request.SessionId, expectedGeneration, cancellationToken).ConfigureAwait(false); }
        return await RunHostMutationAsync(request, remove ? "session.remove" : active ? "session.resume" : "session.done",
            (connection, transaction, intent, audit) =>
            {
                if (retentionReview is not null)
                { ApplyReviewedRetentionPolicy(connection, transaction, intent, audit, retentionReview); }
                var previous = RequireSession(connection, request.SessionId);
                if (remove && ReadProviderProfileRow(connection, request.SessionId).Revision != 0)
                { throw new InvalidOperationException("Use reviewed exact session disposition to inventory and remove durable provider policy copies."); }
                if (canControl is not null && (!canControl() || !explicitLifecycle && ReadQuestions(connection, request.SessionId)
                    .Any(q => q.Status == QuestionStatus.Pending)))
                {
                    throw new InvalidOperationException("Session lifecycle requires current host gates and no unresolved questions.");
                }
                if (previous.Authority.Generation != expectedGeneration || previous.State == 2
                    || (active && remove) || (!remove && previous.Authority.IsActive == active))
                {
                    throw new InvalidOperationException("The durable work-session lifecycle conflicts.");
                }
                if (markingDone) { RetireDetailsOffers(connection, transaction, request.SessionId, retiredOffers: retiredOffers); }
                var session = new WorkSessionAuthorization(request.SessionId,
                    new(checked(expectedGeneration.Value + 1)), active);
                var state = remove ? 2 : active ? 0 : 1;
                var questions = ReadQuestions(connection, request.SessionId).Where(q => q.Status == QuestionStatus.Pending)
                    .Select(question => question with
                    {
                        Key = question.Key.Next(),
                        Status = QuestionStatus.Cancelled,
                    }).ToArray();
                var grants = ReadGrants(connection).Where(g => !IsRetained(g.Scope)
                    && g.ApprovedProposal.Request.SessionId == request.SessionId && g.Status == OperationGrantStatus.Active)
                    .Select(grant => EndGrant(grant, "work-session-ended")).ToArray();
                var changes = new List<AuthorityChange> { SessionChange(session, state) };
                changes.AddRange(questions.Select(QuestionChange));
                changes.AddRange(grants.Select(GrantChange));
                var memories = MemoryInvalidations(connection, request.SessionId);
                changes.AddRange(memories.Select(MemoryChange));
                var sequence = AppendAudit(connection, transaction, intent, session, audit, changes: changes);
                WriteSession(connection, transaction, session, state, sequence);
                foreach (var memory in memories) { WriteMemory(connection, transaction, memory, sequence); }
                foreach (var question in questions)
                {
                    WriteQuestion(connection, transaction, question, sequence);
                }
                foreach (var grant in grants)
                {
                    WriteGrant(connection, transaction, grant, sequence);
                }
                if (retentionReview is not null)
                {
                    WindowsSqliteHostTaskStore.WriteTask(connection, transaction, intent.Next(HostTaskState.Succeeded));
                    CompleteRetentionApplication(connection, transaction, intent, session, audit);
                }
                Execute(connection, transaction, "DELETE FROM host_observations WHERE session_id=$id;", ("$id", Id(request.SessionId)));
                if (remove)
                {
                    Execute(connection, transaction, """
                        DELETE FROM session_screenshots WHERE session_id=$id;
                        DELETE FROM session_model_usage WHERE session_id=$id;
                        DELETE FROM host_questions WHERE session_id=$id;
                        DELETE FROM scoped_grants WHERE session_id=$id;
                        """, ("$id", Id(request.SessionId)));
                }
                return session;
            }, cancellationToken, canControl, committed: session =>
            {
                foreach (var id in retiredOffers) { detailsOfferAdmissions.TryRemove(id, out _); }
            }, check: explicitLifecycle ? WorkHoldCheck.ExplicitLifecycle : WorkHoldCheck.Ordinary).ConfigureAwait(false);
    }

    /// <summary>
    /// Publish only host-resolved fresh policy/content/identity snapshots, before exposing changed content.
    /// The optimistic observation revision prevents stale host workers overwriting newer snapshots.
    /// Each adapter lifetime must re-admit snapshots; persisted observations alone confer no restart authority.
    /// </summary>
    public ValueTask<HostRevision> PublishTrustedSnapshotAsync(HostRequest request, HostAuthorizationPolicy policy,
        HostOperationProposal? proposal, long expectedObservationRevision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (expectedObservationRevision < 0 || (proposal is not null && proposal.Request != request))
        {
            throw new ArgumentException("The trusted proposal must own the exact request and observation revision.", nameof(proposal));
        }
        return RunHostMutationAsync(request, "authority.snapshot", (connection, transaction, intent, audit) =>
        {
            var session = RequireSession(connection, request.SessionId);
            if (!session.Authority.IsActive)
            {
                throw new InvalidOperationException("An ended work session cannot publish new authority.");
            }
            var previous = ReadObservation(connection, request);
            if ((previous?.Revision.Value ?? 0) != expectedObservationRevision
                || (previous is not null && previous.Request != request))
            {
                throw new InvalidOperationException("The trusted host snapshot revision or identity conflicts.");
            }
            var revision = new HostRevision(checked(expectedObservationRevision + 1));
            var observation = new Observation(request, runId, revision, session.Authority.Generation, policy, proposal);
            var grants = ImmutableArray<OperationGrant>.Empty;
            var questions = ImmutableArray<HostQuestionRecord>.Empty;
            if (proposal is not null)
            {
                grants = ReadGrants(connection).Where(g => g.Status == OperationGrantStatus.Active
                    && g.ApprovedProposal.Binding.HasObservedContentChange(proposal.Binding))
                    .Select(grant => EndGrant(grant, "observed-content-change")).ToImmutableArray();
                questions = ReadQuestions(connection).Where(q => q.Status == QuestionStatus.Pending
                    && q.Proposal is { } pending && pending.Binding.HasObservedContentChange(proposal.Binding))
                    .Select(question => question with
                    {
                        Key = question.Key.Next(),
                        Status = QuestionStatus.Cancelled,
                    }).ToImmutableArray();
            }
            var changes = new List<AuthorityChange>
            {
                Change("observation", Id(request.RequestId), revision.Value, HostInteractionCodec.Encode(observation)),
            };
            changes.AddRange(questions.Select(QuestionChange));
            changes.AddRange(grants.Select(GrantChange));
            var sequence = AppendAudit(connection, transaction, intent, session.Authority, audit, changes: changes,
                recoveryStep: proposal is null && grants.IsEmpty ? RecoveryStep.RootQuestion : RecoveryStep.Other);
            foreach (var question in questions)
            {
                WriteQuestion(connection, transaction, question, sequence);
            }
            foreach (var grant in grants)
            {
                WriteGrant(connection, transaction, grant, sequence);
            }
            WriteObservation(connection, transaction, observation, sequence);
            return revision;
        }, cancellationToken);
    }

    public ValueTask<HostInteractionDecision> TransactAsync(HostRequest request,
        Func<HostInteractionSnapshot, HostInteractionCommit> transition, CancellationToken cancellationToken) =>
        TransactAsync(request, transition, originalInput: null, cancellationToken);

    internal ValueTask<HostInteractionDecision> TransactAsync(HostRequest request,
        Func<HostInteractionSnapshot, HostInteractionCommit> transition, Func<bool>? originalInput,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transition);
        RequireLive(request);
        return new(Task.Run(() => tasks.WithCommittedIntent(request, (connection, intent) =>
        {
            using var storage = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Storage);
            RequireValidatedAuthority(connection);
            using var transaction = connection.BeginTransaction();
            var session = RequireSession(connection, request.SessionId).Authority;
            if (ReadSession(connection, request.SessionId)!.State == 2)
            {
                throw new InvalidOperationException("A disposed session cannot append interaction records.");
            }
            var observation = ReadObservation(connection, request);
            var admitted = observation is not null && observation.RunId == runId
                && observation.Request == request && observation.Generation == session.Generation;
            var detailsOffer = DetailsOfferForTask(connection, request);
            if (detailsOffer is not null && detailsOffer.Key.Request != request)
            { throw new InvalidOperationException("The read-only Details control has no child invocation or alternate request authority."); }
            var baseline = detailsOffer is not null
                ? new(DetailsOfferAdmissionCurrent(connection, detailsOffer), false, false, true)
                : admitted ? observation!.Policy : new(false, false, false, true);
            HostInteractionDecision Apply(HostAuthorizationPolicy policy)
            {
                var snapshot = new HostInteractionSnapshot(intent, session, policy,
                    admitted ? observation!.Proposal : null,
                    ReadQuestions(connection).Where(q => q.Key.Request == request).ToImmutableArray(),
                    ReadGrants(connection))
                {
                    Permission = ReadSessionPermission(connection, session),
                    Admissions = ReadSessionAdmissions(connection, request),
                    RequiresFreshRetryReview = RequiresFreshRetryReview(connection, request, admitted ? observation!.Proposal : null),
                };
                var commit = transition(snapshot);
                ValidateCommit(snapshot, commit, request);
                if (RequiresFreshRetryReview(connection, request, snapshot.Proposal))
                {
                    foreach (var admission in commit.Snapshot.Admissions.Where(item => !snapshot.Admissions.Contains(item)))
                    { RequireFreshRetryAdmission(commit.Snapshot, admission); }
                }
                var questions = commit.Snapshot.Questions.Where(question =>
                    snapshot.Questions.FirstOrDefault(q => q.Key.QuestionId == question.Key.QuestionId) != question).ToArray();
                var grants = commit.Snapshot.Grants.Where(grant =>
                    snapshot.Grants.FirstOrDefault(g => g.Id == grant.Id) != grant).ToArray();
                var changes = questions.Select(QuestionChange).Concat(grants.Select(GrantChange))
                    .Concat(commit.Snapshot.Admissions.Where(item => !snapshot.Admissions.Contains(item))
                        .Select(AdmissionChange)).ToArray();
                var recoveryStep = commit.Decision is { Question.Proposal: null, Grant: null, Admission: null }
                    && grants.Length == 0 ? RecoveryStep.RootQuestion : RecoveryStep.Other;
                var sequence = AppendAudit(connection, transaction, intent, session, commit.Audit, commit.Decision, changes,
                    recoveryStep: recoveryStep);
                foreach (var question in questions)
                {
                    WriteQuestion(connection, transaction, question, sequence);
                }
                foreach (var grant in grants)
                {
                    WriteGrant(connection, transaction, grant, sequence);
                }
                SaveReviewedScript(connection, transaction, snapshot, commit, grants);
                WriteSessionAdmissions(connection, transaction, snapshot, commit.Snapshot, sequence);
                Commit(transaction, request, cancellationToken, () => (originalInput?.Invoke() ?? true)
                    && (detailsOffer is null || DetailsOfferAdmissionCurrent(connection, detailsOffer)));
                storage.Complete(HostOperationOutcome.Completed);
                return commit.Decision;
            }
            return livePolicyGate is { } gate ? gate.WithCurrent(baseline, Apply) : Apply(baseline);
        }, cancellationToken), cancellationToken));
    }

    private ValueTask<T> RunHostMutationAsync<T>(HostRequest request, string action,
        Func<SqliteConnection, SqliteTransaction, HostTaskRecord, SecurityAuditEvent, T> mutation,
        CancellationToken cancellationToken, Func<bool>? canControl = null, bool requireIdle = true,
        Action<T>? committed = null, WorkHoldCheck check = WorkHoldCheck.Ordinary)
    {
        RequireLive(request);
        return new(Task.Run(() =>
        {
            var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, action,
                SecurityAuditOutcome.Succeeded, request.Origin switch
                {
                    RequestOrigin.LocalUi => SecurityAuditInitiator.TypedCommand,
                    RequestOrigin.ActivatedVoice => SecurityAuditInitiator.VoiceCommand,
                    _ => SecurityAuditInitiator.System,
                }, Id(request.TaskId));
            using var activity = HostActivity.BeginAudit(request, audit);
            try
            {
                T Mutate(SqliteConnection connection, HostTaskRecord intent)
                {
                    using var storage = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Storage);
                    RequireValidatedAuthority(connection);
                    T value;
                    using (var transaction = connection.BeginTransaction())
                    {
                        value = mutation(connection, transaction, intent, audit);
                        // Even for Done, all pending questions and presentation tasks must be closed by commit.
                        Commit(transaction, request, cancellationToken, check == WorkHoldCheck.ExplicitLifecycle
                            ? () => !HasWorkHold(connection, request.SessionId, request.TaskId, null, WorkHoldCheck.LifecycleCommit)
                                && canControl?.Invoke() == true
                            : canControl);
                    }
                    committed?.Invoke(value);
                    storage.Complete(HostOperationOutcome.Completed);
                    return value;
                }
                T GuardedMutate(SqliteConnection connection, HostTaskRecord intent)
                {
                    if (canControl is not null && requireIdle)
                    {
                        RequireFreshMetadataIntent(intent);
                        RequireDispositionIdle(connection, request.SessionId, request.TaskId, check: check);
                    }
                    return Mutate(connection, intent);
                }
                var result = tasks.WithCommittedIntent(request, GuardedMutate, cancellationToken);
                activity.Complete(HostOperationOutcome.Completed);
                return result;
            }
            catch (OperationCanceledException)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                throw;
            }
            catch
            {
                activity.Complete(HostOperationOutcome.Failed);
                throw;
            }
        }, cancellationToken));
    }

    public event EventHandler? SessionListChanged;

    private readonly ConditionalWeakTable<SqliteTransaction, HashSet<HostId<SessionIdentity>>> changedPermissions = new();
    private event Action<HostId<SessionIdentity>>? ConversationPermissionsChanged;

    // Arm before reading. Only the asynchronous signal runs at commit, never a UI subscriber.
    public async Task WaitForPermissionChangeAsync(HostId<SessionIdentity> session, CancellationToken token)
    {
        session.Validate();
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(HostId<SessionIdentity> changed)
        {
            if (changed == session) { signal.TrySetResult(); }
        }
        ConversationPermissionsChanged += Changed;
        try { await signal.Task.WaitAsync(token).ConfigureAwait(false); }
        finally { ConversationPermissionsChanged -= Changed; }
    }

    // Writes are serialized, so a session row or name written in the current transaction is reported once it commits.
    private int sessionListChangePending;

    private void MarkSessionListChanged() => Volatile.Write(ref sessionListChangePending, 1);

    private void Commit(SqliteTransaction transaction,
        HostRequest request, CancellationToken cancellationToken, Func<bool>? canControl = null)
    {
        try
        {
            CommitCore(transaction, request, canControl, cancellationToken);
        }
        catch
        {
            // A failed or uncertain commit never leaves a verified watermark behind.
            authorityWatermark = null;
            throw;
        }
        if (changedPermissions.TryGetValue(transaction, out var sessions))
        {
            foreach (var subject in sessions) { ConversationPermissionsChanged?.Invoke(subject); }
            changedPermissions.Remove(transaction);
        }
        if (Interlocked.Exchange(ref sessionListChangePending, 0) == 1) { SessionListChanged?.Invoke(this, EventArgs.Empty); }
    }

    private void CommitCore(SqliteTransaction transaction,
        HostRequest request, Func<bool>? canControl, CancellationToken cancellationToken)
    {
        RequireLive(request);
        checkpoint?.BeforeCommit(transaction.Connection!, transaction);
        database.VerifyFiles();
        cancellationToken.ThrowIfCancellationRequested();
        if (canControl is not null && !canControl())
        {
            throw new InvalidOperationException("Session control admission changed at the commit boundary.");
        }
        try
        {
            transaction.Commit();
        }
        catch (SqliteException exception)
        {
            // Cancellation during COMMIT cannot certify rollback. Never report it as cancellation or admission.
            throw new InteractionCommitUncertainException(exception);
        }

    }

    private sealed class InteractionCommitUncertainException(SqliteException exception)
        : IOException("Interaction commit certainty was lost; inspect durable authority before retrying.", exception);

    private SqliteConnection Open(bool created, CancellationToken cancellationToken)
    {
        var connection = database.OpenDeferringIntegrity(created, cancellationToken);
        try
        {
            if (created)
            {
                tasks.RequireFreshAuthority(cancellationToken);
                using var transaction = connection.BeginTransaction();
                tasks.ImportAuthority(connection, transaction, cancellationToken);
                Execute(connection, transaction, "INSERT INTO authority_head VALUES(1,0,$hash);", ("$hash", EmptyHash));
                SeedAuditAnchor(connection, transaction);
                SeedMemoryProfile(connection, transaction);
                transaction.Commit();
            }
            tasks.RequireRetiredAuthority(time, cancellationToken);
            try { RequireValidatedAuthority(connection, integrityDeferred: true, cancellationToken); }
            catch (SqliteException exception) when (exception.SqliteErrorCode == SQLitePCL.raw.SQLITE_INTERRUPT)
            {
                // The connection's progress handler stops validation when the caller cancels or the read budget expires.
                cancellationToken.ThrowIfCancellationRequested();
                throw new IOException("The private interaction store validation was interrupted before completion.", exception);
            }
            tasks.BindAuthority(database, RequireDeferredValidatedAuthority, runId, ObserveTaskActivity);
            return connection;
        }

        catch
        {
            connection.Dispose();
            throw;
        }
    }

    internal static void ValidateAuthority(SqliteConnection connection)
    {
        ValidateConsolidatedAuthority(connection);
        SessionHistoryPersistence.Validate(connection);
        ValidateQueue(connection);
        ValidateQueueOrders(connection);
        ValidateRetention(connection);
        ValidateMemory(connection);
        ValidateAttachments(connection);
        ValidateProviderProfiles(connection);
        ValidateConversation(connection);
        using var version = connection.CreateCommand();
        version.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) >= 13)
        { ValidateSessionPermissions(connection); }
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) >= 14)
        { ValidateAnswerReviews(connection); }
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) >= 16)
        { ValidateModelUsage(connection); }
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) >= 17)
        { ValidateKnowledgeSourceBindings(connection); }
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) >= 18)
        { ValidateKoraEntries(connection); }
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) >= 19)
        { ValidateScreenshots(connection); }
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) >= 21)
        { ValidateFileAccessRules(connection); }
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) >= 28)
        {
            ValidatePresentation(connection);
            ValidateVisibleOutputs(connection);
        }
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) >= 29)
        { ValidateCurrentAuthority(connection); }
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) >= 30)
        { ValidateRecoveryBindings(connection); }
    }

    private static void ValidateConsolidatedAuthority(SqliteConnection connection)
    {
        ValidateAudit(connection);
        ValidateRows(connection);
        ValidateMetadata(connection);
        WindowsSqliteHostTaskStore.ValidateTasks(connection);
        ValidateQuestionTasks(connection);
        ValidateWaits(connection);
    }

    private static void RequireLive(HostRequest request)
    {
        var live = HostActivity.RequireCurrent();
        if (live.Request != request || live.Activity!.IsStopped)
        {
            throw new InvalidOperationException("A live exact host request must own the interaction transaction.");
        }
    }

    private static void ValidateCommit(HostInteractionSnapshot before, HostInteractionCommit commit, HostRequest request)
    {
        var after = commit.Snapshot;
        if (before.Questions.Any(question => question.DetailsOffer is not null)
            && (!IsDetailsQuestionAction(commit.Audit.ActionId) || after.Questions.Length != 1 || !after.Grants.SequenceEqual(before.Grants)
                || !after.Admissions.SequenceEqual(before.Admissions)))
        { throw new InvalidDataException("A Details presentation intent admits only its one fixed read-only question."); }
        if (after.Intent != before.Intent || after.Session != before.Session || after.Policy != before.Policy
            || after.Proposal != before.Proposal || after.Permission != before.Permission
            || after.RequiresFreshRetryReview != before.RequiresFreshRetryReview
            || before.Questions.Any(q => !after.Questions.Any(next => next.Key.QuestionId == q.Key.QuestionId))
            || before.Grants.Any(g => !after.Grants.Any(next => next.Id == g.Id))
            || after.Questions.Select(q => q.Key.QuestionId).Distinct().Count() != after.Questions.Length
            || after.Grants.Select(g => g.Id).Distinct().Count() != after.Grants.Length)
        {
            throw new InvalidDataException("The interaction transition changed host authority or evicted records.");
        }
        foreach (var question in after.Questions)
        {
            HostInteractionCodec.Validate(question);
            var previous = before.Questions.FirstOrDefault(q => q.Key.QuestionId == question.Key.QuestionId);
            if (question.DetailsOffer != previous?.DetailsOffer
                || previous?.DetailsOffer is not null
                    && (question.Spec != previous.Spec || question.ExpiresAt != previous.ExpiresAt
                        || question.Status == QuestionStatus.Pending && question.Draft is not null))
            { throw new InvalidDataException("Details presentation bindings cannot be created or revised by an ordinary question transition."); }
            if (question.Key.Request != request || (previous != question
                && question.Key.Revision.Value != checked((previous?.Key.Revision.Value ?? 0) + 1)))
            {
                throw new InvalidDataException("The interaction question revision or ownership is invalid.");
            }
        }
        foreach (var grant in after.Grants)
        {
            grant.Validate();
            var previous = before.Grants.FirstOrDefault(g => g.Id == grant.Id);
            if ((previous is null && (grant.ApprovedProposal != before.Proposal
                    || grant.SessionGeneration != before.Session.Generation || grant.Revision.Value != 1))
                || (previous is not null && previous != grant
                    && (grant.Revision.Value != checked(previous.Revision.Value + 1)
                        || grant.ApprovedProposal != previous.ApprovedProposal || grant.Scope != previous.Scope
                        || grant.SessionGeneration != previous.SessionGeneration || grant.CreatorChannel != previous.CreatorChannel
                        || grant.CreatedAt != previous.CreatedAt)))
            {
                throw new InvalidDataException("The grant revision, exact binding or immutable provenance changed.");
            }
        }
    }

    private long AppendAudit(SqliteConnection connection, SqliteTransaction transaction, HostTaskRecord intent,
        WorkSessionAuthorization session, SecurityAuditEvent audit, HostInteractionDecision? decision = null,
        IReadOnlyList<AuthorityChange>? changes = null, SecurityAuditEvent? requestedAudit = null,
        HostRevision? requestedGrantRevision = null, DateTimeOffset? admissionTime = null,
        AuthorityChange[]? requestedGrants = null, SessionQueueMoveReceipt? queueMoveReceipt = null,
        SessionQueueCancelReceipt? queueCancelReceipt = null, SessionQueueRequeueReceipt? queueRequeueReceipt = null,
        SessionPermissionPolicy? permissionPolicy = null, AuthorityChange[]? fileAccessRequestedRules = null,
        RecoveryStep recoveryStep = RecoveryStep.Other, ConversationMessage? recoveryMessage = null,
        ConversationContinuation? continuation = null)
    {
        if (permissionPolicy is not null && changes?.Any(change => Same(change.Kind, "session")) == true)
        {
            permissionPolicy.Validate(session);
            changes = [.. changes, PermissionChange(permissionPolicy)];
        }
        var live = HostActivity.RequireCurrent();
        if (live.Request.RequestId != intent.Request.RequestId || live.CorrelationId != audit.CorrelationId
            || audit.Category != SecurityAuditCategory.SecurityApproval || !Same(audit.TargetId, Id(intent.Request.TaskId)))
        {
            throw new InvalidDataException("Only the live typed host security path may append authority audit.");
        }
        using var head = connection.CreateCommand();
        head.Transaction = transaction;
        head.CommandText = "SELECT sequence,hash FROM authority_head WHERE singleton=1;";
        long sequence;
        string previousHash;
        using (var reader = head.ExecuteReader())
        {
            if (!reader.Read())
            {
                throw new InvalidDataException("The interaction audit head is missing.");
            }
            sequence = checked(reader.GetInt64(0) + 1);
            previousHash = reader.GetString(1);
        }
        var trace = live.Activity!;
        var committedAt = admissionTime ?? time.GetUtcNow();
        if (decision?.Question?.DetailsOffer is not null)
        {
            requestedAudit ??= new SecurityAuditEvent(audit.CorrelationId, audit.Category, audit.ActionId,
                SecurityAuditOutcome.Requested, audit.Initiator, audit.TargetId, audit.ApprovalId);
        }
        var recovery = PrepareRecoveryWrite(connection, intent, live.Request, recoveryStep, recoveryMessage, continuation);
        var envelope = new AuthorityAudit(live.Request, intent.Revision, session.Generation, audit,
            trace.TraceId.ToHexString(), trace.SpanId.ToHexString(), committedAt,
            auditPolicy is null ? retentionPolicy.AuditDue(committedAt) : auditPolicy.Due(committedAt), decision?.Outcome,
            decision?.Question?.Key.QuestionId, decision?.Question?.Key.Revision,
            decision?.Grant?.Id, decision?.Grant?.Revision, changes?.ToArray() ?? [], requestedAudit, requestedGrantRevision, requestedGrants,
            queueMoveReceipt, queueCancelReceipt, queueRequeueReceipt, decision?.Admission,
            permissionPolicy ?? (changes?.Any(change => Same(change.Kind, "session")) == true
                ? SessionPermissionPolicy.Default(session) : null), decision?.Question?.DetailsOffer,
            decision?.Question?.DetailsOffer is null ? null : decision.Question.AnswerChannel,
            (Same(audit.ActionId, "approval.confirm") || Same(audit.ActionId, "approval.cancel-reply"))
                && decision?.Question is { Proposal: not null, Status: QuestionStatus.Answered or QuestionStatus.Cancelled } approval
                ? approval.AnswerChannel : null, fileAccessRequestedRules, recovery?.Digest);
        var json = HostInteractionCodec.Encode(envelope);
        var hash = Hash(sequence, previousHash, json);
        checkpoint?.BeforeAudit(connection, transaction);
        Execute(connection, transaction, """
            INSERT INTO security_audit_events VALUES($sequence,$correlation,$previous,$hash,$envelope);
            UPDATE authority_head SET sequence=$sequence,hash=$hash WHERE singleton=1;
            """, ("$sequence", sequence), ("$correlation", audit.CorrelationId.ToString("D")),
            ("$previous", previousHash), ("$hash", hash), ("$envelope", json));
        if (recovery is not null) { WriteRecoveryBinding(connection, transaction, intent.Request, sequence, recovery); }
        if (decision is not null)
        {
            SessionHistoryPersistence.Decision(connection, transaction, live.Request, session.Generation, decision.Outcome, sequence);
            if (decision.Question?.DetailsOffer is null && (decision.Question?.Status == QuestionStatus.Answered
                || decision.Outcome == HostInteractionOutcome.Cancelled
                    && live.Request.Origin is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
            {
                TouchActivity(connection, transaction, session.SessionId);
            }
        }
        return sequence;
    }

    private static void ValidateAudit(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT sequence,correlation_id,previous_hash,hash,envelope FROM security_audit_events ORDER BY sequence;";
        var anchor = ReadAuditAnchor(connection);
        var sequence = anchor.Sequence;
        var hash = anchor.Hash;
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var json = reader.GetString(4);
                var next = checked(sequence + 1);
                var calculated = Hash(next, hash, json);
                var audit = DecodeAuthorityAudit(reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                    reader.GetString(3), json);
                if (audit.QueueMoveReceipt is { } receipt)
                {
                    ValidateRowAuthority(connection, receipt.Selected.Position, QueueChange(receipt.Selected));
                    ValidateRowAuthority(connection, receipt.Neighbor.Position, QueueChange(receipt.Neighbor));
                }
                if (audit.QueueCancelReceipt is { } cancellation)
                {
                    foreach (var member in cancellation.Entries) { ValidateRowAuthority(connection, member.Position, QueueChange(member)); }
                }
                if (audit.QueueRequeueReceipt is { } replacement)
                {
                    ValidateRowAuthority(connection, replacement.Original.Position, QueueChange(replacement.Original));
                    ValidateRowAuthority(connection, replacement.Original.Position, TaskChange(replacement.OriginalTask));
                    ValidateRowAuthority(connection, replacement.Fresh.Position, QueueChange(replacement.Fresh));
                }
                if (reader.GetInt64(0) != next
                    || !Same(reader.GetString(2), hash) || !Same(reader.GetString(3), calculated))
                {
                    throw new InvalidDataException("The typed interaction audit chain or identity is invalid.");
                }

                sequence = next;
                hash = calculated;
            }
        }
        command.CommandText = "SELECT sequence,hash FROM authority_head WHERE singleton=1;";
        using var head = command.ExecuteReader();
        if (!head.Read() || head.GetInt64(0) != sequence || !Same(head.GetString(1), hash) || head.Read())
        {
            throw new InvalidDataException("The interaction audit head disagrees with its ordered chain.");
        }
    }

    private static AuthorityAudit DecodeAuthorityAudit(long sequence, string correlation, string previous,
        string hash, string json)
    {
        var audit = HostInteractionCodec.Decode<AuthorityAudit>(json);
        if (audit.Audit is null || audit.Request is null || audit.TraceId is null || audit.SpanId is null
            || audit.Changes is null || audit.Changes.Any(change => change is null))
        {
            throw new InvalidDataException("The typed interaction audit has missing required fields.");
        }
        if (sequence <= 0 || !Same(correlation, audit.Audit.CorrelationId.ToString("D"))
            || !Same(hash, Hash(sequence, previous, json))
            || audit.IntentRevision.Value <= 0 || audit.SessionGeneration.Value <= 0
            || audit.Outcome is { } outcome && !Enum.IsDefined(outcome)
            || (audit.QuestionId is null) != (audit.QuestionRevision is null)
            || (audit.ApprovalId is null) != (audit.GrantRevision is null)
            || audit.QuestionRevision is { Value: <= 0 } || audit.GrantRevision is { Value: <= 0 }
            || audit.QuestionId?.Value == Guid.Empty || audit.ApprovalId?.Value == Guid.Empty
            || audit.Audit.ApprovalId == Guid.Empty
            || !AuditRetentionDays.IsValidDeadline(audit.CommittedAt, audit.DueAt)
            || !IsHex(audit.TraceId, 32) || !IsHex(audit.SpanId, 16)
            || audit.Audit.Category != SecurityAuditCategory.SecurityApproval
            || !Same(audit.Audit.TargetId, Id(audit.Request.TaskId))
            || audit.Changes.Any(change => !IsValidAuthorityChange(change))
            || audit.RecoveryDigest is { Length: > 0 } digest && !IsHex(digest, 64))
        {
            throw new InvalidDataException("The typed interaction audit chain or identity is invalid.");
        }
        var batch = Same(audit.Audit.ActionId, "approval.revoke-exact-batch");
        if (audit.DetailsOffer is { } source)
        {
            if (audit.QuestionId is not { } question || audit.QuestionRevision is not { } revision)
            { throw new InvalidDataException("Details audit requires its exact independent question identity."); }
            source.Validate(new(new(audit.Request, question, revision),
                Kora.Core.Presentation.DetailsOfferBinding.CreateSpec(), audit.SessionGeneration, source.ExpiresAt)
            { DetailsOffer = source });
            if (audit.DetailsAnswerChannel is { } channel && channel is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
            { throw new InvalidDataException("Details audit has an invalid actual answer channel."); }
        }
        else if (audit.DetailsAnswerChannel is not null)
        { throw new InvalidDataException("An answer channel cannot fabricate Details audit lineage."); }
        if (audit.ApprovalAnswerChannel is { } approvalChannel
            && (approvalChannel is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || audit.DetailsOffer is not null || audit.QuestionId is null || audit.QuestionRevision is null
                || !(Same(audit.Audit.ActionId, "approval.confirm") && audit.Outcome == HostInteractionOutcome.Approved
                    && audit.ApprovalId is not null
                    || Same(audit.Audit.ActionId, "approval.cancel-reply") && audit.Outcome == HostInteractionOutcome.Cancelled
                    && audit.ApprovalId is null)))
        { throw new InvalidDataException("The actual approval answer channel has no matching exact approval receipt."); }
        var legacyThinkingMigration = string.Equals(audit.Audit.ReasonCode,
            ProviderProfileChanges.Reason(ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1), StringComparison.Ordinal);
        if (Same(audit.Audit.ActionId, ProviderProfileAction)
            && (audit.Request.InvocationId is not null || audit.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || legacyThinkingMigration && audit.Request.Origin != RequestOrigin.LocalUi
                || audit.Audit.Initiator != (legacyThinkingMigration ? SecurityAuditInitiator.System
                    : audit.Request.Origin == RequestOrigin.LocalUi ? SecurityAuditInitiator.TypedCommand : SecurityAuditInitiator.VoiceCommand)
                || audit.Audit.Outcome is not (SecurityAuditOutcome.Requested or SecurityAuditOutcome.Succeeded)
                || audit.RequestedAudit is not null || audit.Audit.ApprovalId is not null || audit.ApprovalId is not null
                || audit.Outcome is not null || audit.QuestionId is not null || audit.QuestionRevision is not null || audit.GrantRevision is not null
                || audit.Audit.Outcome == SecurityAuditOutcome.Requested && !ValidProviderRequestChanges(audit)
                || audit.Audit.Outcome == SecurityAuditOutcome.Succeeded && (audit.Changes.Length != 2
                    || !audit.Changes.Any(change => Same(change.Kind, "session-provider-profile") && Same(change.Id, Id(audit.Request.SessionId)))
                    || !audit.Changes.Any(change => Same(change.Kind, "task") && Same(change.Id, Id(audit.Request.TaskId))
                        && change.Revision == audit.IntentRevision.Value + 1))))
        { throw new InvalidDataException("Provider policy requires exact original input, requested audit and terminal control, never grants."); }
        var queueMove = Same(audit.Audit.ActionId, "queue.move-up") || Same(audit.Audit.ActionId, "queue.move-down");
        var queueCancel = Same(audit.Audit.ActionId, "queue.cancel-selected");
        var queueRequeue = Same(audit.Audit.ActionId, "queue.requeue-expired");
        var queueControl = Same(audit.Audit.ActionId, "queue.pause") || Same(audit.Audit.ActionId, "queue.resume") || queueMove || queueCancel || queueRequeue;
        var credentialRejection = Same(audit.Audit.ActionId, "conversation.credential-rejected");
        var conversationControl = credentialRejection || audit.Audit.ActionId is "conversation.submit" or "conversation.terminal"
            or "conversation.execution" or "conversation.answer" or "conversation.draft.save" or "conversation.draft.clear";
        var permissionControl = Same(audit.Audit.ActionId, "session.permission.set");
        var automaticControl = Same(audit.Audit.ActionId, "approval.automatic");
        if (queueRequeue != (audit.QueueRequeueReceipt is not null))
        {
            throw new InvalidDataException("Expired replacement requires exact typed original and fresh lineage.");
        }
        if (audit.QueueRequeueReceipt is { } replacement)
        {
            replacement.Validate();
            if (replacement.Original.Request.SessionId != audit.Request.SessionId
                || replacement.Fresh.Request.Origin != audit.Request.Origin
                || replacement.Original.Generation != audit.SessionGeneration || replacement.Fresh.EnqueuedAt > audit.CommittedAt
                || replacement.Fresh.Request.RequestId == audit.Request.RequestId || replacement.Fresh.Request.TaskId == audit.Request.TaskId
                || audit.Changes.Length != 6
                || !audit.Changes.Contains(QueueChange(RemovedQueueEntry(replacement.Original, SessionQueueState.Removed)))
                || !audit.Changes.Contains(TaskChange(replacement.OriginalTask.Next(HostTaskState.Cancelled)))
                || !audit.Changes.Contains(QueueChange(replacement.Fresh))
                || !audit.Changes.Contains(TaskChange(new(replacement.Fresh.Request, new(1), HostTaskState.IntentRecorded)))
                || !Same(audit.Changes[4].Kind, "queue-order"))
            {
                throw new InvalidDataException("Expired replacement changes do not match all and only the reviewed old removal and new decision.");
            }
        }
        if (queueCancel != (audit.QueueCancelReceipt is not null))
        {
            throw new InvalidDataException("Selected cancellation requires its complete exact member receipt.");
        }
        if (audit.QueueCancelReceipt is { } cancellation)
        {
            cancellation.Validate();
            if (cancellation.Entries[0].Request.SessionId != audit.Request.SessionId
                || cancellation.Entries[0].Generation != audit.SessionGeneration || cancellation.ObservedAt > audit.CommittedAt
                || audit.Changes.Length < cancellation.Entries.Length * 2 + 1
                || audit.Changes.Length > cancellation.Entries.Length * 2 + 2
                || cancellation.Entries.Any(member => !audit.Changes.Contains(QueueChange(member with
                { Revision = new(checked(member.Revision.Value + 1)), State = SessionQueueState.Cancelled }))
                    || !audit.Changes.Any(change => Same(change.Kind, "task") && Same(change.Id, Id(member.Request.TaskId))))
                || audit.Changes.Count(change => Same(change.Kind, "queue")) != cancellation.Entries.Length
                || audit.Changes.Count(change => Same(change.Kind, "queue-order")) != audit.Changes.Length - cancellation.Entries.Length * 2 - 1)
            {
                throw new InvalidDataException("Selected cancellation changes do not match the complete original exact reviewed set.");
            }
        }
        if (queueMove != (audit.QueueMoveReceipt is not null))
        {
            throw new InvalidDataException("The exact queue move is missing its committed pair lineage.");
        }
        if (audit.QueueMoveReceipt is { } receipt)
        {
            receipt.Validate();
            if (receipt.Selected.Request.SessionId != audit.Request.SessionId
                || receipt.Selected.Generation != audit.SessionGeneration || receipt.ObservedAt > audit.CommittedAt
                || receipt.Up != Same(audit.Audit.ActionId, "queue.move-up"))
            {
                throw new InvalidDataException("Queue move receipt crosses exact session authority or requested direction.");
            }
        }
        var nativeEntryControl = Same(audit.Audit.ActionId, "session.answer-review.set")
            || Same(audit.Audit.ActionId, "conversation.kora-entry");
        var presentationControl = audit.Audit.ActionId is "session.notice.record" or "session.reply.delivery"
            or "session.notice.change" or "session.output.visible";
        var automationControl = ValidateAutomationAudit(audit);
        var koraEntryControl = Same(audit.Audit.ActionId, "conversation.kora-entry");
        var detailsControl = audit.DetailsOffer is not null;
        if (detailsControl && (audit.RequestedGrantRevision is not null || audit.RequestedGrants is not null
            || audit.ApprovalId is not null || audit.GrantRevision is not null || audit.Request.InvocationId is not null
            || !IsDetailsAuditAction(audit.Audit.ActionId)))
        { throw new InvalidDataException("Details audit cannot authorize unrelated question, grant or execution operations."); }
        var pairedControl = queueControl || conversationControl || permissionControl || automaticControl
            || nativeEntryControl || detailsControl || presentationControl || automationControl;
        if ((Same(audit.Audit.ActionId, "approval.revoke-exact") || batch || pairedControl) != (audit.RequestedAudit is not null)
            || !batch && !pairedControl && (audit.RequestedAudit is null) != (audit.RequestedGrantRevision is null)
            || audit.RequestedGrantRevision is { Value: <= 0 }
            || batch != (audit.RequestedGrants is not null)
            || batch && (audit.RequestedGrantRevision is not null || audit.Audit.ApprovalId is not null
                || audit.RequestedGrants!.Length is < 1 or > ExactGrantPage.MaximumRecords
                || audit.RequestedGrants.Any(change => change is null || !Same(change.Kind, "grant")
                    || change.Revision <= 0 || change.Digest is null || !IsHex(change.Digest, 64)
                    || !Guid.TryParseExact(change.Id, "D", out var id) || id == Guid.Empty || !Same(change.Id, id.ToString("D")))
                || audit.RequestedGrants.Select(change => change.Id).Distinct(StringComparer.Ordinal).Count() != audit.RequestedGrants.Length
                || audit.Outcome is not (HostInteractionOutcome.Revoked or HostInteractionOutcome.Conflict)
                || audit.Request.InvocationId is not null
                || audit.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || audit.Audit.Initiator != (audit.Request.Origin == RequestOrigin.ActivatedVoice
                    ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser)
                || audit.Outcome == HostInteractionOutcome.Revoked && audit.Audit.Outcome != SecurityAuditOutcome.Succeeded
                || audit.Outcome == HostInteractionOutcome.Conflict && audit.Audit.Outcome != SecurityAuditOutcome.Denied
                || audit.Outcome == HostInteractionOutcome.Conflict && audit.Changes.Length != 0
                || audit.Outcome == HostInteractionOutcome.Revoked && (audit.Changes.Length != audit.RequestedGrants.Length
                    || audit.RequestedGrants.Any(before => !audit.Changes.Any(after =>
                        Same(after.Kind, "grant") && Same(after.Id, before.Id)
                        && before.Revision < long.MaxValue && after.Revision == before.Revision + 1)))))
        {
            throw new InvalidDataException("Exact revocation is missing its requested audit and inspected revision.");
        }
        if (queueControl && (audit.RequestedGrantRevision is not null || audit.RequestedGrants is not null
            || audit.Audit.ApprovalId is not null || audit.ApprovalId is not null || audit.GrantRevision is not null
            || audit.Outcome is not null || audit.QuestionId is not null || audit.QuestionRevision is not null
            || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded
            || audit.Request.InvocationId is not null || audit.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || audit.Audit.Initiator != (audit.Request.Origin == RequestOrigin.LocalUi
                ? SecurityAuditInitiator.TypedCommand : SecurityAuditInitiator.VoiceCommand)
            || !queueCancel && !queueRequeue && audit.Changes.Length != (queueMove ? 2 : 1)
            || queueMove && !Same(audit.Changes[0].Kind, "queue-order")
            || !Same(audit.Changes[queueCancel || queueRequeue ? ^1 : queueMove ? 1 : 0].Kind, "task")
            || !Same(audit.Changes[queueCancel || queueRequeue ? ^1 : queueMove ? 1 : 0].Id, Id(audit.Request.TaskId))
            || audit.IntentRevision.Value == long.MaxValue || audit.Changes[queueCancel || queueRequeue ? ^1 : queueMove ? 1 : 0].Revision != audit.IntentRevision.Value + 1))
        {
            throw new InvalidDataException("Queue control requires exact original input and a terminal task receipt, never grants or persisted dispatch authority.");
        }
        if (audit.RequestedAudit is { } requested && (requested.Outcome != SecurityAuditOutcome.Requested
            || requested.CorrelationId != audit.Audit.CorrelationId || requested.Category != audit.Audit.Category
            || !Same(requested.ActionId, audit.Audit.ActionId) || requested.Initiator != audit.Audit.Initiator
            || !Same(requested.TargetId, audit.Audit.TargetId) || requested.ApprovalId != audit.Audit.ApprovalId
            || audit.Audit.Outcome is not (SecurityAuditOutcome.Succeeded or SecurityAuditOutcome.Denied)
                && !((conversationControl || detailsControl) && audit.Audit.Outcome is SecurityAuditOutcome.Cancelled or SecurityAuditOutcome.Unknown)
            || !(Same(requested.ActionId, "approval.revoke-exact") || batch || pairedControl)
            || !pairedControl
                && audit.Request.Origin != RequestOrigin.LocalUi
                && !((Same(requested.ActionId, "approval.revoke-exact") || batch)
                    && audit.Request.Origin == RequestOrigin.ActivatedVoice && audit.Request.InvocationId is null
                    && audit.Audit.Initiator == SecurityAuditInitiator.VoiceCommand)))
        {
            throw new InvalidDataException("The exact-revocation requested and terminal audit pair is invalid.");
        }
        if (automaticControl && (audit.Audit.AutomaticApproval is not { } automatic
            || automatic.Request != audit.Request || automatic.Policy != audit.PermissionPolicy
            || audit.RequestedAudit?.AutomaticApproval != automatic
            || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded || !Same(audit.Audit.ReasonCode ?? string.Empty, "approve-all")
            || audit.RequestedGrantRevision is not null || audit.RequestedGrants is not null
            || audit.Audit.ApprovalId is not null || audit.ApprovalId is not null || audit.GrantRevision is not null
            || audit.Outcome is not null || audit.QuestionId is not null || audit.Changes.Length != 0))
        { throw new InvalidDataException("Automatic approval requires exact digest-only requested/terminal policy authority without grants or mutations."); }
        if (nativeEntryControl && (audit.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || audit.Audit.Initiator != (audit.Request.Origin == RequestOrigin.ActivatedVoice
                ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand)
            || audit.Request.InvocationId is not null
            || audit.RequestedAudit is null || audit.RequestedGrantRevision is not null || audit.RequestedGrants is not null
            || audit.Audit.ApprovalId is not null || audit.Outcome is not null || audit.QuestionId is not null || audit.ApprovalId is not null
            || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded
            || audit.Changes.Length != 2
            || audit.Changes.Count(change => koraEntryControl
                ? Same(change.Kind, "kora-entry") && Same(change.Id, Id(audit.Request.RequestId))
                : Same(change.Kind, "answer-review")) != 1
            || audit.Changes.Count(change => Same(change.Kind, "task") && Same(change.Id, Id(audit.Request.TaskId))
                && change.Revision == audit.IntentRevision.Value + 1) != 1))
        { throw new InvalidDataException("Answer reviews and Kora chat entries require exact original-user input, requested/terminal audit and a terminal control without grants."); }
        if (permissionControl && (audit.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || audit.Request.InvocationId is not null
            || audit.Audit.Initiator != (audit.Request.Origin == RequestOrigin.LocalUi
                ? SecurityAuditInitiator.TypedCommand : SecurityAuditInitiator.VoiceCommand)
            || audit.RequestedGrantRevision is not null || audit.RequestedGrants is not null || audit.Audit.ApprovalId is not null
            || audit.Outcome is not null || audit.QuestionId is not null || audit.ApprovalId is not null
            || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded
            || audit.Changes.Count(change => Same(change.Kind, "session-permission") && Same(change.Id, Id(audit.Request.SessionId))) != 1
            || audit.Changes.Any(change => change.Kind is not ("session-permission" or "question"))))
        { throw new InvalidDataException("Session permission requires exact original input and separate requested/terminal authority without grants."); }
        var recoveryChanges = audit.Changes.Where(change => change.Kind is "conversation-retry" or "attempt-settlement").ToArray();
        if (recoveryChanges.Length > 1 || recoveryChanges.Any(change =>
            !Same(change.Id, Id(audit.Request.RequestId)) || change.Revision != 1
            || (Same(change.Kind, "conversation-retry")
                ? !Same(audit.Audit.ActionId, "conversation.submit") || audit.Request.Origin != RequestOrigin.LocalUi
                : !Same(audit.Audit.ActionId, "conversation.answer"))))
        { throw new InvalidDataException("Retry metadata requires its exact audited retention or completion."); }
        if (conversationControl && (audit.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice or RequestOrigin.Scheduled)
            || audit.Request.Origin != RequestOrigin.LocalUi && audit.Audit.ActionId.StartsWith("conversation.draft.", StringComparison.Ordinal)
            || audit.Request.Origin == RequestOrigin.Scheduled && credentialRejection
            || audit.Request.InvocationId is not null
            || audit.RequestedGrantRevision is not null || audit.RequestedGrants is not null || audit.Audit.ApprovalId is not null
            || audit.Outcome is not null || audit.QuestionId is not null || audit.ApprovalId is not null
            || audit.Audit.Initiator != ConversationInitiator(audit.Request.Origin)
            || audit.Changes.Length != (credentialRejection ? 1 : 2 + recoveryChanges.Length)
            || !audit.Changes.Any(change => Same(change.Kind, "task") && Same(change.Id, Id(audit.Request.TaskId)))
            || !credentialRejection && !audit.Changes.Any(change =>
                Same(change.Kind, audit.Audit.ActionId.StartsWith("conversation.draft.", StringComparison.Ordinal)
                    ? "conversation-draft" : "conversation-message")
                && Same(change.Id, audit.Audit.ActionId.StartsWith("conversation.draft.", StringComparison.Ordinal)
                    ? Id(audit.Request.SessionId) : Id(audit.Request.RequestId)))))
        { throw new InvalidDataException("Conversation requires exact original user input, requested/terminal audit and task lineage without grants; drafts remain native-only."); }
        if (credentialRejection && (audit.Audit.Outcome != SecurityAuditOutcome.Denied
            || !Same(audit.Audit.ReasonCode ?? string.Empty, "credential-like-content")))
        { throw new InvalidDataException("Credential rejection audit must be a content-free denial."); }
        ValidatePresentationAudit(audit);
        ValidateVisibleOutputAudit(audit);
        ValidateFileAccessAudit(audit);
        return audit;
    }

    private static void ValidateRows(SqliteConnection connection)
    {
        _ = ReadQuestions(connection);
        _ = ReadGrants(connection);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id,generation,state,audit_sequence FROM work_sessions;";
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var row = DecodeSession(reader);
                ValidateRowAuthority(connection, reader.GetInt64(3), SessionChange(row.Authority, (int)row.State));
            }
        }
        command.CommandText = """
            SELECT 1 FROM (
                SELECT json_extract(c.value,'$.Id') AS id, MAX(a.sequence) AS sequence
                FROM security_audit_events a, json_each(a.envelope,'$.Changes') c
                WHERE json_extract(c.value,'$.Kind')='session' GROUP BY json_extract(c.value,'$.Id')
            ) latest LEFT JOIN work_sessions s ON s.session_id=latest.id
            WHERE s.audit_sequence IS NULL OR s.audit_sequence<>latest.sequence LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        {
            throw new InvalidDataException("Committed session authority or tombstone is missing or stale; replacement is forbidden.");
        }
        command.CommandText = "SELECT * FROM host_observations;";
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var observation = DecodeObservation(reader, reader.FieldCount == 8 ? reader.GetString(7) : null);
                ValidateRowAuthority(connection, reader.GetInt64(6), Change("observation", Id(observation.Request.RequestId),
                    observation.Revision.Value, reader.GetString(5)));
            }
        }
        command.CommandText = "PRAGMA foreign_key_check;";
        using var violations = command.ExecuteReader();
        if (violations.Read())
        {
            throw new InvalidDataException("Interaction state has missing session or authoritative audit ownership.");
        }
    }

    private static SessionRow RequireSession(SqliteConnection connection, HostId<SessionIdentity> id) =>
        ReadSession(connection, id) ?? throw new InvalidDataException("A durable host-owned work session is required.");

    private static SessionRow? ReadSession(SqliteConnection connection, HostId<SessionIdentity> id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id,generation,state FROM work_sessions WHERE session_id=$id;";
        command.Parameters.AddWithValue("$id", Id(id));
        using var reader = command.ExecuteReader();
        return reader.Read() ? DecodeSession(reader) : null;
    }

    private static SessionRow DecodeSession(SqliteDataReader reader) =>
        new(new(new(ParseId(reader.GetString(0))), new(reader.GetInt64(1)), reader.GetInt64(2) == 0),
            reader.GetInt64(2));

    private static Observation? ReadObservation(SqliteConnection connection, HostRequest request)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT * FROM host_observations WHERE request_id=$id;
            """;
        command.Parameters.AddWithValue("$id", Id(request.RequestId));
        using var reader = command.ExecuteReader();
        // Migration validation reads the legacy single-row shape as well as the new invocation-keyed rows.
        while (reader.Read())
        {
            var observation = DecodeObservation(reader, reader.FieldCount == 8 ? reader.GetString(7) : null);
            if (observation.Request.InvocationId != request.InvocationId) { continue; }
            if (observation.Request != request)
            {
                throw new InvalidOperationException("The trusted host snapshot identity conflicts.");
            }
            return observation;
        }
        return null;
    }

    private static Observation DecodeObservation(SqliteDataReader reader, string? invocation = null)
    {
        var value = HostInteractionCodec.Decode<Observation>(reader.GetString(5));
        if (value.Request is null || !Same(Id(value.Request.RequestId), reader.GetString(0)) || !Same(Id(value.Request.SessionId), reader.GetString(1))
            || value.RunId != ParseId(reader.GetString(2)) || value.Revision.Value != reader.GetInt64(3)
            || value.Generation.Value != reader.GetInt64(4) || value.Policy is null
            || (value.Proposal is { } proposal && proposal.Request != value.Request)
            || invocation is not null && !Same(ObservationInvocation(value.Request), invocation))
        {
            throw new InvalidDataException("The trusted observation identity/projection is invalid.");
        }
        return value;
    }

    private static string ObservationInvocation(HostRequest request) => request.InvocationId?.Value.ToString("D") ?? string.Empty;

    private static ImmutableArray<HostQuestionRecord> ReadQuestions(SqliteConnection connection,
        HostId<SessionIdentity>? session = null, Guid? after = null, int? limit = null)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT question_id,request_id,session_id,revision,payload,audit_sequence FROM host_questions
            WHERE ($session IS NULL OR session_id=$session) AND question_id>$after
            ORDER BY question_id LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$session", session is { } id ? Id(id) : DBNull.Value);
        command.Parameters.AddWithValue("$after", after?.ToString("D") ?? string.Empty);
        command.Parameters.AddWithValue("$limit", limit ?? -1);
        using var reader = command.ExecuteReader();
        var questions = ImmutableArray.CreateBuilder<HostQuestionRecord>();
        while (reader.Read())
        {
            questions.Add(ReadQuestionRow(connection, reader));
        }
        return questions.ToImmutable();
    }

    private static HostQuestionRecord ReadQuestionRow(SqliteConnection connection, SqliteDataReader reader)
    {
        var question = HostInteractionCodec.Decode<HostInteractionCodec.QuestionData>(reader.GetString(4)).ToQuestion();
        if (!Same(Id(question.Key.QuestionId), reader.GetString(0)) || !Same(Id(question.Key.Request.RequestId), reader.GetString(1))
            || !Same(Id(question.Key.Request.SessionId), reader.GetString(2)) || question.Key.Revision.Value != reader.GetInt64(3))
        { throw new InvalidDataException("The typed question and indexed identity disagree."); }
        ValidateRowAuthority(connection, reader.GetInt64(5), Change("question", Id(question.Key.QuestionId),
            question.Key.Revision.Value, reader.GetString(4)));
        return question;
    }

    private static ImmutableArray<OperationGrant> ReadGrants(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT approval_id,revision,payload,0,session_id,audit_sequence FROM scoped_grants
            UNION ALL SELECT approval_id,revision,payload,1,NULL,audit_sequence FROM perpetual_grants ORDER BY approval_id;
            """;
        using var reader = command.ExecuteReader();
        var grants = ImmutableArray.CreateBuilder<OperationGrant>();
        while (reader.Read())
        {
            var grant = HostInteractionCodec.Decode<OperationGrant>(reader.GetString(2));
            grant.Validate();
            if (!Same(Id(grant.Id), reader.GetString(0)) || grant.Revision.Value != reader.GetInt64(1)
                || IsRetained(grant.Scope) != (reader.GetInt64(3) == 1)
                || (!IsRetained(grant.Scope) && !Same(Id(grant.ApprovedProposal.Request.SessionId), reader.GetString(4)))
                || grants.Any(g => g.Id == grant.Id))
            {
                throw new InvalidDataException("The typed grant scope/provenance projection is invalid.");
            }
            ValidateRowAuthority(connection, reader.GetInt64(5), Change("grant", Id(grant.Id), grant.Revision.Value, reader.GetString(2)));
            grants.Add(grant);
        }
        return grants.ToImmutable();
    }

    private SessionPermissionPolicy? InitialSessionPermission(WorkSessionAuthorization session) =>
        sessionPermissionDefault is { } read ? new(session.SessionId, session.Generation, new(2), read()) : null;

    private void WriteSession(SqliteConnection connection, SqliteTransaction transaction,
        WorkSessionAuthorization session, int state, long sequence, SessionPermissionPolicy? initialPolicy = null)
    {
        var created = ReadSession(connection, session.SessionId) is null;
        MarkSessionListChanged();
        Execute(connection, transaction, """
            INSERT INTO work_sessions VALUES($id,$generation,$state,$audit)
            ON CONFLICT(session_id) DO UPDATE SET generation=excluded.generation,state=excluded.state,audit_sequence=excluded.audit_sequence;
            """, ("$id", Id(session.SessionId)), ("$generation", session.Generation.Value), ("$state", state), ("$audit", sequence));
        Execute(connection, transaction, """
            DELETE FROM session_permission WHERE session_id=$id;
            DELETE FROM session_admissions WHERE session_id=$id;
            """, ("$id", Id(session.SessionId)));
        if (created)
        {
            SeedProviderState(connection, transaction, session.SessionId, 0, ProviderPhase.Ready);
        }
        if (created && session.IsActive && sessionPermissionDefault is not null)
        {
            var policy = initialPolicy ?? throw new InvalidDataException("The new session's default permission policy is missing.");
            policy.Validate(session);
            Execute(connection, transaction, "INSERT INTO session_permission VALUES($id,$generation,$revision,$level,$audit);",
                ("$id", Id(session.SessionId)), ("$generation", policy.Generation.Value),
                ("$revision", policy.Revision.Value), ("$level", (int)policy.Level), ("$audit", sequence));
        }
        SessionHistoryPersistence.Seed(connection, transaction, session.SessionId, session.Generation, baseline: false);
        SeedActivity(connection, transaction, session.SessionId);
        if (state == 0) { TouchActivity(connection, transaction, session.SessionId); }
    }

    private static void WriteQuestion(SqliteConnection connection, SqliteTransaction transaction,
        HostQuestionRecord question, long sequence)
    {
        var written = Execute(connection, transaction, """
            INSERT INTO host_questions VALUES($id,$request,$session,$revision,$payload,$audit)
            ON CONFLICT(question_id) DO UPDATE SET revision=excluded.revision,payload=excluded.payload,audit_sequence=excluded.audit_sequence
            WHERE host_questions.request_id=excluded.request_id AND host_questions.session_id=excluded.session_id
                AND host_questions.revision+1=excluded.revision;
            """, ("$id", Id(question.Key.QuestionId)), ("$request", Id(question.Key.Request.RequestId)),
            ("$session", Id(question.Key.Request.SessionId)), ("$revision", question.Key.Revision.Value),
            ("$payload", HostInteractionCodec.Encode(HostInteractionCodec.QuestionData.From(question))), ("$audit", sequence));
        if (written != 1)
        {
            throw new InvalidDataException("The durable question identity or revision conflicts with another record.");
        }
        SessionHistoryPersistence.Question(connection, transaction, question, sequence);
    }

    // Always grants and Never refusals both outlive the session that created them.
    private static bool IsRetained(OperationGrantScope scope) =>
        scope is OperationGrantScope.Perpetual or OperationGrantScope.Never;

    private void WriteGrant(SqliteConnection connection, SqliteTransaction transaction, OperationGrant grant, long sequence)
    {
        var perpetual = IsRetained(grant.Scope);
        var table = perpetual ? "perpetual_grants" : "scoped_grants";
        var written = Execute(connection, transaction,
            $"INSERT INTO {table}(approval_id,revision,payload,audit_sequence{(perpetual ? "" : ",session_id")}) "
            + $"VALUES($id,$revision,$payload,$audit{(perpetual ? "" : ",$session")}) "
            + "ON CONFLICT(approval_id) DO UPDATE SET revision=excluded.revision,payload=excluded.payload,audit_sequence=excluded.audit_sequence "
            + $"WHERE {table}.revision+1=excluded.revision;",
            ("$id", Id(grant.Id)), ("$revision", grant.Revision.Value), ("$payload", HostInteractionCodec.Encode(grant)),
            ("$audit", sequence), ("$session", Id(grant.ApprovedProposal.Request.SessionId)));
        if (written != 1)
        {
            throw new InvalidDataException("The durable grant revision conflicts.");
        }
        if (grant.Scope == OperationGrantScope.Session)
        { changedPermissions.GetOrCreateValue(transaction).Add(grant.ApprovedProposal.Request.SessionId); }
        if (grant.Status == OperationGrantStatus.Revoked)
        {
            Execute(connection, transaction, "DELETE FROM saved_scripts WHERE approval_id=$id;", ("$id", Id(grant.Id)));
        }
    }

    private static OperationGrant EndGrant(OperationGrant grant, string reason) => grant with
    {
        Revision = new(checked(grant.Revision.Value + 1)),
        Status = OperationGrantStatus.Revoked,
        RevocationReason = reason,
    };

    private static int Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql,
        params (string Name, object Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }
        try
        {
            return command.ExecuteNonQuery();
        }
        catch (SqliteException exception)
        {
            throw new IOException("The authoritative interaction write failed; no decision was admitted.", exception);
        }
    }

    private static string Id<T>(HostId<T> id) => id.Value.ToString("D");
    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.Ordinal);
    private static bool IsHex(string text, int length) =>
        text.Length == length && text.Any(c => c != '0') && text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static Guid ParseId(string text) =>
        Guid.TryParseExact(text, "D", out var id) && id != Guid.Empty && Same(text, id.ToString("D"))
            ? id : throw new InvalidDataException("A durable authority identity is invalid.");
    private static string Hash(long sequence, string previous, string envelope) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            sequence.ToString(CultureInfo.InvariantCulture) + "\n" + previous + "\n" + envelope)));

    private sealed record SessionRow(WorkSessionAuthorization Authority, long State);
    private sealed record Observation(HostRequest Request, Guid RunId, HostRevision Revision,
        HostRevision Generation, HostAuthorizationPolicy Policy, HostOperationProposal? Proposal)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public LocalHandoffObservation? LocalHandoff { get; init; }
    }
    private sealed record AuthorityAudit(HostRequest Request, HostRevision IntentRevision, HostRevision SessionGeneration,
        SecurityAuditEvent Audit, string TraceId, string SpanId, DateTimeOffset CommittedAt, DateTimeOffset DueAt,
        HostInteractionOutcome? Outcome, HostId<QuestionIdentity>? QuestionId, HostRevision? QuestionRevision,
        HostId<ApprovalIdentity>? ApprovalId, HostRevision? GrantRevision, AuthorityChange[] Changes,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SecurityAuditEvent? RequestedAudit = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HostRevision? RequestedGrantRevision = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AuthorityChange[]? RequestedGrants = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SessionQueueMoveReceipt? QueueMoveReceipt = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SessionQueueCancelReceipt? QueueCancelReceipt = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SessionQueueRequeueReceipt? QueueRequeueReceipt = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SessionPermissionAdmission? PermissionAdmission = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SessionPermissionPolicy? PermissionPolicy = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Kora.Core.Presentation.DetailsOfferBinding? DetailsOffer = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RequestOrigin? DetailsAnswerChannel = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RequestOrigin? ApprovalAnswerChannel = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AuthorityChange[]? FileAccessRequestedRules = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RecoveryDigest = null);

    private sealed record AuthorityChange(string Kind, string Id, long Revision, string Digest);

    private static bool IsValidAuthorityChange(AuthorityChange change) =>
        change is not null && change.Digest is not null && IsHex(change.Digest, 64) && change.Revision > 0
        && change.Kind is ("session" or "observation" or "question" or "grant" or "metadata" or "task" or "wait"
            or "original-control" or "metadata-source" or "host-control" or "session-provider-operation"
            or "queue" or "queue-order" or "retention" or "memory" or "session-file" or "session-file-operation" or "session-provider-profile" or "session-provider-baseline"
            or "conversation-draft" or "conversation-message" or "session-permission" or "session-admission" or "answer-review" or "presentation" or "output-visible" or "automation"
            or "session-source" or "kora-entry" or "file-access-rule" or "conversation-retry" or "attempt-settlement")
        && Guid.TryParseExact(change.Id, "D", out var id) && id != Guid.Empty && Same(change.Id, id.ToString("D"));

    private static AuthorityChange Change(string kind, string id, long revision, string payload) =>
        new(kind, id, revision, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(payload))));
    private static AuthorityChange SessionChange(WorkSessionAuthorization session, int state) =>
        Change("session", Id(session.SessionId), session.Generation.Value,
            HostInteractionCodec.Encode(new SessionRow(session, state)));
    private static AuthorityChange QuestionChange(HostQuestionRecord question) =>
        Change("question", Id(question.Key.QuestionId), question.Key.Revision.Value,
            HostInteractionCodec.Encode(HostInteractionCodec.QuestionData.From(question)));
    private static AuthorityChange GrantChange(OperationGrant grant) =>
        Change("grant", Id(grant.Id), grant.Revision.Value, HostInteractionCodec.Encode(grant));

    private static AuthorityAudit ValidateRowAuthority(SqliteConnection connection, long sequence, AuthorityChange change)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT envelope FROM security_audit_events WHERE sequence=$sequence;";
        command.Parameters.AddWithValue("$sequence", sequence);
        var json = command.ExecuteScalar() as string
            ?? throw new InvalidDataException("The state record is missing its authoritative audit commit.");
        var audit = HostInteractionCodec.Decode<AuthorityAudit>(json);
        if (!audit.Changes.Contains(change))
        {
            throw new InvalidDataException("The state record is not bound to its typed authoritative audit commit.");
        }
        return audit;
    }
}