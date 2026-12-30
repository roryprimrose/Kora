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
        Func<bool> admitted, CancellationToken token, string? editedBody = null)
    {
        var original = await ReadConversationMessageAsync(target.Authority.SessionId, source.Request.RequestId, token).ConfigureAwait(false);
        var created = false;
        var receipt = await RetainConversationMessageCoreAsync(request, target.Authority.Generation,
            target.Metadata?.Revision.Value ?? 0, editedBody ?? original.Body, [], admitted, token,
            retryHead: expected, retrySource: source, retryOriginal: original, commitKind: value => created = value).ConfigureAwait(false);
        return new(receipt, created);
    }

    private static void RequireRetrySource(SqliteConnection connection, ConversationMessage original)
    {
        var task = ReadTask(connection, original.Request.TaskId)
            ?? throw new InvalidOperationException("UnsupportedProducer: the original task is missing.");
        if (original.Outcome == ModelTurnOutcome.Unknown || original.Request.Origin == RequestOrigin.Scheduled
            || !task.IsTerminal || task.Revision.Value != original.Revision || task.State != original.ExpectedTaskState)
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

    private enum WorkHoldCheck { Ordinary, ExplicitLifecycle, LifecycleCommit, ReviewedDeletion }

    private bool ConversationTaskBlocks(SqliteConnection connection, HostTaskRecord task,
        IReadOnlySet<HostRequest>? retiring = null, WorkHoldCheck check = WorkHoldCheck.Ordinary)
    {
        if (task.State is not (HostTaskState.IntentRecorded or HostTaskState.DispatchRecorded or HostTaskState.Unknown)) { return false; }
        if (task.State != HostTaskState.Unknown) { return true; }
        var settlement = ReadAttemptSettlement(connection, task.Request.RequestId, out var message);
        if (settlement is null)
        {
            return check == WorkHoldCheck.Ordinary || !IsHistoricalAnswer(connection, task);
        }
        if (settlement.Effects != ConversationAttemptEffects.NoConsequentialDispatch
            || settlement.Execution.Request != task.Request || settlement.TerminalRevision != task.Revision) { return true; }
        if (retiring?.Contains(task.Request) == true) { return false; }
        var path = ReadConversationPath(connection, task.Request.SessionId);
        // Managing a session does not retry its requests or claim that an answer arrived.
        if (check != WorkHoldCheck.Ordinary && message?.Outcome is not null && path.IsActive(message)) { return false; }
        return !path.Retired(task.Request);
    }

    // Startup recovery closes local ownership, not the provider outcome. Never infer a join from restart alone.
    private bool IsHistoricalAnswer(SqliteConnection connection, HostTaskRecord task, ConversationMessage? original = null)
    {
        var request = task.Request;
        if (ReadRun(connection, request.TaskId) is not { } run || run == runId
            || (original ?? ReadConversationMessage(connection, request.RequestId)) is not { Execution: not null } message
            || message.Request != request || message.Revision != task.Revision.Value
            || message.Outcome is null
            || !ReadConversationPath(connection, request.SessionId).IsActive(message))
        { return false; }

        var unconfirmed = message.Outcome == ModelTurnOutcome.Unknown;
        if (unconfirmed && !IsUnconfirmedReply(message)) { return false; }
        var execution = message with { Revision = 2, Outcome = null, Reason = null };
        var submission = execution with { Version = 1, Revision = 1, Execution = null, ExecutionMetadataRevision = null };
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT envelope FROM security_audit_events
            WHERE json_extract(envelope,'$.Request.TaskId.Value')=$task ORDER BY sequence;
            """;
        command.Parameters.AddWithValue("$task", Id(request.TaskId));
        using var rows = command.ExecuteReader();
        var submitted = false;
        var dispatched = false;
        var completed = false;
        while (rows.Read())
        {
            var audit = HostInteractionCodec.Decode<AuthorityAudit>(rows.GetString(0));
            if (audit.Request != request || audit.SessionGeneration != message.Generation
                || audit.ApprovalId is not null || audit.PermissionAdmission is not null
                || audit.Changes.Any(change => change.Kind is "grant" or "session-admission" or "attempt-settlement"))
            { return false; }
            switch (audit.Audit.ActionId)
            {
                case "conversation.submit" when !submitted && audit.Changes.Contains(MessageChange(submission))
                    && audit.Changes.Contains(TaskChange(new(request, new(1), HostTaskState.IntentRecorded))):
                    submitted = true;
                    break;
                case "conversation.execution" when submitted && !dispatched && audit.Changes.Contains(MessageChange(execution))
                    && audit.Changes.Contains(TaskChange(new(request, new(2), HostTaskState.DispatchRecorded))):
                    dispatched = true;
                    break;
                case "conversation.answer" when dispatched && !completed && !unconfirmed:
                case "conversation.recovery" when dispatched && !completed && unconfirmed
                    && audit.Audit.Initiator == Core.Auditing.SecurityAuditInitiator.System
                    && audit.Audit.Outcome == Core.Auditing.SecurityAuditOutcome.Unknown:
                    if (!audit.Changes.Contains(TaskChange(task)) || !audit.Changes.Contains(MessageChange(message)))
                    { return false; }
                    completed = true;
                    break;
                case "authority.snapshot" or "question.create" or "question.revise" or "question.draft"
                    or "question.submit" or "question.cancel" or "question.review" or "question.voice-review"
                    or "question.voice-submit" when dispatched && !completed:
                    break;
                default:
                    return false;
            }
        }
        return completed;
    }

    private static bool IsUnconfirmedReply(ConversationMessage message) =>
        message is { Outcome: ModelTurnOutcome.Unknown, Reason: ModelTurnReason.ProviderOutcome,
            Execution.Selection.Provider: ModelProviderIdentity.Copilot, Request.Origin: RequestOrigin.LocalUi,
            Handoff: null, OriginalTextSource: null, Revision: 3 };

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
