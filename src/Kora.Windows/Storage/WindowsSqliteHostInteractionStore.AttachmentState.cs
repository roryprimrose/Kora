using System.Globalization;

using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    private const int AttachmentStateVersion = 31;

    // Current disclosure, replacement and removal permission for one session's attachment slot.
    // Historical audit outcomes never decide this state; audit only binds each committed state for
    // integrity and rollback detection.
    private enum AttachmentPhase { Published, Removed, ReplacementRequested, CopyUnverified }

    private sealed record AttachmentState(HostId<SessionIdentity> Session, long Revision, AttachmentPhase Phase,
        long StorageRevision, HostId<TaskIdentity>? Task = null)
    {
        internal bool Held => Phase is AttachmentPhase.ReplacementRequested or AttachmentPhase.CopyUnverified;

        internal AuthorityChange Binding() =>
            Change("session-file-operation", Id(Session), Revision, HostInteractionCodec.Encode(this));

        internal AttachmentState Next(AttachmentPhase phase, long storageRevision, HostId<TaskIdentity>? task = null) =>
            new(Session, checked(Revision + 1), phase, storageRevision, task);
    }

    private void MigrateAttachmentStates(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateAuthority(connection);
        token.ThrowIfCancellationRequested();
        Execute(connection, transaction, HostInteractionSchema.AttachmentStateTable);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT session_id FROM session_file ORDER BY session_id;";
        var sessions = new List<HostId<SessionIdentity>>();
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read()) { sessions.Add(new(ParseId(rows.GetString(0)))); }
        }
        foreach (var session in sessions)
        {
            token.ThrowIfCancellationRequested();
            // Schema 30 is still current here, so the row decoder classifies from the row and its own
            // writer task only. The seed is unaudited. Its revision only orders it after any existing
            // binding so a restored older bound state is still detected; it never chooses the phase.
            var descriptor = ReadAttachmentDescriptor(connection, session)
                ?? throw new InvalidDataException("The attachment slot changed during migration.");
            var seeded = descriptor.State with { Revision = checked(LatestBoundStateRevision(connection, session) + 1) };
            WriteAttachmentState(connection, transaction, before: null, seeded, sequence: null);
        }
        // Released writers never bound this state. A binding newer than a slot's own commit is a typed hold an
        // unaudited seed must not erase, so the upgrade is refused and the store is left unchanged.
        ValidateAttachmentStates(connection);
        checkpoint?.BeforeCommit(connection, transaction);
    }

    private static bool UsesAttachmentState(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) >= AttachmentStateVersion;
    }

    // Decides current publication from operational facts only: the typed state (schema 31+) or, before it
    // exists, the row's body presence and its own writer task. Neither path reads audit outcomes or body bytes.
    private static AttachmentState ResolveAttachmentState(SqliteConnection connection, HostId<SessionIdentity> session,
        long revision, AttachmentData data, HostTaskRecord? ownTask)
    {
        var state = UsesAttachmentState(connection)
            ? ReadAttachmentState(connection, session)
                ?? throw new InvalidDataException("The attachment publication state is missing.")
            : LegacyAttachmentState(session, revision, data, ownTask);
        var valid = state.Session == session && state.StorageRevision == revision && state.Revision > 0 && state.Phase switch
        {
            AttachmentPhase.Removed => data.Metadata is null && state.Task is null,
            AttachmentPhase.Published => data.Metadata is not null && state.Task is null
                && ownTask?.State == HostTaskState.Succeeded,
            AttachmentPhase.CopyUnverified => data.Metadata is not null && state.Task == data.Request.TaskId
                && ownTask?.State is HostTaskState.IntentRecorded or HostTaskState.Interrupted,
            AttachmentPhase.ReplacementRequested => data.Metadata is not null && ownTask?.State == HostTaskState.Succeeded
                && state.Task is { } task && task != data.Request.TaskId && ValidReplacementTask(connection, session, task),
            _ => false,
        };
        if (!valid)
        {
            throw new InvalidDataException("The attachment publication state conflicts with its exact copy or writer task.");
        }
        return state;
    }

    // Pre-31 rows have no typed state. A body whose own writer task succeeded was committed with a confirmed
    // copy; a body whose own writer is unfinished is a committed swap awaiting certification.
    private static AttachmentState LegacyAttachmentState(HostId<SessionIdentity> session, long revision,
        AttachmentData data, HostTaskRecord? ownTask) =>
        data.Metadata is null ? new(session, 1, AttachmentPhase.Removed, revision)
        : ownTask?.State == HostTaskState.Succeeded ? new(session, 1, AttachmentPhase.Published, revision)
        : ownTask is { State: HostTaskState.IntentRecorded or HostTaskState.Interrupted }
            ? new(session, 1, AttachmentPhase.CopyUnverified, revision, ownTask.Request.TaskId)
        : throw new InvalidDataException("The retained attachment lost its own committed writer task.");

    private static bool ValidReplacementTask(SqliteConnection connection, HostId<SessionIdentity> session,
        HostId<TaskIdentity> id)
    {
        var task = ReadTask(connection, id);
        if (task is null || task.Request.SessionId != session || task.Request.Origin != RequestOrigin.LocalUi
            || task.Request.InvocationId is not null || task.State == HostTaskState.Succeeded)
        {
            return false;
        }
        _ = WindowsSqliteHostTaskStore.ValidateTaskLedger(connection, task);
        return true;
    }

    private static AttachmentState? ReadAttachmentState(SqliteConnection connection, HostId<SessionIdentity> session) =>
        ReadAttachmentStateRow(connection, session)?.State;

    private static (AttachmentState State, long? AuditSequence)? ReadAttachmentStateRow(SqliteConnection connection,
        HostId<SessionIdentity> session)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT revision,phase,storage_revision,task_id,digest,audit_sequence
            FROM session_file_state WHERE session_id=$id;
            """;
        command.Parameters.AddWithValue("$id", Id(session));
        using var row = command.ExecuteReader();
        if (!row.Read()) { return null; }
        if (row.GetFieldType(0) != typeof(long) || row.GetFieldType(1) != typeof(long) || row.GetFieldType(2) != typeof(long)
            || !row.IsDBNull(5) && row.GetFieldType(5) != typeof(long))
        {
            throw new InvalidDataException("The attachment publication state has an invalid SQLite type.");
        }
        var phase = (AttachmentPhase)row.GetInt32(1);
        if (!Enum.IsDefined(phase)) { throw new InvalidDataException("The attachment publication phase is unknown."); }
        var state = new AttachmentState(session, row.GetInt64(0), phase, row.GetInt64(2),
            row.IsDBNull(3) ? null : new HostId<TaskIdentity>(ParseId(row.GetString(3))));
        if (!Same(state.Binding().Digest, row.GetString(4)))
        {
            throw new InvalidDataException("The stored attachment publication state has changed.");
        }
        return (state, row.IsDBNull(5) ? null : row.GetInt64(5));
    }

    private static void WriteAttachmentState(SqliteConnection connection, SqliteTransaction transaction,
        AttachmentState? before, AttachmentState next, long? sequence)
    {
        var parameters = new (string, object)[]
        {
            ("$session", Id(next.Session)), ("$revision", next.Revision), ("$phase", (int)next.Phase),
            ("$storage", next.StorageRevision), ("$task", next.Task is { } task ? Id(task) : DBNull.Value),
            ("$digest", next.Binding().Digest), ("$audit", sequence is { } audit ? audit : DBNull.Value),
            ("$previous", before?.Binding().Digest ?? string.Empty),
        };
        var count = before is null
            ? Execute(connection, transaction, """
                INSERT INTO session_file_state(session_id,revision,phase,storage_revision,task_id,digest,audit_sequence)
                VALUES($session,$revision,$phase,$storage,$task,$digest,$audit);
                """, parameters)
            : Execute(connection, transaction, """
                UPDATE session_file_state SET revision=$revision,phase=$phase,storage_revision=$storage,task_id=$task,
                    digest=$digest,audit_sequence=$audit
                WHERE session_id=$session AND digest=$previous;
                """, parameters);
        if (count != 1 || before is not null && (before.Session != next.Session || next.Revision != before.Revision + 1))
        {
            throw new InvalidDataException("The attachment no longer owns its exact publication state.");
        }
    }

    // A state transition binds to its audit commit so a restored older state is detected. The audit is
    // read only to check that binding, never to decide which state or permission applies. An unaudited
    // migration seed must be newer than every binding for its slot, must not be a hold and must not
    // follow a binding newer than the slot's own commit. Its phase is then fixed by the exact copy and
    // its own writer task, so an unaudited row carries no authority of its own.
    private static void ValidateAttachmentStates(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT 1 FROM session_file f LEFT JOIN session_file_state s ON s.session_id=f.session_id
            WHERE s.session_id IS NULL
            UNION ALL
            SELECT 1 FROM session_file_state s LEFT JOIN session_file f ON f.session_id=s.session_id
            WHERE f.session_id IS NULL LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        {
            throw new InvalidDataException("An attachment slot and its publication state do not match.");
        }
        command.CommandText = $"""
            WITH bound AS ({BoundStateQuery}),
            latest AS (SELECT id,MAX(sequence) AS sequence,MAX(revision) AS revision FROM bound GROUP BY id)
            SELECT 1 FROM latest LEFT JOIN session_file_state s ON s.session_id=latest.id
                LEFT JOIN session_file f ON f.session_id=latest.id
            WHERE s.session_id IS NULL
                OR s.audit_sequence IS NOT NULL AND s.audit_sequence<>latest.sequence
                OR s.audit_sequence IS NULL AND (latest.revision>=s.revision OR latest.sequence>f.audit_sequence)
            UNION ALL
            SELECT 1 FROM session_file_state s LEFT JOIN latest ON latest.id=s.session_id
            WHERE s.audit_sequence IS NOT NULL AND latest.id IS NULL
            UNION ALL
            SELECT 1 FROM session_file_state WHERE audit_sequence IS NULL AND phase=$held LIMIT 1;
            """;
        command.Parameters.AddWithValue("$held", (int)AttachmentPhase.ReplacementRequested);
        if (command.ExecuteScalar() is not null)
        {
            throw new InvalidDataException("The latest committed attachment publication state is missing or stale.");
        }
        command.CommandText = "SELECT session_id FROM session_file_state WHERE audit_sequence IS NOT NULL ORDER BY session_id;";
        var bound = new List<HostId<SessionIdentity>>();
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read()) { bound.Add(new(ParseId(rows.GetString(0)))); }
        }
        foreach (var session in bound)
        {
            var (state, sequence) = ReadAttachmentStateRow(connection, session)!.Value;
            ValidateAttachmentRowAuthority(connection, sequence!.Value, state.Binding());
        }
    }

    private const string BoundStateQuery = """
        SELECT json_extract(c.value,'$.Id') AS id,a.sequence AS sequence,json_extract(c.value,'$.Revision') AS revision
        FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
        WHERE json_extract(c.value,'$.Kind')='session-file-operation'
        """;

    private static long LatestBoundStateRevision(SqliteConnection connection, HostId<SessionIdentity> session)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COALESCE(MAX(revision),0) FROM ({BoundStateQuery}) WHERE id=$id;";
        command.Parameters.AddWithValue("$id", Id(session));
        return command.ExecuteScalar() is long revision
            ? revision
            : throw new InvalidDataException("An attachment publication binding has an invalid revision.");
    }

    // Checks one session's state against its audit bindings for integrity only.
    private static void ValidateAttachmentStateBinding(SqliteConnection connection, HostId<SessionIdentity> session)
    {
        var (state, sequence) = ReadAttachmentStateRow(connection, session)
            ?? throw new InvalidDataException("The attachment publication state is missing.");
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT MAX(sequence),MAX(revision),(SELECT audit_sequence FROM session_file WHERE session_id=$id)
            FROM ({BoundStateQuery}) WHERE id=$id;
            """;
        command.Parameters.AddWithValue("$id", Id(session));
        using var row = command.ExecuteReader();
        _ = row.Read();
        long? latest = row.IsDBNull(0) ? null : row.GetInt64(0);
        long? revision = row.IsDBNull(1) ? null : row.GetInt64(1);
        var committed = row.IsDBNull(2)
            ? throw new InvalidDataException("The attachment publication state lost its exact slot.")
            : row.GetInt64(2);
        // A linked state must be the latest binding. An unlinked upgrade state must be newer than every binding,
        // must not be a hold, and must not follow a binding newer than its slot's own commit.
        var stale = sequence is { } bound
            ? latest != bound
            : state.Phase == AttachmentPhase.ReplacementRequested
                || revision is { } newest && newest >= state.Revision
                || latest is { } last && last > committed;
        if (stale)
        {
            throw new InvalidDataException("The latest committed attachment publication state is missing or stale.");
        }
        if (sequence is { } exact) { ValidateAttachmentRowAuthority(connection, exact, state.Binding()); }
    }

    // Returns an unfinished replacement intent that removal may interrupt, or null when none is live.
    private static HostId<TaskIdentity>? ReplacementIntent(SqliteConnection connection, AttachmentState state)
    {
        if (!state.Held || state.Task is not { } id) { return null; }
        var task = ReadTask(connection, id)
            ?? throw new InvalidDataException("The held replacement capture task is missing.");
        if (task.State == HostTaskState.IntentRecorded && task.Revision.Value == 1) { return id; }
        if (task.IsTerminal && task.State != HostTaskState.Unknown) { return null; }
        throw new InvalidOperationException("Live or Unknown replacement work holds copy recovery.");
    }
}
