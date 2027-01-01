using Kora.Core.Auditing;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Core.Tools;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ISessionAttentionStore, ISessionNoticeSource
{
    private static void MigratePresentation(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ValidateAuthority(connection);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT 1 FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
            WHERE json_extract(c.value,'$.Kind') IN ('presentation','automation','output-visible') LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("A prior schedule or presentation cannot be migrated as empty."); }
        Execute(connection, transaction, HostInteractionSchema.PresentationTable);
        Execute(connection, transaction, HostInteractionSchema.VisibleOutputTable);
        // Historical output has no viewport evidence. Establish an upgrade baseline, not a review.
        Execute(connection, transaction, """
            INSERT INTO session_visible_output(session_id,sequence)
            SELECT session_id,MAX(sequence) FROM conversation_messages
            WHERE json_type(payload,'$.AssistantResponse')='object' GROUP BY session_id;
            """);
        Execute(connection, transaction, AutomationTable);
    }

    private static AuthorityChange PresentationChange(ConversationPresentation state) =>
        Change("presentation", Id(state.RequestId), state.Revision, HostInteractionCodec.Encode(state));

    private static void ValidatePresentationAudit(AuthorityAudit audit)
    {
        var change = Same(audit.Audit.ActionId, "session.notice.change");
        var presentation = change || audit.Audit.ActionId is "session.notice.record" or "session.reply.delivery";
        if (!presentation && !audit.Changes.Any(row => Same(row.Kind, "presentation"))) { return; }
        if (!presentation || audit.RequestedAudit is null || audit.Request.InvocationId is not null
            || audit.Outcome is not null || audit.ApprovalId is not null || audit.QuestionId is not null
            || audit.RequestedGrantRevision is not null || audit.RequestedGrants is not null
            || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded
            || audit.Changes.Length != (change ? 2 : 1) || !Same(audit.Changes[0].Kind, "presentation")
            || !change && !Same(audit.Changes[0].Id, Id(audit.Request.RequestId))
            || change && (audit.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || !Same(audit.Changes[1].Kind, "task") || !Same(audit.Changes[1].Id, Id(audit.Request.TaskId))
                || audit.Changes[1].Revision != audit.IntentRevision.Value + 1))
        { throw new InvalidDataException("Message presentation cannot change task authority or grant permission."); }
    }

    private static ConversationPresentation ReadPresentation(SqliteConnection connection,
        HostId<RequestIdentity> request, HostId<SessionIdentity> session)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id,revision,payload,audit_sequence FROM conversation_presentation WHERE request_id=$id;";
        command.Parameters.AddWithValue("$id", Id(request));
        using var row = command.ExecuteReader();
        if (!row.Read()) { return new(request, session); }
        var state = HostInteractionCodec.Decode<ConversationPresentation>(row.GetString(2));
        state.Validate();
        if (state.SessionId != session || state.RequestId != request || !Same(Id(session), row.GetString(0))
            || state.Revision != row.GetInt64(1) || !Same(HostInteractionCodec.Encode(state), row.GetString(2)))
        { throw new InvalidDataException("The presentation has lost its exact message identity."); }
        ValidateRowAuthority(connection, row.GetInt64(3), PresentationChange(state));
        return state;
    }

    private static void ValidatePresentation(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT 1 FROM (
                SELECT json_extract(c.value,'$.Id') AS id, MAX(a.sequence) AS sequence
                FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                JOIN conversation_messages m ON m.request_id=json_extract(c.value,'$.Id')
                WHERE json_extract(c.value,'$.Kind')='presentation'
                GROUP BY json_extract(c.value,'$.Id')
            ) latest LEFT JOIN conversation_presentation p ON p.request_id=latest.id
            WHERE p.audit_sequence IS NULL OR p.audit_sequence<>latest.sequence LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("Committed message presentation metadata is missing or stale."); }
        command.CommandText = """
            SELECT p.request_id,m.session_id FROM conversation_presentation p
            JOIN conversation_messages m ON m.request_id=p.request_id;
            """;
        using var rows = command.ExecuteReader();
        while (rows.Read())
        { _ = ReadPresentation(connection, new(ParseId(rows.GetString(0))), new(ParseId(rows.GetString(1)))); }
    }

    public ValueTask<IReadOnlyList<SessionAttentionItem>> ReadAttentionAsync(CancellationToken token) =>
        new(Task.Run<IReadOnlyList<SessionAttentionItem>>(() =>
        {
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            using var transaction = connection.BeginTransaction();
            var result = new List<SessionAttentionItem>();
            foreach (var question in PendingQuestions(connection))
            {
                token.ThrowIfCancellationRequested();
                var key = question.Key;
                if (question.Status != QuestionStatus.Pending || question.ExpiresAt <= time.GetUtcNow()
                    || ReadRun(connection, key.Request.TaskId) != runId
                    || ReadTask(connection, key.Request.TaskId) is not { IsTerminal: false } task) { continue; }
                var session = RequireSession(connection, key.Request.SessionId).Authority;
                if (!session.IsActive || session.Generation != question.SessionGeneration) { continue; }
                var observed = Observe(connection, task, session);
                // Scheduled conversation waits deliberately have no interactive completion-notice authority.
                if (observed.CurrentSource && (observed.Question?.Key == key || observed.ConversationNotice?.Question == key
                    || Same(observed.Source, Kora.Core.Interaction.ConversationNotices.ConversationNoticeAuthority.Source)
                        && key.Request.IsWithinIntent(task.Request)))
                {
                    result.Add(new(new(session, ReadMetadata(connection, session.SessionId)),
                        key.QuestionId.Value, key.Revision.Value, SessionAttentionKind.Question)
                        { RequiresPermission = question.Proposal is not null });
                }
            }
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT m.request_id,m.session_id,m.revision,json_extract(m.payload,'$.Request.Origin'),
                    json_extract(m.payload,'$.Outcome') IS NOT NULL,json_type(m.payload,'$.AssistantResponse')='object',
                    coalesce(json_extract(r.payload,'$.Reviewed'),0),coalesce(r.revision,0)
                FROM conversation_messages m
                LEFT JOIN conversation_presentation p ON p.request_id=m.request_id
                LEFT JOIN conversation_answer_reviews r ON r.request_id=m.request_id
                WHERE p.request_id IS NOT NULL OR json_extract(m.payload,'$.Request.Origin')=$scheduled
                ORDER BY m.session_id,m.sequence DESC;
                """;
            command.Parameters.AddWithValue("$scheduled", (int)RequestOrigin.Scheduled);
            using var rows = command.ExecuteReader();
            SessionWorkspaceEntry? target = null;
            while (rows.Read())
            {
                token.ThrowIfCancellationRequested();
                HostId<SessionIdentity> session = new(ParseId(rows.GetString(1)));
                if (target?.Authority.SessionId != session)
                { target = new(RequireSession(connection, session).Authority, ReadMetadata(connection, session)); }
                var presentation = ReadPresentation(connection, new(ParseId(rows.GetString(0))), session);
                result.AddRange(presentation.Project(target, rows.GetInt64(2), rows.GetInt32(3) == (int)RequestOrigin.Scheduled,
                    rows.GetBoolean(4), !rows.IsDBNull(5) && rows.GetBoolean(5), rows.GetBoolean(6), rows.GetInt64(7), time.GetUtcNow()));
            }
            database.VerifyFiles();
            token.ThrowIfCancellationRequested();
            return result;
        }, token));

    private static IEnumerable<HostQuestionRecord> PendingQuestions(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT question_id,request_id,session_id,revision,payload,audit_sequence FROM host_questions
            WHERE json_extract(payload,'$.Status')=$pending ORDER BY question_id;
            """;
        command.Parameters.AddWithValue("$pending", (int)QuestionStatus.Pending);
        using var rows = command.ExecuteReader();
        while (rows.Read()) { yield return ReadQuestionRow(connection, rows); }
    }

    private (ConversationMessage Message, ConversationPresentation State) RequireAttention(
        SqliteConnection connection, SessionAttentionItem item)
    {
        var session = item.Target.Authority.SessionId;
        var request = new HostId<RequestIdentity>(item.ItemId);
        var message = ReadConversationMessage(connection, request);
        if (message is null || message.Request.SessionId != session || message.Revision != item.Revision
            || RequireSession(connection, session).Authority != item.Target.Authority
            || ReadMetadata(connection, session) != item.Target.Metadata)
        { throw new InvalidOperationException("The conversation or message changed. Refresh Sessions."); }
        var state = ReadPresentation(connection, request, session);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT request_id,revision,payload,audit_sequence FROM conversation_answer_reviews WHERE request_id=$id;";
        command.Parameters.AddWithValue("$id", Id(request));
        using var row = command.ExecuteReader();
        var review = row.Read() ? DecodeAnswerReview(connection, row, session) : null;
        if (!state.Project(item.Target, message.Revision, message.Request.Origin == RequestOrigin.Scheduled,
            message.Outcome is not null, message.HasAssistantResponse, review?.Reviewed == true,
            review?.Revision ?? 0, time.GetUtcNow()).Contains(item))
        { throw new InvalidOperationException("The notification changed. Refresh Sessions."); }
        return (message, state);
    }

    public ValueTask<SessionAttentionContent> ReadAttentionContentAsync(SessionAttentionItem item, CancellationToken token) =>
        new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            using var transaction = connection.BeginTransaction();
            var (message, state) = RequireAttention(connection, item);
            database.VerifyFiles();
            token.ThrowIfCancellationRequested();
            return item.Kind switch
            {
                SessionAttentionKind.Notice => new SessionAttentionContent(message.Request, state.Notice!),
                SessionAttentionKind.BlockedRun => new(message.Request, item.Summary, message),
                _ => new(message.Request, message.AssistantResponse!.Body),
            };
        }, token));

    public event Action<FreshSessionNotice>? NoticeRecorded;

    public async ValueTask<bool> RecordNoticeAsync(ModelTurnProvenance execution, HostRevision generation,
        string message, Func<bool> admitted, CancellationToken token)
    {
        FreshSessionNotice? fresh = null;
        var recorded = await RunHostMutationAsync(execution.Request, "session.notice.record", (connection, transaction, intent, audit) =>
        {
            var request = execution.Request;
            var session = RequireSession(connection, request.SessionId).Authority;
            var source = ReadConversationMessage(connection, request.RequestId);
            if (!NotifyUserTool.IsValid(message) || !admitted() || !session.IsActive || session.Generation != generation
                || source is not { Outcome: null } || source.Execution != execution || source.Generation != generation
                || intent.State != HostTaskState.DispatchRecorded || intent.Revision.Value != source.Revision
                || ReadRun(connection, request.TaskId) != runId)
            { throw new InvalidOperationException("A notification requires the original running conversation."); }
            var state = ReadPresentation(connection, request.RequestId, request.SessionId);
            if (state.Notice is not null) { return Same(state.Notice, message); }
            WritePresentation(connection, transaction, intent, audit, state with { Notice = message, Revision = 1 },
                recoveryStep: RecoveryStep.BeforeEffect);
            fresh = new(request, generation, time.GetUtcNow(), message);
            return true;
        }, token, admitted, requireIdle: false).ConfigureAwait(false);
        if (fresh is not null) { NoticeRecorded?.Invoke(fresh); }
        return recorded;
    }

    public Task StartNoticeSpeechAsync(FreshSessionNotice notice, Func<bool> admitted, Action start, CancellationToken token) =>
        Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            using var transaction = connection.BeginTransaction();
            var request = notice.Request;
            var session = RequireSession(connection, request.SessionId).Authority;
            var message = ReadConversationMessage(connection, request.RequestId);
            var state = ReadPresentation(connection, request.RequestId, request.SessionId);
            database.VerifyFiles();
            token.ThrowIfCancellationRequested();
            if (!session.IsActive || session.Generation != notice.Generation || message?.Request != request
                || message.Generation != notice.Generation || ReadRun(connection, request.TaskId) != runId
                || state.NoticeDismissed || state.NoticeUntil is not null || !Same(state.Notice ?? string.Empty, notice.Text)
                || !admitted())
            { throw new OperationCanceledException("The new notification is no longer eligible for playback.", token); }
            start();
        }, token);

    public ValueTask RecordDeliveryAsync(ConversationMessage message, ReplyDelivery delivery, CancellationToken token) =>
        new(Task.Run(() =>
        {
            var request = message.Request;
            RequireLive(request);
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            RequireValidatedAuthority(connection);
            using var transaction = connection.BeginTransaction();
            if (!message.HasAssistantResponse || message != ReadConversationMessage(connection, request.RequestId)
                || ReadTask(connection, request.TaskId) is not { State: HostTaskState.Succeeded } task
                || task.Request != request || ReadRun(connection, request.TaskId) != runId
                || RequireSession(connection, request.SessionId).Authority.Generation != message.Generation)
            { throw new InvalidOperationException("The completed reply changed before delivery could be recorded."); }
            var state = ReadPresentation(connection, request.RequestId, request.SessionId);
            var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
                "session.reply.delivery", SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.System, Id(request.TaskId));
            using var activity = HostActivity.BeginAudit(request, audit);
            try
            {
                var next = state with { Delivery = delivery, Revision = checked(state.Revision + 1) };
                var sequence = WritePresentation(connection, transaction, task, audit, next);
                Commit(transaction, request, token);
                IssueDeliveryCommit(message, IssuedCommit(request, message.Generation, checked((int)next.Revision), sequence,
                    [PresentationChange(next)]));
                activity.Complete(HostOperationOutcome.Completed);
            }
            catch { activity.Complete(HostOperationOutcome.Failed); throw; }
        }, token));

    public ValueTask<bool> ChangeAttentionAsync(HostRequest control, SessionAttentionItem item, SessionAttentionAction action,
        Func<bool> admitted, CancellationToken token) =>
        RunHostMutationAsync(control, "session.notice.change", (connection, transaction, intent, audit) =>
        {
            RequireFreshMetadataIntent(intent);
            if (control.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || control.InvocationId is not null || control.SessionId != item.Target.Authority.SessionId || !admitted())
            { throw new InvalidOperationException("A notification choice requires private input in the same session."); }
            var (_, state) = RequireAttention(connection, item);
            var terminal = intent.Next(HostTaskState.Succeeded);
            WritePresentation(connection, transaction, intent, audit, state.Change(item, action, time.GetUtcNow()), terminal);
            WindowsSqliteHostTaskStore.WriteTask(connection, transaction, terminal);
            return true;
        }, token, admitted, requireIdle: false);

    private long WritePresentation(SqliteConnection connection, SqliteTransaction transaction, HostTaskRecord task,
        SecurityAuditEvent audit, ConversationPresentation state, HostTaskRecord? terminal = null,
        RecoveryStep recoveryStep = RecoveryStep.Other)
    {
        state.Validate();
        var change = PresentationChange(state);
        var sequence = AppendAudit(connection, transaction, task, RequireSession(connection, state.SessionId).Authority,
            audit, changes: terminal is null ? [change] : [change, TaskChange(terminal)],
            requestedAudit: ConversationRequestedAudit(audit), recoveryStep: recoveryStep);
        Execute(connection, transaction, """
            INSERT INTO conversation_presentation VALUES($request,$session,$revision,$payload,$audit)
            ON CONFLICT(request_id) DO UPDATE SET revision=excluded.revision,payload=excluded.payload,
                audit_sequence=excluded.audit_sequence;
            """, ("$request", Id(state.RequestId)), ("$session", Id(state.SessionId)),
            ("$revision", state.Revision), ("$payload", HostInteractionCodec.Encode(state)), ("$audit", sequence));
        MarkSessionListChanged();
        return sequence;
    }
}
