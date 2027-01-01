using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Hosting;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    private const string OriginalControlKind = "original-control";

    private enum OriginalControlSource
    {
        LocalContext = 1,
        BundledControl = 2,
    }

    // The typed row is the only current admission. Its digest binds the exact revision-2 dispatch, session
    // generation, source and host run, so the row is verified without reading audit history.
    private sealed record OriginalControlBinding(HostTaskRecord Dispatch, HostRevision Generation,
        OriginalControlSource Source, Guid RunId)
    {
        internal AuthorityChange Change() =>
            WindowsSqliteHostInteractionStore.Change(OriginalControlKind, Id(Dispatch.Request.TaskId), Dispatch.Revision.Value,
                HostInteractionCodec.Encode(this));
    }

    private ValueTask<HostTaskRecord> AdmitOriginalControlDispatchAsync(HostRequest request, HostRevision generation,
        Func<bool> eligible, string action, OriginalControlSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(eligible);
        if (request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || request.InvocationId is not null)
        {
            throw new InvalidOperationException("Original control dispatch requires original local input.");
        }
        return RunHostMutationAsync(request, action, (connection, transaction, intent, audit) =>
        {
            var session = RequireSession(connection, request.SessionId).Authority;
            if (!session.IsActive || session.Generation != generation
                || intent.Request != request || intent.State != HostTaskState.IntentRecorded || intent.Revision.Value != 1
                || ReadRun(connection, request.TaskId) != runId || ReadWait(connection, request.TaskId) is not null
                || ReadOriginalControl(connection, intent) is not null
                || ObserveConversationTask(connection, intent, session) is not null)
            {
                throw new InvalidOperationException("The exact original " + SourceName(source) + " intent or active generation changed.");
            }
            var dispatched = intent.Next(HostTaskState.DispatchRecorded);
            var binding = new OriginalControlBinding(dispatched, generation, source, runId).Change();
            // The audit is the mandatory historical record of this commit, never an input to later admission.
            var sequence = AppendAudit(connection, transaction, intent, session, audit,
                changes: [TaskChange(dispatched), binding]);
            WindowsSqliteHostTaskStore.WriteTask(connection, transaction, dispatched);
            if (Execute(connection, transaction, """
                INSERT INTO task_original_control(task_id,generation,source,run_id,audit_sequence,digest)
                SELECT $task,$generation,$source,$run,$sequence,$digest
                WHERE NOT EXISTS (SELECT 1 FROM task_original_control WHERE task_id=$task);
                """, ("$task", Id(request.TaskId)), ("$generation", generation.Value), ("$source", (long)source),
                ("$run", runId.ToString("D")), ("$sequence", sequence), ("$digest", binding.Digest)) != 1)
            {
                throw new InvalidOperationException("The original " + SourceName(source) + " intent was already admitted.");
            }
            return dispatched;
        }, token, eligible);
    }

    private HostTaskObservation? ObserveOriginalControlTask(SqliteConnection connection,
        HostTaskRecord task, WorkSessionAuthorization session)
    {
        var admitted = ReadOriginalControl(connection, task);
        return admitted is null ? null : new(task, admitted.Binding.Generation, SourceName(admitted.Binding.Source),
            admitted.Binding.RunId == runId && admitted.Binding.Generation == session.Generation, null);
    }

    private OriginalControlRow? ReadOriginalControl(SqliteConnection connection, HostTaskRecord task)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT generation,source,run_id,audit_sequence,digest FROM task_original_control WHERE task_id=$task;
            """;
        command.Parameters.AddWithValue("$task", Id(task.Request.TaskId));
        // Operational point lookup; instrumentation observes every no-wait task read, including revision 1.
        checkpoint?.BeforeDispatchAdmissionRead(command);
        using var reader = command.ExecuteReader();
        return reader.Read() ? DecodeOriginalControl(task, reader) : null;
    }

    private static OriginalControlRow DecodeOriginalControl(HostTaskRecord task, SqliteDataReader row)
    {
        var generation = row.GetInt64(0);
        var source = (OriginalControlSource)row.GetInt64(1);
        if (generation <= 0 || !Enum.IsDefined(source)
            || !Guid.TryParseExact(row.GetString(2), "D", out var run) || run == Guid.Empty || row.GetInt64(3) <= 0
            || task.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || task.Request.InvocationId is not null || task.Revision.Value < 2 || task.State == HostTaskState.IntentRecorded)
        { throw new InvalidDataException("Original control admission does not bind the exact durable dispatch."); }
        var binding = new OriginalControlBinding(new(task.Request, new(2), HostTaskState.DispatchRecorded),
            new(generation), source, run);
        var change = binding.Change();
        if (!Same(change.Digest, row.GetString(4)))
        { throw new InvalidDataException("The stored original control admission has changed."); }
        return new(binding, change, row.GetInt64(3));
    }

    private sealed record OriginalControlRow(OriginalControlBinding Binding, AuthorityChange Change, long AuditSequence);

    private static void ValidateOriginalControls(SqliteConnection connection)
    {
        var retainedAfter = ReadAuditAnchor(connection).Sequence;
        var rows = new Dictionary<string, OriginalControlRow>(StringComparer.Ordinal);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT c.generation,c.source,c.run_id,c.audit_sequence,c.digest,c.task_id,s.generation,s.state,r.run_id,
                    w.task_id IS NULL AND q.task_id IS NULL AND m.request_id IS NULL AND e.state=$dispatch
                FROM task_original_control c LEFT JOIN host_tasks t USING(task_id)
                    LEFT JOIN host_task_events e ON e.task_id=c.task_id AND e.revision=2
                    LEFT JOIN work_sessions s ON s.session_id=t.session_id
                    LEFT JOIN host_task_runs r ON r.task_id=c.task_id
                    LEFT JOIN host_task_waits w ON w.task_id=c.task_id
                    LEFT JOIN session_queue q ON q.task_id=c.task_id
                    LEFT JOIN conversation_messages m ON m.request_id=t.request_id AND m.session_id=t.session_id;
                """;
            command.Parameters.AddWithValue("$dispatch", (long)HostTaskState.DispatchRecorded);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var task = ReadTask(connection, new(ParseId(reader.GetString(5))));
                if (task is null || reader.IsDBNull(6) || reader.GetInt64(7) == 2)
                { throw new InvalidDataException("Original control admission has no owning task or session."); }
                var row = DecodeOriginalControl(task, reader);
                if (row.Binding.Generation.Value > reader.GetInt64(6)
                    || reader.IsDBNull(8) || !Same(reader.GetString(8), row.Binding.RunId.ToString("D"))
                    || reader.IsDBNull(9) || reader.GetInt64(9) != 1)
                { throw new InvalidDataException("Original control admission conflicts with its task run, generation or route."); }
                // Integrity only: a retained commit must still contain this exact admission. A lawfully pruned
                // prefix leaves the typed row self-verifying through its digest.
                if (row.AuditSequence > retainedAfter)
                {
                    var audit = ValidateRowAuthority(connection, row.AuditSequence, row.Change);
                    if (audit.Request != task.Request || audit.IntentRevision.Value != 1
                        || audit.SessionGeneration != row.Binding.Generation
                        || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded
                        || !Same(audit.Audit.ActionId, AdmissionAction(row.Binding.Source))
                        || !audit.Changes.Contains(TaskChange(row.Binding.Dispatch)))
                    { throw new InvalidDataException("Original control admission differs from its retained commit."); }
                }
                rows.Add(Id(task.Request.TaskId), row);
            }
        }
        using var retained = connection.CreateCommand();
        retained.CommandText = """
            SELECT a.sequence,json_extract(c.value,'$.Id'),json_extract(c.value,'$.Digest'),s.state
            FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                LEFT JOIN work_sessions s ON s.session_id=json_extract(a.envelope,'$.Request.SessionId.Value')
            WHERE json_extract(c.value,'$.Kind')=$kind;
            """;
        retained.Parameters.AddWithValue("$kind", OriginalControlKind);
        using var changes = retained.ExecuteReader();
        while (changes.Read())
        {
            if (changes.IsDBNull(1) || changes.IsDBNull(2))
            { throw new InvalidDataException("A retained original control admission is malformed."); }
            if (rows.TryGetValue(changes.GetString(1), out var row))
            {
                if (row.AuditSequence != changes.GetInt64(0) || !Same(row.Change.Digest, changes.GetString(2)))
                { throw new InvalidDataException("An original control admission was duplicated or rolled back."); }
            }
            // Only a removed chat lawfully drops the typed admission while its commit is retained.
            else if (changes.IsDBNull(3) || changes.GetInt64(3) != 2)
            { throw new InvalidDataException("A retained original control admission lost its current state."); }
        }
    }

    private static string AdmissionAction(OriginalControlSource source) => source switch
    {
        OriginalControlSource.LocalContext => LocalContextAdmissionAction,
        OriginalControlSource.BundledControl => BundledControlAdmissionAction,
        _ => throw new InvalidDataException("Original control admission is malformed."),
    };

    private static string SourceName(OriginalControlSource source) => source switch
    {
        OriginalControlSource.LocalContext => LocalContextSource,
        OriginalControlSource.BundledControl => BundledControlSource,
        _ => throw new InvalidDataException("Original control admission is malformed."),
    };
}
