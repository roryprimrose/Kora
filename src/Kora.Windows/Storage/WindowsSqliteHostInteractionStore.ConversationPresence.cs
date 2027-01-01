using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ISessionConversationPresence
{
    public ValueTask<IReadOnlySet<Guid>> ReadSessionsWithConversationAsync(
        IReadOnlyCollection<HostId<SessionIdentity>> sessions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            var found = new HashSet<Guid>();
            foreach (var session in sessions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (HasConversationContent(connection, session)) { found.Add(session.Value); }
            }
            database.VerifyFiles();
            return (IReadOnlySet<Guid>)found;
        }, cancellationToken));
    }
    public ValueTask<bool> HasListedActiveConversationAsync(CancellationToken cancellationToken) =>
        new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            var found = HasListedActiveConversation(connection, null, cancellationToken);
            database.VerifyFiles();
            return found;
        }, cancellationToken));

    private static bool HasListedActiveConversation(SqliteConnection connection, SqliteTransaction? transaction,
        CancellationToken token)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT session_id,generation,state FROM work_sessions WHERE state=0;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            var id = DecodeSession(reader).Authority.SessionId;
            if (!HostSessionNames.IsInternalUnlessItHasContent(ReadMetadata(connection, id))
                || HasConversationContent(connection, id, transaction)) { return true; }
        }
        return false;
    }

    private static bool HasConversationContent(SqliteConnection connection, HostId<SessionIdentity> session,
        SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT EXISTS(SELECT 1 FROM conversation_messages WHERE session_id=$id)
                OR EXISTS(SELECT 1 FROM conversation_kora_entries WHERE session_id=$id)
                OR EXISTS(SELECT 1 FROM conversation_drafts WHERE session_id=$id)
                OR EXISTS(SELECT 1 FROM session_queue WHERE session_id=$id)
                OR EXISTS(SELECT 1 FROM session_file WHERE session_id=$id);
            """;
        command.Parameters.AddWithValue("$id", Id(session));
        return command.ExecuteScalar() is long present && present == 1;
    }
}
