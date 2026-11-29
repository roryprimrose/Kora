using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    private void MigrateObservations(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        RequireValidatedAuthority(connection);
        token.ThrowIfCancellationRequested();
        Execute(connection, transaction, "ALTER TABLE host_observations RENAME TO legacy_host_observations;");
        Execute(connection, transaction, HostInteractionSchema.ObservationTable);
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT * FROM legacy_host_observations;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                token.ThrowIfCancellationRequested();
                var observation = DecodeObservation(reader);
                // Keep the original payload bytes: the existing audit binds their digest, not a reserialization.
                Execute(connection, transaction, """
                    INSERT INTO host_observations(request_id,session_id,run_id,revision,generation,payload,audit_sequence,invocation_id)
                    VALUES($id,$session,$run,$revision,$generation,$payload,$audit,$invocation);
                    """, ("$id", reader.GetString(0)), ("$session", reader.GetString(1)), ("$run", reader.GetString(2)),
                    ("$revision", reader.GetInt64(3)), ("$generation", reader.GetInt64(4)),
                    ("$payload", reader.GetString(5)), ("$audit", reader.GetInt64(6)),
                    ("$invocation", ObservationInvocation(observation.Request)));
            }
        }
        Execute(connection, transaction, "DROP TABLE legacy_host_observations;");
        RequireValidatedAuthority(connection);
        checkpoint?.BeforeCommit(connection, transaction);
    }
}
