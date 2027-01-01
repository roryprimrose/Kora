using Kora.Core.Auditing;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ISessionOutputVisibilityStore
{
    // Rank an ahead-of-queue answer at the timeout it replaced. Its later physical sequence
    // must not mark waiting answers visible before they are explicitly resumed and produced.
    private const string UnseenOutputs = """
        SELECT m.session_id,m.request_id,m.sequence,
            COALESCE(json_extract(priority.payload,'$.Source.Sequence'),m.sequence) AS output_order
        FROM conversation_messages m
        LEFT JOIN session_visible_output v ON v.session_id=m.session_id
        LEFT JOIN conversation_messages shown ON shown.session_id=v.session_id AND shown.sequence=v.sequence
        LEFT JOIN conversation_retry_links priority ON priority.request_id=m.request_id
            AND json_type(priority.payload,'$.PreservedTail')='object'
        LEFT JOIN conversation_retry_links visible ON visible.request_id=shown.request_id
            AND json_type(visible.payload,'$.PreservedTail')='object'
        WHERE output_order>COALESCE(json_extract(visible.payload,'$.Source.Sequence'),v.sequence,0)
            AND json_type(m.payload,'$.AssistantResponse')='object'
        AND NOT EXISTS (
            SELECT 1 FROM conversation_retry_links l
            WHERE l.session_id=m.session_id AND json_extract(l.payload,'$.Source.Sequence')<=m.sequence
                AND (json_type(l.payload,'$.PreservedTail') IS NULL OR json_extract(l.payload,'$.Source.Sequence')=m.sequence)
                AND json_extract(l.payload,'$.Sequence')>m.sequence)
        """;

    public ValueTask<IReadOnlyDictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>> ReadUnseenOutputsAsync(
        CancellationToken token) => new(Task.Run<IReadOnlyDictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>>(() =>
    {
        using var lease = database.AcquireReadLease(token);
        using var connection = Open(created: false, token);
        using var command = connection.CreateCommand();
        command.CommandText = UnseenOutputs + " ORDER BY m.session_id,output_order DESC;";
        using var rows = command.ExecuteReader();
        var result = new Dictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>();
        while (rows.Read())
        {
            token.ThrowIfCancellationRequested();
            result.TryAdd(new(ParseId(rows.GetString(0))), new(ParseId(rows.GetString(1))));
        }
        database.VerifyFiles();
        return result;
    }, token));

    public ValueTask<long?> MarkOutputVisibleAsync(SessionWorkspaceEntry target, ConversationMessage answer,
        Func<bool> visible, CancellationToken token) => new(Task.Run<long?>(() =>
    {
        var request = answer.Request;
        RequireLive(request);
        var session = request.SessionId;
        if (!visible() || !answer.HasAssistantResponse || target.Authority.SessionId != session) { return null; }
        using var lease = database.AcquireReadLease(token);
        using var connection = Open(created: false, token);
        RequireValidatedAuthority(connection);
        using var transaction = connection.BeginTransaction();
        using var latest = connection.CreateCommand();
        latest.Transaction = transaction;
        latest.CommandText = UnseenOutputs + " AND m.session_id=$session ORDER BY output_order DESC LIMIT 1;";
        latest.Parameters.AddWithValue("$session", Id(session));
        using (var row = latest.ExecuteReader())
        {
            if (!row.Read() || !Same(row.GetString(1), Id(request.RequestId)) || row.GetInt64(2) != answer.Sequence)
            { return null; }
        }
        if (ReadSession(connection, session) is not { State: not 2 } current || current.Authority != target.Authority
            || ReadMetadata(connection, session) != target.Metadata || ReadConversationMessage(connection, request.RequestId) != answer
            || ReadTask(connection, request.TaskId) is not { State: HostTaskState.Succeeded } task || task.Request != request
            || !visible())
        { return null; }
        var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
            "session.output.visible", SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.System, Id(request.TaskId));
        using var activity = HostActivity.BeginAudit(request, audit);
        try
        {
            var sequence = AppendAudit(connection, transaction, task, current.Authority, audit,
                changes: [VisibleOutputChange(session, answer.Sequence, request.RequestId)], requestedAudit: ConversationRequestedAudit(audit));
            Execute(connection, transaction, """
                INSERT INTO session_visible_output VALUES($session,$position,$audit)
                ON CONFLICT(session_id) DO UPDATE SET sequence=excluded.sequence,audit_sequence=excluded.audit_sequence;
                """, ("$session", Id(session)), ("$position", answer.Sequence), ("$audit", sequence));
            Commit(transaction, request, token, visible);
            activity.Complete(HostOperationOutcome.Completed);
            return sequence;
        }
        catch (OperationCanceledException) { activity.Complete(HostOperationOutcome.Cancelled); throw; }
        catch { activity.Complete(HostOperationOutcome.Failed); throw; }
    }, token));

    private static AuthorityChange VisibleOutputChange(HostId<SessionIdentity> session, long position,
        HostId<RequestIdentity> request) => Change("output-visible", Id(session), position, Id(request));

    private static void ValidateVisibleOutputAudit(AuthorityAudit audit)
    {
        var visible = Same(audit.Audit.ActionId, "session.output.visible");
        if (!visible && !audit.Changes.Any(row => Same(row.Kind, "output-visible"))) { return; }
        if (!visible || audit.Audit.Initiator != SecurityAuditInitiator.System
            || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded || audit.RequestedAudit is null
            || audit.Outcome is not null || audit.ApprovalId is not null || audit.QuestionId is not null
            || audit.RequestedGrantRevision is not null || audit.RequestedGrants is not null || audit.Request.InvocationId is not null
            || audit.Changes.Length != 1 || audit.Changes[0] != VisibleOutputChange(audit.Request.SessionId,
                audit.Changes[0].Revision, audit.Request.RequestId))
        { throw new InvalidDataException("An output visibility observation cannot change task or review authority."); }
    }

    private static void ValidateVisibleOutputs(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT 1 FROM (
                SELECT json_extract(c.value,'$.Id') AS id,MAX(a.sequence) AS latest
                FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                JOIN work_sessions s ON s.session_id=json_extract(c.value,'$.Id') AND s.state<>2
                WHERE json_extract(c.value,'$.Kind')='output-visible'
                GROUP BY json_extract(c.value,'$.Id')
            ) committed LEFT JOIN session_visible_output v ON v.session_id=committed.id
            WHERE v.audit_sequence IS NOT committed.latest LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("Committed output visibility metadata is missing or stale."); }
        command.CommandText = """
            SELECT v.session_id,v.sequence,v.audit_sequence,m.request_id,json_type(m.payload,'$.AssistantResponse')
            FROM session_visible_output v JOIN conversation_messages m
            ON m.session_id=v.session_id AND m.sequence=v.sequence;
            """;
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            if (rows.IsDBNull(4) || !Same(rows.GetString(4), "object"))
            { throw new InvalidDataException("An output visibility marker must reference a retained answer."); }
            if (!rows.IsDBNull(2))
            {
                ValidateRowAuthority(connection, rows.GetInt64(2), VisibleOutputChange(
                    new(ParseId(rows.GetString(0))), rows.GetInt64(1), new(ParseId(rows.GetString(3)))));
            }
        }
    }
}
