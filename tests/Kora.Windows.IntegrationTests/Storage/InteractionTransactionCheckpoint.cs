using Kora.Windows.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.IntegrationTests.Storage;

internal sealed class InteractionTransactionCheckpoint : IHostInteractionTransactionCheckpoint
{
    internal Action<SqliteConnection, SqliteTransaction>? Audit { get; set; }
    internal Action<SqliteConnection, SqliteTransaction>? Commit { get; set; }
    internal Action<SqliteConnection>? AuditRetentionCommitted { get; set; }
    internal Action? AuthorityValidation { get; set; }
    internal Action<SqliteCommand>? DispatchRead { get; set; }

    public void BeforeAudit(SqliteConnection connection, SqliteTransaction transaction) => Audit?.Invoke(connection, transaction);
    public void BeforeCommit(SqliteConnection connection, SqliteTransaction transaction) => Commit?.Invoke(connection, transaction);
    public void AfterAuditRetentionCommit(SqliteConnection connection) => AuditRetentionCommitted?.Invoke(connection);
    public void BeforeAuthorityValidation() => AuthorityValidation?.Invoke();
    public void BeforeDispatchAdmissionRead(SqliteCommand command) => DispatchRead?.Invoke(command);
}
