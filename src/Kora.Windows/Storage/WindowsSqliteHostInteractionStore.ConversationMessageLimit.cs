using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    /// <summary>
    /// Version 22 to 23: widens one stored conversation message so an answer can reach the largest reply size. Every row
    /// is copied byte-for-byte with its row identity; answer reviews keep referencing the same messages, which the
    /// deferred foreign-key check and an explicit check confirm before commit. Older Kora versions refuse version 23.
    /// </summary>
    private void MigrateConversationMessageLimit(SqliteConnection connection, SqliteTransaction transaction,
        CancellationToken token)
    {
        RequireValidatedAuthority(connection);
        token.ThrowIfCancellationRequested();
        Execute(connection, transaction, "PRAGMA defer_foreign_keys=ON;");
        Execute(connection, transaction, """
            CREATE TEMP TABLE migration_conversation_messages AS
            SELECT rowid AS migration_rowid,request_id,session_id,sequence,revision,payload,audit_sequence
            FROM main.conversation_messages;
            """);
        var rows = Count(connection, transaction, "SELECT count(*) FROM temp.migration_conversation_messages;");
        Execute(connection, transaction, "DROP TABLE main.conversation_messages;");
        Execute(connection, transaction, HostInteractionSchema.ConversationMessageTable);
        Execute(connection, transaction, """
            INSERT INTO main.conversation_messages(rowid,request_id,session_id,sequence,revision,payload,audit_sequence)
            SELECT migration_rowid,request_id,session_id,sequence,revision,payload,audit_sequence
            FROM temp.migration_conversation_messages ORDER BY migration_rowid;
            """);
        token.ThrowIfCancellationRequested();
        // Binary comparison: identical row identity, columns and payload bytes, not a reserialization.
        var exact = Count(connection, transaction, """
            SELECT count(*) FROM temp.migration_conversation_messages m JOIN main.conversation_messages c
            ON c.rowid=m.migration_rowid AND c.request_id=m.request_id AND c.session_id=m.session_id
            AND c.sequence=m.sequence AND c.revision=m.revision AND c.payload=m.payload AND c.audit_sequence=m.audit_sequence;
            """);
        if (exact != rows || Count(connection, transaction, "SELECT count(*) FROM main.conversation_messages;") != rows
            || Count(connection, transaction, "SELECT count(*) FROM pragma_foreign_key_check;") != 0)
        { throw new InvalidDataException("The stored conversation messages did not copy exactly; nothing was changed."); }
        Execute(connection, transaction, "DROP TABLE temp.migration_conversation_messages;");
        RequireValidatedAuthority(connection);
        checkpoint?.BeforeCommit(connection, transaction);
    }

    private static long Count(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return (long)(command.ExecuteScalar() ?? throw new InvalidDataException("A migration count is missing."));
    }
}
