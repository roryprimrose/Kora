using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IExactGrantStore
{
    private readonly Lock exactGrantControlGate = new();
    private readonly HashSet<HostId<SessionIdentity>> exactGrantControlSessions = [];
    private ExactGrantBatch? currentExactGrantBatch;
    private readonly byte[] exactGrantCursorKey = RandomNumberGenerator.GetBytes(32);
    // No Open/ValidateAuthority here: those collect all grants. Passive reads use the initialized
    // shared private lease and validate only bounded exact rows and their committed provenance.
    public ValueTask<ExactGrantPage> ReadExactGrantPageAsync(ExactGrantCursor? cursor, CancellationToken cancellationToken) =>
        ReadExactGrantPageAsync(ExactGrantQuery.Unfiltered, cursor, cancellationToken);

    public ValueTask<ExactGrantPage> ReadExactGrantPageAsync(ExactGrantQuery query, ExactGrantCursor? cursor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            var identity = RequireInspectionIdentity();
            using var connection = database.OpenReadOnly(cancellationToken);
            using var transaction = connection.BeginTransaction(deferred: true);
            var snapshot = ReadAuditSnapshot(connection, identity, null);
            var head = (Sequence: snapshot.AuthorityCeiling!.Value, Hash: snapshot.AuthorityCeilingDigest!);
            if (cursor is not null && (!Same(cursor.StoreIdentity, identity)
                || cursor.AuditSequence != head.Sequence || !Same(cursor.AuditHash, head.Hash) || cursor.After == Guid.Empty
                || !Same(cursor.QueryDigest, query.Digest) || !ValidExactGrantCursor(cursor)))
            {
                throw new InvalidDataException("The exact-grant continuation changed; start a fresh inventory.");
            }
            if (cursor is not null && ReadExactGrant(connection, new(cursor.After), identity) is null)
            {
                throw new InvalidDataException("The exact-grant continuation record is unavailable.");
            }
            using var command = ExactGrantCommand(connection, cursor?.After, exact: null);
            using var rows = command.ExecuteReader();
            var records = ImmutableArray.CreateBuilder<ExactGrantInspection>();
            var bytes = 0;
            var more = false;
            var scanned = 0;
            var advanced = 0;
            var omitted = 0;
            Guid? after = null;
            while (rows.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = DecodeExactGrant(connection, rows, identity);
                scanned++;
                // Filter only after canonical row, partition, duplicate and committed provenance validation.
                var matches = query.Matches(item.Grant);
                var size = Encoding.UTF8.GetByteCount(HostInteractionCodec.Encode(item));
                if (advanced == ExactGrantPage.MaximumRecords || matches && bytes + size > ExactGrantPage.MaximumBytes)
                {
                    more = true;
                    break;
                }
                advanced++;
                after = item.Grant.Id.Value;
                if (matches)
                {
                    records.Add(item);
                    bytes += size;
                }
                else { omitted++; }
            }
            cancellationToken.ThrowIfCancellationRequested();
            database.VerifyFiles();
            if (!Same(identity, RequireInspectionIdentity()))
            {
                throw new InvalidDataException("The initialized exact-grant store changed during inspection.");
            }
            if (more && after is null) { throw new InvalidDataException("An exact-grant record cannot fit the bounded inventory."); }
            var continuation = more ? SignExactGrantCursor(new(identity, head.Sequence, head.Hash, after!.Value, query.Digest)) : null;
            return new ExactGrantPage(records.ToImmutable(), continuation, scanned, omitted, after,
                more && advanced == ExactGrantPage.MaximumRecords);
        }, cancellationToken));
    }

    private ExactGrantCursor SignExactGrantCursor(ExactGrantCursor cursor) =>
        cursor with { Proof = Convert.ToHexStringLower(HMACSHA256.HashData(exactGrantCursorKey,
            Encoding.UTF8.GetBytes(HostInteractionCodec.Encode(cursor with { Proof = string.Empty })))) };

    private bool ValidExactGrantCursor(ExactGrantCursor cursor)
    {
        if (cursor.Proof is null || cursor.Proof.Length != 64) { return false; }
        var expected = SignExactGrantCursor(cursor).Proof;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(cursor.Proof));
    }

    public ValueTask<ExactGrantInspection?> InspectExactGrantAsync(HostId<ApprovalIdentity> id, CancellationToken cancellationToken)
    {
        id.Validate();
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            var identity = RequireInspectionIdentity();
            using var connection = database.OpenReadOnly(cancellationToken);
            using var transaction = connection.BeginTransaction(deferred: true);
            _ = ReadAuditSnapshot(connection, identity, null);
            var record = ReadExactGrant(connection, id, identity);
            cancellationToken.ThrowIfCancellationRequested();
            database.VerifyFiles();
            return record;
        }, cancellationToken));
    }

    public async ValueTask<WorkSessionAuthorization> CreateExactGrantControlSessionAsync(
        HostRequest request, Func<bool> admitted, CancellationToken cancellationToken)
    {
        var session = await RunHostMutationAsync(request, "session.create.exact-grant-control", (connection, transaction, intent, audit) =>
        {
            if (request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || request.Origin == RequestOrigin.ActivatedVoice && request.InvocationId is not null
                || ReadSession(connection, request.SessionId) is not null || !admitted())
            {
                throw new InvalidOperationException("Exact-grant control requires fresh original native user input.");
            }
            return WriteNamedHostSession(connection, transaction, intent, audit, request.SessionId, "Permission grants");
        }, cancellationToken, admitted, requireIdle: false).ConfigureAwait(false);
        lock (exactGrantControlGate) { exactGrantControlSessions.Add(session.SessionId); }
        return session;
    }

    public ValueTask<HostInteractionDecision> RevokeExactGrantAsync(HostRequest request, HostRevision controlGeneration,
        ExactGrantInspection preview, SecurityAuditEvent requested, Func<bool> admitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preview);
        RequireLive(request);
        if (request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || request.Origin == RequestOrigin.ActivatedVoice && request.InvocationId is not null
            || !Same(requested.ActionId, "approval.revoke-exact")
            || requested.Outcome != SecurityAuditOutcome.Requested || requested.ApprovalId != preview.Grant.Id.Value
            || requested.Initiator != (request.Origin == RequestOrigin.ActivatedVoice
                ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser))
        {
            throw new InvalidOperationException("Exact revocation requires its original native-user control intent and typed audit.");
        }
        return new(Task.Run(() => tasks.WithCommittedIntent(request, (connection, intent) =>
        {
            using var storage = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Storage);
            RequireValidatedAuthority(connection);
            using var transaction = connection.BeginTransaction();
            var control = RequireSession(connection, request.SessionId).Authority;
            bool isCurrentControl;
            lock (exactGrantControlGate) { isCurrentControl = exactGrantControlSessions.Contains(request.SessionId); }
            if (!isCurrentControl || !control.IsActive
                || control.Generation != controlGeneration || !admitted())
            {
                throw new InvalidOperationException("Exact-grant control session, ownership or privacy is unavailable.");
            }
            var current = ReadExactGrant(connection, preview.Grant.Id, RequireInspectionIdentity());
            HostInteractionDecision decision;
            if (current != preview || current.Grant.Status != OperationGrantStatus.Active)
            {
                decision = new(HostInteractionOutcome.Conflict, "exact-grant-preview-changed");
            }
            else
            {
                decision = new(HostInteractionOutcome.Revoked, "explicit-user-revocation",
                    Grant: current.Grant.Revoke("explicit-user-revocation"));
            }
            var terminal = requested.WithOutcome(decision.Grant is null ? SecurityAuditOutcome.Denied : SecurityAuditOutcome.Succeeded,
                decision.Reason);
            var sequence = AppendAudit(connection, transaction, intent, control, terminal, decision,
                decision.Grant is { } changed ? [GrantChange(changed)] : [], requested, preview.Grant.Revision);
            if (decision.Grant is { } revoked) { WriteGrant(connection, transaction, revoked, sequence); }
            Commit(transaction, request, cancellationToken, admitted);
            storage.Complete(HostOperationOutcome.Completed);
            return decision;
        }, cancellationToken), cancellationToken));
    }

    public ValueTask<ExactGrantBatch> PreviewExactGrantBatchAsync(ExactGrantBatch selection, CancellationToken cancellationToken)
    {
        selection.Validate();
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            var identity = RequireInspectionIdentity();
            using var connection = database.OpenReadOnly(cancellationToken);
            using var transaction = connection.BeginTransaction(deferred: true);
            _ = ReadAuditSnapshot(connection, identity, null);
            foreach (var target in selection.Records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (ReadExactGrant(connection, target.Grant.Id, identity) != target)
                {
                    throw new InvalidOperationException("A selected exact record changed or is unavailable. Refresh the inventory and review a new complete batch.");
                }
            }
            var preview = selection with { PreviewId = Guid.NewGuid() };
            preview.Validate();
            cancellationToken.ThrowIfCancellationRequested();
            database.VerifyFiles();
            lock (exactGrantControlGate) { currentExactGrantBatch = preview; }
            return preview;
        }, cancellationToken));
    }

    public ValueTask<ExactGrantBatchDecision> RevokeExactGrantBatchAsync(HostRequest request, HostRevision controlGeneration,
        ExactGrantBatch preview, SecurityAuditEvent requested, Func<bool> admitted, CancellationToken cancellationToken)
    {
        preview.Validate();
        RequireLive(request);
        if (request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || request.InvocationId is not null || !Same(requested.ActionId, "approval.revoke-exact-batch")
            || requested.Outcome != SecurityAuditOutcome.Requested || requested.ApprovalId is not null
            || requested.Initiator != (request.Origin == RequestOrigin.ActivatedVoice
                ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser))
        {
            throw new InvalidOperationException("Exact batch revocation requires its original user control intent and typed audit.");
        }
        return new(Task.Run(() => tasks.WithCommittedIntent(request, (connection, intent) =>
        {
            using var storage = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Storage);
            RequireValidatedAuthority(connection);
            using var transaction = connection.BeginTransaction();
            var control = RequireSession(connection, request.SessionId).Authority;
            bool isCurrentControl;
            bool isCurrentPreview;
            lock (exactGrantControlGate)
            {
                isCurrentControl = exactGrantControlSessions.Contains(request.SessionId);
                isCurrentPreview = ReferenceEquals(currentExactGrantBatch, preview);
            }
            if (!isCurrentControl || !control.IsActive || control.Generation != controlGeneration || !admitted())
            {
                throw new InvalidOperationException("Exact batch control, ownership or privacy is unavailable.");
            }
            var identity = RequireInspectionIdentity();
            var unchanged = isCurrentPreview;
            foreach (var target in preview.Records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Validate every selected row before constructing or writing any changed authority.
                unchanged &= ReadExactGrant(connection, target.Grant.Id, identity) == target;
            }
            var revoked = unchanged
                ? preview.Records.Select(item => item.Grant.Revoke("explicit-user-revocation")).ToImmutableArray()
                : ImmutableArray<OperationGrant>.Empty;
            var result = new ExactGrantBatchDecision(unchanged ? HostInteractionOutcome.Revoked : HostInteractionOutcome.Conflict,
                unchanged ? "explicit-user-revocation" : "exact-grant-batch-preview-changed", revoked);
            var terminal = requested.WithOutcome(unchanged ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied, result.Reason);
            var decision = new HostInteractionDecision(result.Outcome, result.Reason);
            var sequence = AppendAudit(connection, transaction, intent, control, terminal, decision,
                revoked.Select(GrantChange).ToArray(), requested, requestedGrants: preview.Records.Select(item => GrantChange(item.Grant)).ToArray());
            foreach (var grant in revoked)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteGrant(connection, transaction, grant, sequence);
            }
            Commit(transaction, request, cancellationToken, () =>
            {
                if (!admitted()) { return false; }
                lock (exactGrantControlGate) { return !unchanged || ReferenceEquals(currentExactGrantBatch, preview); }
            });
            lock (exactGrantControlGate)
            {
                if (ReferenceEquals(currentExactGrantBatch, preview)) { currentExactGrantBatch = null; }
            }
            storage.Complete(HostOperationOutcome.Completed);
            return result;
        }, cancellationToken), cancellationToken));
    }

    private static SqliteCommand ExactGrantCommand(SqliteConnection connection, Guid? after, HostId<ApprovalIdentity>? exact)
    {
        var command = connection.CreateCommand();
        command.CommandText = """
            SELECT approval_id,revision,CASE WHEN length(CAST(payload AS BLOB))<=$bytes THEN payload ELSE NULL END,
                perpetual,session_id,audit_sequence,
                EXISTS(SELECT 1 FROM scoped_grants s WHERE s.approval_id=g.approval_id)
                    AND EXISTS(SELECT 1 FROM perpetual_grants p WHERE p.approval_id=g.approval_id)
            FROM (
                SELECT approval_id,revision,payload,0 AS perpetual,session_id,audit_sequence FROM scoped_grants
                UNION ALL SELECT approval_id,revision,payload,1,NULL,audit_sequence FROM perpetual_grants) g
            WHERE approval_id>$after AND ($exact IS NULL OR approval_id=$exact)
            ORDER BY approval_id LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$bytes", ExactGrantPage.MaximumStoredRecordBytes);
        command.Parameters.AddWithValue("$after", after?.ToString("D") ?? string.Empty);
        command.Parameters.AddWithValue("$exact", exact is { } id ? Id(id) : DBNull.Value);
        command.Parameters.AddWithValue("$limit", exact is null ? ExactGrantPage.MaximumScannedRows : 2);
        return command;
    }

    private static ExactGrantInspection? ReadExactGrant(SqliteConnection connection, HostId<ApprovalIdentity> id, string identity)
    {
        using var command = ExactGrantCommand(connection, null, id);
        using var rows = command.ExecuteReader();
        if (!rows.Read()) { return null; }
        var record = DecodeExactGrant(connection, rows, identity);
        if (rows.Read()) { throw new InvalidDataException("An exact grant ID occurs in multiple partitions."); }
        return record;
    }

    private static ExactGrantInspection DecodeExactGrant(SqliteConnection connection, SqliteDataReader rows, string identity)
    {
        if (rows.IsDBNull(2) || rows.GetInt64(6) != 0) { throw new InvalidDataException("An exact grant exceeds the metadata limit or has duplicate identity."); }
        var json = rows.GetString(2);
        var grant = HostInteractionCodec.Decode<OperationGrant>(json);
        grant.Validate();
        if (!Same(Id(grant.Id), rows.GetString(0)) || grant.Revision.Value != rows.GetInt64(1)
            || IsRetained(grant.Scope) != (rows.GetInt64(3) == 1)
            || !IsRetained(grant.Scope)
                && (rows.IsDBNull(4) || !Same(Id(grant.ApprovedProposal.Request.SessionId), rows.GetString(4))))
        {
            throw new InvalidDataException("The exact grant's authoritative identity, scope or revision is invalid.");
        }
        ValidateExactGrantAudit(connection, rows.GetInt64(5), Change("grant", Id(grant.Id), grant.Revision.Value, json));
        var origin = ReadExactGrantOrigin(connection, grant.ApprovedProposal.Request.SessionId);
        if (origin is null && !IsRetained(grant.Scope)
            || origin is not null && (origin.Authority.Generation.Value <= 0 || origin.State is < 0 or > 2))
        {
            throw new InvalidDataException("The exact grant's originating session metadata is invalid.");
        }
        return new(identity, grant, origin?.Authority, origin?.State == 2);
    }

    private static SessionRow? ReadExactGrantOrigin(SqliteConnection connection, HostId<SessionIdentity> id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id,generation,state,audit_sequence FROM work_sessions WHERE session_id=$id;";
        command.Parameters.AddWithValue("$id", Id(id));
        using var row = command.ExecuteReader();
        if (!row.Read()) { return null; }
        var session = DecodeSession(row);
        ValidateExactGrantAudit(connection, row.GetInt64(3), SessionChange(session.Authority, checked((int)session.State)));
        return session;
    }

    private static void ValidateExactGrantAudit(SqliteConnection connection, long sequence, AuthorityChange change)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT correlation_id,previous_hash,hash,
                CASE WHEN length(CAST(envelope AS BLOB))<=131072 THEN envelope ELSE NULL END
            FROM security_audit_events WHERE sequence=$sequence;
            """;
        command.Parameters.AddWithValue("$sequence", sequence);
        using var row = command.ExecuteReader();
        if (!row.Read() || row.IsDBNull(3))
        {
            throw new InvalidDataException("Exact-grant committed audit metadata is missing or oversized.");
        }
        var audit = DecodeAuthorityAudit(sequence, row.GetString(0), row.GetString(1), row.GetString(2), row.GetString(3));
        if (!audit.Changes.Contains(change))
        {
            throw new InvalidDataException("Exact-grant metadata is not bound to its authoritative typed audit.");
        }
    }
}