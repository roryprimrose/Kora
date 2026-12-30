using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    // Bounds reuse of a byte-identical verified state before a full revalidation is forced anyway.
    internal static readonly TimeSpan AuthorityRevalidationInterval = TimeSpan.FromMinutes(10);
    private volatile AuthorityWatermark? authorityWatermark;
    private long authorityValidations;
    private long authorityReceiptReads;
    private long deferredIntegrityChecks;

    internal long AuthorityValidations => Interlocked.Read(ref authorityValidations);
    internal long AuthorityReceiptReads => Interlocked.Read(ref authorityReceiptReads);
    internal long DeferredIntegrityChecks => Interlocked.Read(ref deferredIntegrityChecks);

    private void RequireValidatedAuthority(SqliteConnection connection) =>
        RequireValidatedAuthority(connection, integrityDeferred: false, CancellationToken.None);

    private void RequireDeferredValidatedAuthority(SqliteConnection connection, CancellationToken cancellationToken) =>
        RequireValidatedAuthority(connection, integrityDeferred: true, cancellationToken);

    // Full authority validation is a deterministic function of the database and journal bytes. It is reused only
    // when this instance already fully validated byte-identical files with the same identity. The check holds a
    // SQLite read lock, so lock-respecting writers cannot commit between the receipts and validation, and a
    // watermark is recorded only when the receipts before and after validation agree. Raw same-user byte writers
    // remain the accepted storage residual. The watermark is process memory, never persisted or shared.
    // Every COMMIT attempt drops it first, so own writes are fully revalidated by the next open.
    // A deferred-integrity open has not run quick_check; it runs before any full validation. A watermark state
    // already passed quick_check and full validation, both deterministic for identical bytes.
    private void RequireValidatedAuthority(SqliteConnection connection, bool integrityDeferred, CancellationToken cancellationToken)
    {
        SQLitePCL.raw.sqlite3_commit_hook(connection.Handle, _ =>
        {
            authorityWatermark = null;
            return 0;
        }, null);
        if (SQLitePCL.raw.sqlite3_get_autocommit(connection.Handle) == 0)
        {
            authorityWatermark = null;
            ValidateFullAuthority(connection, integrityDeferred, cancellationToken);
            return;
        }
        RunControlStatement(connection, "BEGIN; SELECT count(*) FROM sqlite_schema;");
        var completed = false;
        try
        {
            var receipt = ReadAuthorityReceipt();
            if (authorityWatermark is { } verified && string.Equals(verified.Receipt, receipt, StringComparison.Ordinal)
                && time.GetElapsedTime(verified.Timestamp) is var age && age >= TimeSpan.Zero && age < AuthorityRevalidationInterval)
            {
                completed = true;
                return;
            }
            authorityWatermark = null;
            ValidateFullAuthority(connection, integrityDeferred, cancellationToken);
            if (string.Equals(receipt, ReadAuthorityReceipt(), StringComparison.Ordinal))
            {
                authorityWatermark = new(receipt, time.GetTimestamp());
            }
            completed = true;
        }
        finally
        {
            // SQLite may already have rolled back after an I/O, memory or disk-full failure; keep the original error.
            if (completed || SQLitePCL.raw.sqlite3_get_autocommit(connection.Handle) == 0)
            {
                RunControlStatement(connection, completed ? "COMMIT;" : "ROLLBACK;");
            }
        }
    }

    private string ReadAuthorityReceipt()
    {
        Interlocked.Increment(ref authorityReceiptReads);
        return database.ReadContentReceipt();
    }

    private static void RunControlStatement(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private void ValidateFullAuthority(SqliteConnection connection, bool integrityDeferred, CancellationToken cancellationToken)
    {
        if (integrityDeferred)
        {
            Interlocked.Increment(ref deferredIntegrityChecks);
            RestrictedSqliteDatabase.ValidateDeferredIntegrity(connection, cancellationToken);
        }
        Interlocked.Increment(ref authorityValidations);
        checkpoint?.BeforeAuthorityValidation();
        ValidateAuthority(connection);
    }

    private sealed record AuthorityWatermark(string Receipt, long Timestamp);
}
