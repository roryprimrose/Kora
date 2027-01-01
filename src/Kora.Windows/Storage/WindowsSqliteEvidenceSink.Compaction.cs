using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteEvidenceSink
{
    internal bool TryCopyRetainedRows(WindowsSqliteEvidenceSink first, WindowsSqliteEvidenceSink second,
        DateTimeOffset cutoff)
    {
        using var lease = database.AcquireReadLease(CancellationToken.None);
        using var destination = OpenDatabase(created: false);
        try
        {
            using var transaction = destination.BeginTransaction();
            CopyRetainedRows(first, destination, transaction, cutoff);
            CopyRetainedRows(second, destination, transaction, cutoff);
            RestrictedSqliteDatabase.ResetProgressBudget(destination, CancellationToken.None);
            database.VerifyFiles();
            transaction.Commit();
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode == SQLitePCL.raw.SQLITE_FULL)
        {
            // Only the unregistered candidate can have committed or rolled back here.
            return false;
        }
        return true;
    }

    private static void CopyRetainedRows(WindowsSqliteEvidenceSink source, SqliteConnection destination,
        SqliteTransaction transaction, DateTimeOffset cutoff)
    {
        using var lease = source.AcquireReadLease(CancellationToken.None);
        using var connection = source.OpenReadOnly(CancellationToken.None);
        CopyTable("application_log_events");
        CopyTable("activity_spans");
        CopyTable("activity_links");
        CopyTable("security_audit_events", audit: true);

        void CopyTable(string table, bool audit = false)
        {
            using var select = connection.CreateCommand();
            select.CommandText = $"SELECT * FROM {table} WHERE due_utc>$cutoff ORDER BY rowid;";
            select.Parameters.AddWithValue("$cutoff", cutoff.UtcTicks);
            RestrictedSqliteDatabase.ResetProgressBudget(connection, CancellationToken.None);
            using var rows = select.ExecuteReader();
            using var insert = destination.CreateCommand();
            insert.Transaction = transaction;
            // The source schema is checked. Only the secondary audit's local sequence is reassigned.
            var start = audit ? 1 : 0;
            var columns = Enumerable.Range(start, rows.FieldCount - start).ToArray();
            var parameters = columns.Select(index => insert.Parameters.AddWithValue($"$p{index}", DBNull.Value)).ToArray();
            insert.CommandText = $"INSERT INTO {table}({string.Join(',', columns.Select(rows.GetName))})"
                + $" VALUES({string.Join(',', parameters.Select(parameter => parameter.ParameterName))});";
            while (ReadValidationRow(rows, connection, source.timeProvider, CancellationToken.None))
            {
                for (var index = 0; index < columns.Length; index++)
                {
                    parameters[index].Value = rows.GetValue(columns[index]);
                }
                RestrictedSqliteDatabase.ResetProgressBudget(destination, CancellationToken.None);
                insert.ExecuteNonQuery();
            }
        }
    }
}
