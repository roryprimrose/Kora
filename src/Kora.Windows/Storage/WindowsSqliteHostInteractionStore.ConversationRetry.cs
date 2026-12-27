using System.Collections.Immutable;
using System.Text.Json;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    public bool SupportsConversationRetry => true;

    private void MigrateConversationRetry(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateAuthority(connection);
        token.ThrowIfCancellationRequested();
        foreach (var table in HostInteractionSchema.RetryTables) { Execute(connection, transaction, table); }
        checkpoint?.BeforeCommit(connection, transaction);
    }

    public ValueTask<ConversationPathSnapshot> ReadConversationPathAsync(HostId<SessionIdentity> session, CancellationToken token) =>
        new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            var path = ReadConversationPath(connection, session);
            _ = path.Active;
            token.ThrowIfCancellationRequested();
            return path;
        }, token));

    private static ConversationPathSnapshot ReadConversationPath(SqliteConnection connection, HostId<SessionIdentity> session)
    {
        var authority = RequireSession(connection, session);
        if (authority.State == 2) { throw new InvalidOperationException("Removed conversation history is unavailable."); }
        var messages = ImmutableArray.CreateBuilder<ConversationMessageReference>();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload,audit_sequence FROM conversation_messages WHERE session_id=$id ORDER BY sequence;";
        command.Parameters.AddWithValue("$id", Id(session));
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                var payload = rows.GetString(0);
                using var json = JsonDocument.Parse(payload);
                var root = json.RootElement;
                var request = HostInteractionCodec.Decode<HostRequest>(root.GetProperty("Request").GetRawText());
                var reference = new ConversationMessageReference(request,
                    new(root.GetProperty("Generation").GetProperty("Value").GetInt64()),
                    root.GetProperty("Sequence").GetInt64(), root.GetProperty("Revision").GetInt64());
                reference.Validate();
                ValidateRowAuthority(connection, rows.GetInt64(1),
                    Change("conversation-message", Id(request.RequestId), reference.Revision, payload));
                messages.Add(reference);
                if (messages.Count > ConversationText.MaximumSessionMessages)
                { throw new InvalidDataException("The physical conversation exceeds its unchanged quota."); }
            }
        }
        var links = ImmutableArray.CreateBuilder<ConversationRetryLink>();
        long retryRevision = 0;
        command.CommandText = "SELECT payload,audit_sequence FROM conversation_retry_links WHERE session_id=$id ORDER BY audit_sequence;";
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                var payload = rows.GetString(0);
                var link = HostInteractionCodec.Decode<ConversationRetryLink>(payload);
                ValidateRowAuthority(connection, rows.GetInt64(1), Change("conversation-retry", Id(link.Attempt.RequestId), 1, payload));
                if (!Same(payload, HostInteractionCodec.Encode(link)))
                { throw new InvalidDataException("The retry lineage is not canonical."); }
                links.Add(link);
                retryRevision = rows.GetInt64(1);
                if (links.Count > ConversationText.MaximumSessionMessages)
                { throw new InvalidDataException("The retry lineage exceeds its unchanged quota."); }
            }
        }
        var kora = Scalar(connection, "SELECT count(*) FROM conversation_kora_entries WHERE session_id=$id;", session);
        return new(new(session, authority.Authority.Generation, messages.Count,
            messages.Sum(item => item.Revision), retryRevision, kora), messages.ToImmutable(), links.ToImmutable());
    }

    public ValueTask<ConversationAttemptSettlement?> ReadAttemptSettlementAsync(HostId<SessionIdentity> session,
        HostId<RequestIdentity> request, CancellationToken token) => new(Task.Run(() =>
    {
        using var lease = database.AcquireReadLease(token);
        using var connection = Open(created: false, token);
        _ = RequireSession(connection, session);
        var settlement = ReadAttemptSettlement(connection, request);
        if (settlement is not null && settlement.Execution.Request.SessionId != session)
        { throw new InvalidDataException("The settlement belongs to another conversation."); }
        return settlement;
    }, token));

    private static ConversationAttemptSettlement? ReadAttemptSettlement(SqliteConnection connection, HostId<RequestIdentity> request) =>
        ReadAttemptSettlement(connection, request, out _);

    private static ConversationAttemptSettlement? ReadAttemptSettlement(SqliteConnection connection, HostId<RequestIdentity> request,
        out ConversationMessage? message)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload,audit_sequence,session_id FROM conversation_attempt_settlements WHERE request_id=$id;";
        command.Parameters.AddWithValue("$id", Id(request));
        using var row = command.ExecuteReader();
        if (!row.Read()) { message = null; return null; }
        var payload = row.GetString(0);
        var value = HostInteractionCodec.Decode<ConversationAttemptSettlement>(payload);
        value.Validate();
        ValidateRowAuthority(connection, row.GetInt64(1), Change("attempt-settlement", Id(request), 1, payload));
        message = ReadConversationMessage(connection, request);
        var task = message is null ? null : ReadTask(connection, message.Request.TaskId);
        if (!Same(payload, HostInteractionCodec.Encode(value)) || message?.Execution != value.Execution
            || value.Execution.Request.RequestId != request || !Same(row.GetString(2), Id(value.Execution.Request.SessionId))
            || message.Generation != value.Generation || message.Revision != value.TerminalRevision.Value
            || task?.Request != value.Execution.Request || task.Revision != value.TerminalRevision
            || ReadRun(connection, task.Request.TaskId) != value.Run)
        { throw new InvalidDataException("The settled attempt does not match its exact original task and run."); }
        return value;
    }

    public async ValueTask<ConversationRetryRetention> RetainConversationRetryAsync(HostRequest request,
        SessionWorkspaceEntry target, ConversationPathHead expected, ConversationMessageReference source,
        Func<bool> admitted, CancellationToken token)
    {
        var original = await ReadConversationMessageAsync(target.Authority.SessionId, source.Request.RequestId, token).ConfigureAwait(false);
        var created = false;
        var receipt = await RetainConversationMessageCoreAsync(request, target.Authority.Generation,
            target.Metadata?.Revision.Value ?? 0, original.Body, [], admitted, token,
            retryHead: expected, retrySource: source, commitKind: value => created = value).ConfigureAwait(false);
        return new(receipt, created);
    }

    private static void RequireRetrySource(SqliteConnection connection, ConversationMessage original)
    {
        var task = ReadTask(connection, original.Request.TaskId)
            ?? throw new InvalidOperationException("UnsupportedProducer: the original task is missing.");
        if (!task.IsTerminal || task.Revision.Value != original.Revision || task.State != original.ExpectedTaskState)
        { throw new InvalidOperationException("MissingCompleteJoin: the original attempt is still active or unconfirmed."); }
        if (original.Execution is null)
        {
            new ExpiredOrdinaryRequestSource(original, task).Validate();
            return;
        }
        var settlement = ReadAttemptSettlement(connection, original.Request.RequestId)
            ?? throw new InvalidOperationException("MissingCompleteJoin: this older attempt has no complete provider and tool cleanup receipt.");
        if (settlement.Effects != ConversationAttemptEffects.NoConsequentialDispatch)
        { throw new InvalidOperationException("MissingOwningEffectReceipts: the prior action outcome is uncertain. Inspect its original Details and Audit."); }
    }

    private static bool ConversationTaskBlocks(SqliteConnection connection, HostTaskRecord task,
        IReadOnlySet<HostRequest>? retiring = null, bool explicitLifecycle = false)
    {
        if (task.State is not (HostTaskState.IntentRecorded or HostTaskState.DispatchRecorded or HostTaskState.Unknown)) { return false; }
        if (task.State != HostTaskState.Unknown) { return true; }
        var settlement = ReadAttemptSettlement(connection, task.Request.RequestId, out var message);
        if (settlement?.Effects != ConversationAttemptEffects.NoConsequentialDispatch
            || settlement.Execution.Request != task.Request || settlement.TerminalRevision != task.Revision) { return true; }
        if (retiring?.Contains(task.Request) == true) { return false; }
        var path = ReadConversationPath(connection, task.Request.SessionId);
        // Restore advances the session generation, not the original message's audited execution generation.
        if (explicitLifecycle && message is { Outcome: ModelTurnOutcome.TimedOut } && path.IsActive(message)) { return false; }
        return !path.Retired(task.Request);
    }

    private static void ValidateConversationRecovery(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT json_extract(c.value,'$.Kind'),json_extract(c.value,'$.Id')
            FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
            WHERE json_extract(c.value,'$.Kind') IN ('conversation-retry','attempt-settlement')
                AND json_extract(a.envelope,'$.Request.SessionId.Value') IN (SELECT session_id FROM work_sessions WHERE state<>2);
            """;
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            using var lookup = connection.CreateCommand();
            lookup.CommandText = string.Equals(rows.GetString(0), "conversation-retry", StringComparison.Ordinal)
                ? "SELECT 1 FROM conversation_retry_links WHERE request_id=$id;"
                : "SELECT 1 FROM conversation_attempt_settlements WHERE request_id=$id;";
            lookup.Parameters.AddWithValue("$id", rows.GetString(1));
            if (lookup.ExecuteScalar() is null) { throw new InvalidDataException("Audited retry metadata is missing."); }
        }
    }
        private static bool RequiresFreshRetryReview(SqliteConnection connection, HostRequest request,
            Kora.Core.Authorization.HostOperationProposal? proposal)
        {
            if (request.InvocationId is null || proposal?.Effect is not (Kora.Core.Authorization.HostOperationEffect.BoundedWrite
                or Kora.Core.Authorization.HostOperationEffect.VoiceOrCallSettings or Kora.Core.Authorization.HostOperationEffect.Unknown))
            { return false; }
            var root = ReadTask(connection, request.TaskId)?.Request;
            if (root is null || !request.IsWithinIntent(root)) { return false; }
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT payload FROM conversation_retry_links WHERE request_id=$id AND session_id=$session;";
            command.Parameters.AddWithValue("$id", Id(root.RequestId));
            command.Parameters.AddWithValue("$session", Id(root.SessionId));
            if (command.ExecuteScalar() is not string payload) { return false; }
            var link = HostInteractionCodec.Decode<ConversationRetryLink>(payload);
            if (link.Attempt != root) { throw new InvalidDataException("Retry invocation lineage does not match its root."); }
            return true;
        }

        private static void RequireFreshRetryAdmission(Kora.Core.Interaction.HostInteractionSnapshot snapshot,
            Kora.Core.Authorization.SessionPermission.SessionPermissionAdmission admission)
        {
            if (admission.Basis != Kora.Core.Authorization.SessionPermission.SessionPermissionBasis.ExistingGrant
                || !snapshot.Grants.Any(grant => grant.Id == admission.GrantId
                    && grant.Scope == Kora.Core.Authorization.OperationGrantScope.Once
                    && grant.ApprovedProposal == admission.Proposal)
                || !snapshot.Questions.Any(question => question.Proposal == admission.Proposal
                    && question.Status == Kora.Core.Interaction.QuestionStatus.Answered
                    && question.Draft?.Choices is ["once"]
                    && question.AnswerChannel is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
            { throw new InvalidDataException("A retry effect requires this invocation's fresh original-user approval."); }
        }
}
