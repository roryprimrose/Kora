using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteEvidenceSink
{
    private static void ValidatePinnedRows(SqliteConnection admitted, TimeProvider? clock, CancellationToken token)
    {
        // Only for a sealed segment: the owner holds write-denying pins on both files and the
        // read lease until every worker has joined. Each worker owns a query-only connection.
        var connectionString = admitted.ConnectionString;
        var workers = Math.Min(Environment.ProcessorCount, 8);
        var logs = Bounds("application_log_events");
        var audits = Bounds("security_audit_events");
        try
        {
            Parallel.For(0, workers, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = workers }, index =>
            {
                using var connection = new SqliteConnection(connectionString);
                connection.Open();
                using var settings = connection.CreateCommand();
                settings.CommandText = "PRAGMA query_only=ON; PRAGMA temp_store=MEMORY;";
                settings.ExecuteNonQuery();
                Check("application_log_events", logs);
                Check("security_audit_events", audits);

                // Give a span and all of its links the same interval, including orphan links
                // and malformed IDs outside the normal lowercase GUID range at either end.
                var lower = (16 * index / workers).ToString("x", CultureInfo.InvariantCulture);
                var upper = (16 * (index + 1) / workers).ToString("x", CultureInfo.InvariantCulture);
                var range = workers == 1 ? string.Empty
                    : index == 0 ? $"WHERE evidence_id < '{upper}'"
                    : index == workers - 1 ? $"WHERE evidence_id >= '{lower}'"
                    : $"WHERE evidence_id >= '{lower}' AND evidence_id < '{upper}'";
                ValidateRows(connection, "activity_spans", null, false, clock, token, range);

                void Check(string table, (long First, long Last) bounds)
                {
                    var length = (Int128)bounds.Last - bounds.First + 1;
                    var first = bounds.First + length * index / workers;
                    var last = bounds.First + length * (index + 1) / workers - 1;
                    if (first > last) { return; }
                    ValidateRows(connection, table, null, false, clock, token,
                        FormattableString.Invariant($"WHERE rowid BETWEEN {first} AND {last}"));
                }
            });
        }
        catch (AggregateException exception)
        {
            token.ThrowIfCancellationRequested();
            ExceptionDispatchInfo.Throw(exception.InnerExceptions[0]);
        }

        (long First, long Last) Bounds(string table)
        {
            RestrictedSqliteDatabase.ResetProgressBudget(admitted, clock, token);
            using var command = admitted.CreateCommand();
            command.CommandText = $"SELECT (SELECT min(rowid) FROM {table}), (SELECT max(rowid) FROM {table});";
            using var row = command.ExecuteReader();
            if (!row.Read()) { throw new InvalidDataException("Missing evidence table bounds."); }
            return row.IsDBNull(0) ? (0, -1) : (row.GetInt64(0), row.GetInt64(1));
        }
    }

    internal (long AuditCount, long Pages) ReadSegmentState(CancellationToken token) =>
        ReadSegmentState(initialAdmission: false, token);

    internal (long AuditCount, long Pages) ReadSegmentState(bool initialAdmission, CancellationToken token) =>
        ReadSegmentState(initialAdmission, visitEvidenceIds: null, token);

    internal (long AuditCount, long Pages) ReadSegmentState(bool initialAdmission,
        Action<Guid>? visitEvidenceIds, CancellationToken token)
    {
        using var lease = database.AcquireReadLease(token);
        using var connection = OpenReadOnly(initialAdmission, token);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM security_audit_events;";
        var audits = (long)command.ExecuteScalar()!;
        command.CommandText = "PRAGMA page_count;";
        var pages = (long)command.ExecuteScalar()!;
        if (visitEvidenceIds is not null)
        {
            VisitEvidenceIds(connection, visitEvidenceIds, initialAdmission, token);
            database.VerifyFiles();
        }
        return (audits, pages);
    }

    internal byte[] SegmentDigest(CancellationToken token = default) => database.ComputeDatabaseDigest(token);
    internal void ReleaseParsedHistory() => validationCache = new();
    internal bool HasReadProof(string digest) => string.Equals(digest, validatedReadSeal, StringComparison.Ordinal);
    internal void ForgetReadProof() => validatedReadSeal = null;

    internal bool ContainsEvidence(Guid id, CancellationToken token) =>
        ContainsEvidence(id, initialAdmission: false, token);

    internal bool ContainsEvidence(Guid id, bool initialAdmission, CancellationToken token)
    {
        using var lease = database.AcquireReadLease(token);
        using var connection = OpenReadOnly(initialAdmission, token);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS(SELECT 1 FROM application_log_events WHERE evidence_id=$id)
                OR EXISTS(SELECT 1 FROM security_audit_events WHERE evidence_id=$id)
                OR EXISTS(SELECT 1 FROM activity_spans WHERE evidence_id=$id);
            """;
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        return (long)command.ExecuteScalar()! != 0;
    }

    internal void VisitAdmissionEvidenceIds(Action<Guid> visit, CancellationToken token)
    {
        using var lease = database.AcquireReadLease(token);
        using var connection = OpenReadOnly(initialAdmission: true, token);
        VisitEvidenceIds(connection, visit, initialAdmission: true, token);
        database.VerifyFiles();
    }

    private void VisitEvidenceIds(SqliteConnection connection, Action<Guid> visit, bool initialAdmission,
        CancellationToken token)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT evidence_id,count(*) FROM (
                SELECT evidence_id FROM application_log_events
                UNION ALL SELECT evidence_id FROM security_audit_events
                UNION ALL SELECT evidence_id FROM activity_spans)
            GROUP BY evidence_id;
            """;
        RestrictedSqliteDatabase.ResetProgressBudget(connection,
            initialAdmission ? InitialIntegrityTimeout : RestrictedSqliteDatabase.DefaultProgressTimeout,
            timeProvider, token);
        using var rows = command.ExecuteReader();
        while (ReadValidationRow(rows, connection, timeProvider, token))
        {
            token.ThrowIfCancellationRequested();
            if (rows.GetInt64(1) != 1) { throw new InvalidDataException("An evidence identity is ambiguous across record types."); }
            visit(Guid.ParseExact(rows.GetString(0), "D"));
        }
    }

    internal void RequireSegmentDigest(string expected, CancellationToken token = default)
    {
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), SegmentDigest(token)))
        {
            throw new InvalidDataException("The sealed evidence segment no longer matches its admitted digest.");
        }
    }
}
