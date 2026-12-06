using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IControlSessionLookup
{
    private const int MaximumControlSessionCandidates = 16;

    public ValueTask<WorkSessionAuthorization?> FindControlSessionAsync(string creationAction, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrEmpty(creationAction);
        if (!creationAction.StartsWith("session.create.", StringComparison.Ordinal) || Same(creationAction, "session.create.named"))
        { throw new ArgumentException("Only a host control area's creation action identifies a reusable session.", nameof(creationAction)); }
        return new(Task.Run(() =>
        {
            // The lease is exclusive, so retention can't remove the session between finding and reserving it.
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            using var command = connection.CreateCommand();
            // A session that ever held a question or grant is never reused: a Session grant must not outlive its run.
            command.CommandText = """
                SELECT json_extract(a.envelope,'$.Request.SessionId.Value') FROM security_audit_events a
                WHERE json_extract(a.envelope,'$.Audit.ActionId')=$action AND json_extract(a.envelope,'$.Audit.Outcome')=1
                    AND NOT EXISTS(SELECT 1 FROM host_questions q WHERE q.session_id=json_extract(a.envelope,'$.Request.SessionId.Value'))
                    AND NOT EXISTS(SELECT 1 FROM scoped_grants g WHERE g.session_id=json_extract(a.envelope,'$.Request.SessionId.Value'))
                ORDER BY a.sequence DESC LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$action", creationAction);
            command.Parameters.AddWithValue("$limit", MaximumControlSessionCandidates);
            var candidates = new List<HostId<SessionIdentity>>();
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (!reader.IsDBNull(0)) { candidates.Add(new(ParseId(reader.GetString(0)))); }
                }
            }
            foreach (var id in candidates)
            {
                token.ThrowIfCancellationRequested();
                if (ReadSession(connection, id) is not { State: 0 } session) { continue; }
                liveControlSessions.Add(id);
                database.VerifyFiles();
                return session.Authority;
            }
            database.VerifyFiles();
            return (WorkSessionAuthorization?)null;
        }, token));
    }
}
