using Kora.Core.Hosting;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    private void MigrateCurrentAuthority(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateAuthority(connection);
        Execute(connection, transaction, string.Join(';', HostInteractionSchema.CurrentAuthorityTables));
        Execute(connection, transaction, """
            INSERT INTO session_metadata_source(session_id,revision,source)
            SELECT session_id,revision,0 FROM session_metadata;
            """);

        // Every supported profile writer since v9 first committed its own UI/voice root intent.
        // No dispatch. Only publication could complete that root successfully. A failed control
        // can be Denied; startup recovers an unfinished intent as Interrupted, never as success.
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            WITH candidates AS (
                SELECT t.session_id,
                    MAX(CASE WHEN t.state IN ($intent,$denied,$interrupted) THEN 1 ELSE 0 END) AS uncertain,
                    SUM(CASE WHEN t.state=$success AND r.run_id IS NOT NULL THEN 1 ELSE 0 END) AS completed
                FROM host_tasks t
                LEFT JOIN host_task_runs r USING(task_id)
                LEFT JOIN session_queue q USING(task_id)
                LEFT JOIN host_task_waits w USING(task_id)
                LEFT JOIN conversation_messages m ON m.request_id=t.request_id AND m.session_id=t.session_id
                    AND json_extract(m.payload,'$.Request.TaskId.Value')=t.task_id
                WHERE t.origin IN ($ui,$voice) AND t.invocation_id IS NULL AND t.revision<=2
                    AND q.task_id IS NULL AND w.task_id IS NULL AND m.request_id IS NULL
                GROUP BY t.session_id
            )
            SELECT s.session_id,COALESCE(p.revision,0),COALESCE(c.uncertain,0),COALESCE(c.completed,0)
            FROM work_sessions s LEFT JOIN session_provider_profile p USING(session_id)
                LEFT JOIN candidates c USING(session_id)
            WHERE s.state<>2;
            """;
        command.Parameters.AddWithValue("$ui", (int)RequestOrigin.LocalUi);
        command.Parameters.AddWithValue("$voice", (int)RequestOrigin.ActivatedVoice);
        command.Parameters.AddWithValue("$intent", (int)HostTaskState.IntentRecorded);
        command.Parameters.AddWithValue("$denied", (int)HostTaskState.Denied);
        command.Parameters.AddWithValue("$interrupted", (int)HostTaskState.Interrupted);
        command.Parameters.AddWithValue("$success", (int)HostTaskState.Succeeded);
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                token.ThrowIfCancellationRequested();
                var revision = rows.GetInt64(1);
                var uncertain = rows.GetInt64(2);
                // A count can disprove coverage, never prove that a particular operation completed.
                if (revision - uncertain > rows.GetInt64(3))
                { throw new InvalidDataException("The saved model revision lacks its operational task coverage."); }
                SeedProviderState(connection, transaction, new(ParseId(rows.GetString(0))), revision,
                    uncertain == 1 ? ProviderPhase.LegacyUncertain : ProviderPhase.Ready);
            }
        }
        checkpoint?.BeforeCommit(connection, transaction);
        ValidateCurrentAuthority(connection);
        token.ThrowIfCancellationRequested();
    }

    private static void ValidateCurrentAuthority(SqliteConnection connection)
    {
        ValidateOriginalControls(connection);
        ValidateSessionSources(connection);
        ValidateProviderStates(connection);
    }

    private static void RemoveCurrentAuthority(SqliteConnection connection, SqliteTransaction transaction,
        HostId<SessionIdentity> session) =>
        Execute(connection, transaction, """
            DELETE FROM task_original_control WHERE task_id IN (SELECT task_id FROM host_tasks WHERE session_id=$id);
            DELETE FROM session_metadata_source WHERE session_id=$id;
            DELETE FROM host_control_sessions WHERE session_id=$id;
            DELETE FROM session_provider_state WHERE session_id=$id;
            """, ("$id", Id(session)));
}
