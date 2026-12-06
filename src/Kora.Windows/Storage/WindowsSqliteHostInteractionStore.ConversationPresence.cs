using Kora.Core.Hosting;
using Kora.Core.Storage;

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
                using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT EXISTS(SELECT 1 FROM conversation_messages WHERE session_id=$id)
                        OR EXISTS(SELECT 1 FROM conversation_kora_entries WHERE session_id=$id)
                        OR EXISTS(SELECT 1 FROM conversation_drafts WHERE session_id=$id)
                        OR EXISTS(SELECT 1 FROM session_queue WHERE session_id=$id)
                        OR EXISTS(SELECT 1 FROM session_file WHERE session_id=$id);
                    """;
                command.Parameters.AddWithValue("$id", Id(session));
                if (command.ExecuteScalar() is long present && present == 1) { found.Add(session.Value); }
            }
            database.VerifyFiles();
            return (IReadOnlySet<Guid>)found;
        }, cancellationToken));
    }
}
