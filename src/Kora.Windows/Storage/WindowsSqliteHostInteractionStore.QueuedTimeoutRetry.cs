using System.Collections.Immutable;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    private static ConversationRetryLink? ReadRetryLink(SqliteConnection connection, HostRequest root)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload,audit_sequence FROM conversation_retry_links WHERE request_id=$id AND session_id=$session;";
        command.Parameters.AddWithValue("$id", Id(root.RequestId));
        command.Parameters.AddWithValue("$session", Id(root.SessionId));
        using var row = command.ExecuteReader();
        if (!row.Read()) { return null; }
        var payload = row.GetString(0);
        var link = HostInteractionCodec.Decode<ConversationRetryLink>(payload);
        if (link.Attempt != root || !Same(payload, HostInteractionCodec.Encode(link)))
        { throw new InvalidDataException("Retry invocation lineage does not match its root."); }
        ValidateRowAuthority(connection, row.GetInt64(1), Change("conversation-retry", Id(root.RequestId), 1, payload));
        return link;
    }

    private static HostRequest[] WaitingRequests(ImmutableArray<ConversationMessageReference> tail) =>
        [.. tail.Where(item => item.Revision == 1).Select(item => item.Request)];

    private void RequireQueuedTimeoutSource(SqliteConnection connection, ConversationRetryLink retry,
        ConversationMessage source, ImmutableArray<ConversationMessageReference> tail, CancellationToken token)
    {
        var session = retry.Attempt.SessionId;
        if (source.Outcome != ModelTurnOutcome.TimedOut || source.Reason != ModelTurnReason.DeadlineExceeded
            || source.Execution is null || ReadRun(connection, source.Request.TaskId) != runId
            || source.Request.Origin != RequestOrigin.LocalUi || source.Generation != retry.Generation
            || ConversationMessageReference.From(source) != retry.Source
            || ReadKoraEntries(connection, session, token).Any(entry => entry.AfterMessageSequence >= source.Sequence))
        { throw new InvalidOperationException("Retry ahead requires a confirmed timeout with no later command replies."); }
        foreach (var item in tail)
        {
            token.ThrowIfCancellationRequested();
            var current = ReadConversationMessage(connection, item.Request.RequestId);
            var task = ReadTask(connection, item.Request.TaskId);
            if (current is null || current.Request.SessionId != session || current.Generation != retry.Generation
                || ConversationMessageReference.From(current) != item || current.Execution is not null
                || current.Handoff is not null || current.Request.Origin == RequestOrigin.Scheduled
                || task?.Request != current.Request || task.Revision.Value != current.Revision
                || ReadRun(connection, item.Request.TaskId) != runId
                || !(current is { Revision: 1, Outcome: null } && task.State == HostTaskState.IntentRecorded
                        && ReadRecoveryBinding(connection, item.Request.RequestId) is { } binding
                        && binding.Message == item && binding.Run == runId && binding.Peers.IsEmpty
                    || current is { Revision: 2, Outcome: ModelTurnOutcome.Denied, Reason: ModelTurnReason.ContextExpired }
                        && task.State == HostTaskState.Denied))
            { throw new InvalidOperationException("Retry ahead cannot replace or release a changed or previously dispatched message."); }
        }
    }

    // At acceptance even the revisions must match. After acceptance a deadline can expire;
    // the fold verifies the original identities and the source check still excludes execution.
    private bool QueuedTimeoutCurrent(SqliteConnection connection, ConversationMessage attempt,
        ConversationRetryLink retry, long metadataRevision, bool accepting, CancellationToken token)
    {
        var session = attempt.Request.SessionId;
        if (attempt.Request != retry.Attempt || attempt.Generation != retry.Generation || attempt.Sequence != retry.Sequence
            || ReadTask(connection, attempt.Request.TaskId) is not { } task || task.Request != attempt.Request
            || task.Revision.Value != attempt.Revision || task.State != attempt.ExpectedTaskState
            || ReadConversationMessage(connection, attempt.Request.RequestId) != attempt
            || ReadRun(connection, attempt.Request.TaskId) != runId || ReadRetryLink(connection, attempt.Request) != retry
            || RequireSession(connection, session).Authority is not { IsActive: true } owner || owner.Generation != retry.Generation
            || (ReadMetadata(connection, session)?.Revision.Value ?? 0) != metadataRevision
            || ReadConversationMessage(connection, retry.Source.Request.RequestId) is not { } source
            || !Same(source.Body, attempt.Body))
        { return false; }
        var path = ReadConversationPath(connection, session);
        var active = path.Active;
        if (active.IsEmpty || active[^1] != ConversationMessageReference.From(attempt)
            || path.Head.Ceiling != retry.Sequence
            || path.Head.RetryRevision != retry.Before.RetryRevision + 1 || path.Head.KoraCeiling != retry.Before.KoraCeiling)
        { return false; }
        var tail = active.Where(item => item.Sequence > source.Sequence && item.Sequence < attempt.Sequence).ToImmutableArray();
        if (tail.IsEmpty || accepting && retry.PreservedTail != ConversationRetryTail.Capture(tail)) { return false; }
        RequireRetrySource(connection, source);
        RequireQueuedTimeoutSource(connection, retry, source, tail, token);
        RequirePendingConversationPredecessors(connection, attempt.Request, retry.Generation, WaitingRequests(tail),
            priorityDispatch: true);
        return true;
    }
}
