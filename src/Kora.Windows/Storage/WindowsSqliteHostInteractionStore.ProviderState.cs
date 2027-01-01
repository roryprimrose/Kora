using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    private enum ProviderPhase { Ready, Requested, Staged, LegacyUncertain }

    private sealed record ProviderState(HostId<SessionIdentity> Session, long Revision, ProviderPhase Phase,
        HostId<TaskIdentity>? Task = null, HostRevision? Generation = null, string? Staged = null)
    {
        internal AuthorityChange Binding() => Change("session-provider-operation", Id(Session),
            Phase is ProviderPhase.Requested or ProviderPhase.Staged ? checked(Revision + 1) : Math.Max(1, Revision),
            HostInteractionCodec.Encode(this));
    }

    private static void SeedProviderState(SqliteConnection connection, SqliteTransaction transaction,
        HostId<SessionIdentity> session, long revision, ProviderPhase phase)
    {
        var state = new ProviderState(session, revision, phase);
        Execute(connection, transaction, """
            INSERT INTO session_provider_state(session_id,revision,phase,digest) VALUES($session,$revision,$phase,$digest);
            """, ("$session", Id(session)), ("$revision", revision), ("$phase", (int)phase), ("$digest", state.Binding().Digest));
    }

    private static void AdvanceProviderState(SqliteConnection connection, SqliteTransaction transaction,
        ProviderState before, ProviderState next, long? sequence)
    {
        if (Execute(connection, transaction, """
            UPDATE session_provider_state SET revision=$revision,phase=$phase,task_id=$task,generation=$generation,
                staged=$staged,digest=$digest,audit_sequence=$audit
            WHERE session_id=$session AND revision=$expected AND phase=$prior AND digest=$previous;
            """, ("$session", Id(next.Session)), ("$revision", next.Revision), ("$phase", (int)next.Phase),
            ("$task", next.Task is { } task ? Id(task) : DBNull.Value),
            ("$generation", next.Generation is { } generation ? generation.Value : DBNull.Value),
            ("$staged", (object?)next.Staged ?? DBNull.Value), ("$digest", next.Binding().Digest),
            ("$audit", sequence is { } audit ? audit : DBNull.Value),
            ("$expected", before.Revision), ("$prior", (int)before.Phase), ("$previous", before.Binding().Digest)) != 1)
        { throw new InvalidDataException("The model change no longer owns its exact publication state."); }
    }

    private static ProviderState ReadProviderState(SqliteConnection connection, HostId<SessionIdentity> session,
        long revision, bool validateEvidence = false)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT revision,phase,task_id,generation,staged,digest,audit_sequence
            FROM session_provider_state WHERE session_id=$id;
            """;
        command.Parameters.AddWithValue("$id", Id(session));
        using var row = command.ExecuteReader();
        if (!row.Read() || row.GetInt64(0) != revision)
        { throw new InvalidDataException("The model publication state is missing or does not match the saved revision."); }
        var state = new ProviderState(session, revision, (ProviderPhase)row.GetInt32(1),
            row.IsDBNull(2) ? null : new HostId<TaskIdentity>(ParseId(row.GetString(2))),
            row.IsDBNull(3) ? null : new HostRevision(row.GetInt64(3)), row.IsDBNull(4) ? null : row.GetString(4));
        var binding = state.Binding();
        if (!Same(binding.Digest, row.GetString(5)))
        { throw new InvalidDataException("The stored model publication state has changed."); }
        if (validateEvidence && state.Task is { } taskId)
        {
            var task = ReadTask(connection, taskId);
            var evidence = ValidateRowAuthority(connection, row.GetInt64(6), binding);
            if (task is null || task.Request.SessionId != session || task.Request != evidence.Request
                || task.State is not (HostTaskState.IntentRecorded or HostTaskState.Interrupted or HostTaskState.Denied)
                || state.Generation != evidence.SessionGeneration || !Same(evidence.Audit.ActionId, ProviderProfileAction)
                || evidence.Audit.Outcome != SecurityAuditOutcome.Requested || ReadRun(connection, taskId) is null)
            { throw new InvalidDataException("The unfinished model change lost its exact control task or commitment."); }
            if (state.Staged is { } staged)
            {
                _ = SessionProviderProfileUpdate.Parse(staged);
                if (!evidence.Changes.Contains(ProviderProfileChange(session, evidence.SessionGeneration, revision + 1, staged)))
                { throw new InvalidDataException("The staged model choice differs from its requested commitment."); }
            }
        }
        return state;
    }

    private static bool ValidProviderRequestChanges(AuthorityAudit audit)
    {
        var id = Id(audit.Request.SessionId);
        return audit.Changes.All(change => Same(change.Id, id)) && audit.Changes is
            [] or [{ Kind: "session-provider-profile" or "session-provider-operation" }]
            or [{ Kind: "session-provider-profile" }, { Kind: "session-provider-operation" }];
    }

    private static void ValidateProviderStates(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT s.session_id,s.state,COALESCE(p.revision,0),c.phase,c.generation,s.generation
            FROM work_sessions s LEFT JOIN session_provider_profile p USING(session_id)
                LEFT JOIN session_provider_state c USING(session_id);
            """;
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                if ((rows.GetInt64(1) == 2) != rows.IsDBNull(3)
                    || !rows.IsDBNull(4) && rows.GetInt64(4) > rows.GetInt64(5))
                { throw new InvalidDataException("A model publication state conflicts with its owning session."); }
                if (!rows.IsDBNull(3))
                { _ = ReadProviderState(connection, new(ParseId(rows.GetString(0))), rows.GetInt64(2), validateEvidence: true); }
            }
        }
        // A new-format pending commitment cannot be removed or rolled back while its chat survives.
        // Publication supersedes it with the next committed profile. Legacy requests have no such marker.
        command.CommandText = """
            SELECT 1 FROM (
                SELECT json_extract(c.value,'$.Id') AS id,MAX(a.sequence) AS sequence
                FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                WHERE json_extract(c.value,'$.Kind')='session-provider-operation' GROUP BY 1
            ) latest JOIN work_sessions s ON s.session_id=latest.id
                LEFT JOIN session_provider_profile p ON p.session_id=latest.id
                LEFT JOIN session_provider_state o ON o.session_id=latest.id
            WHERE s.state<>2 AND COALESCE(p.audit_sequence,0)<latest.sequence
                AND o.audit_sequence IS NOT latest.sequence LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("The latest model publication commitment is missing."); }
    }
}
