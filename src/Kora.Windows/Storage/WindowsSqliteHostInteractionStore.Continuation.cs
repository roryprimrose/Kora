using System.Collections.Immutable;

using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IConversationContinuationStore
{
    public ValueTask<ConversationContinuation?> InspectContinuationAsync(ConversationDispatchControl control, CancellationToken token) =>
        new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            using var transaction = connection.BeginTransaction(deferred: true);
            var target = control.Target;
            var session = target.Authority.SessionId;
            if (!target.Authority.IsActive || RequireDispositionTarget(connection, session, target.Authority.Generation,
                target.Metadata?.Revision.Value ?? 0) != target)
            { throw new InvalidOperationException("The conversation changed while checking earlier replies."); }
            var replies = IndependentMessageSources(connection, session, null);
            database.VerifyFiles();
            token.ThrowIfCancellationRequested();
            return replies is null ? null : new ConversationContinuation(control, replies);
        }, token));

    public ValueTask<ConversationSubmissionReceipt> RetainIndependentMessageAsync(HostRequest request,
        ConversationContinuation observed, string body, bool ordinaryText, Func<bool> admitted, CancellationToken token) =>
        RetainConversationMessageCoreAsync(request, observed.Control.Target.Authority.Generation,
            observed.Control.Target.Metadata?.Revision.Value ?? 0, body, [], admitted, token,
            ordinaryText: ordinaryText, continuation: observed);

    private bool IndependentMessageAllowed(SqliteConnection connection, HostRequest request, string body,
        ConversationContinuation? observed = null)
    {
        var sources = IndependentMessageSources(connection, request.SessionId, observed is null ? request : null);
        return sources is not null && !sources.ContainsValue(ConversationContinuation.PromptKey(body))
            && (observed is null || sources.Count == observed.Unconfirmed.Count
                && sources.All(pair => observed.Unconfirmed.Contains(pair)));
    }

    // Inspect all durable peers, not a bounded work page. The original Unknown remains a hold everywhere else.
    private ImmutableDictionary<HostRequest, string>? IndependentMessageSources(SqliteConnection connection,
        HostId<SessionIdentity> session, HostRequest? admitted)
    {
        if (liveControlSessions.Contains(session)
            || ReadQuestions(connection, session).Any(question => question.Status == Core.Interaction.QuestionStatus.Pending
                && (admitted is null || !question.Key.Request.IsWithinIntent(admitted))))
        { return null; }
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT t.task_id, m.audit_sequence
            FROM host_tasks t LEFT JOIN conversation_messages m ON m.request_id=t.request_id
            WHERE t.session_id=$session AND t.state IN (0,1,7) AND t.task_id<>$current;
            """;
        command.Parameters.AddWithValue("$session", Id(session));
        command.Parameters.AddWithValue("$current", admitted is null ? string.Empty : Id(admitted.TaskId));
        long? submission = null;
        if (admitted is not null)
        {
            // Never release a request that was already queued when an earlier reply became uncertain.
            using var source = connection.CreateCommand();
            // The message row points to execution after dispatch. Keep checking the original submission instead.
            source.CommandText = """
                SELECT min(sequence) FROM security_audit_events
                WHERE json_extract(envelope,'$.Request.RequestId.Value')=$id
                    AND json_extract(envelope,'$.Request.TaskId.Value')=$task
                    AND json_extract(envelope,'$.Request.SessionId.Value')=$session
                    AND json_extract(envelope,'$.Audit.ActionId')='conversation.submit';
                """;
            source.Parameters.AddWithValue("$id", Id(admitted.RequestId));
            source.Parameters.AddWithValue("$task", Id(admitted.TaskId));
            source.Parameters.AddWithValue("$session", Id(session));
            if (source.ExecuteScalar() is not long sequence) { return null; }
            submission = sequence;
        }
        var replies = ImmutableDictionary.CreateBuilder<HostRequest, string>();
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            var task = ReadTask(connection, new(ParseId(rows.GetString(0))))!;
            if (task.State != HostTaskState.Unknown) { return null; }
            if (!ConversationTaskBlocks(connection, task)) { continue; }
            if (rows.IsDBNull(1) || rows.GetInt64(1) >= submission
                || ReadConversationMessage(connection, task.Request.RequestId) is not { } message
                || !IsUnconfirmedReply(message) || message.Request != task.Request
                || ConversationTaskBlocks(connection, task, check: WorkHoldCheck.ExplicitLifecycle))
            { return null; }
            replies.Add(message.Request, ConversationContinuation.PromptKey(message.Body));
        }
        return replies.Count == 0 ? null : replies.ToImmutable();
    }
}
