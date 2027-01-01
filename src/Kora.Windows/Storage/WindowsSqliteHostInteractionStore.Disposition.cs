using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    public ValueTask<SessionDispositionPreview> PreviewStopAndDeleteAsync(SessionWorkspaceEntry session,
        ConversationCancellationTarget running, CancellationToken cancellationToken) =>
        new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            var target = RequireDispositionTarget(connection, session.Authority.SessionId,
                session.Authority.Generation, session.Metadata?.Revision.Value ?? 0);
            if (target != session || !target.Authority.IsActive || running.Request.SessionId != target.Authority.SessionId
                || running.Generation != target.Authority.Generation)
            { throw new InvalidOperationException("Review requires the exact Active conversation and running task."); }
            var message = ReadConversationMessage(connection, running.Request.RequestId)
                ?? throw new InvalidDataException("The running original conversation is unavailable.");
            var task = ReadTask(connection, running.Request.TaskId);
            var dispatched = message.Revision == 2 && message.Outcome is null
                && task?.State == HostTaskState.DispatchRecorded && task.Revision == running.TaskRevision;
            var stopped = message.Revision == 3 && message.Outcome == ModelTurnOutcome.Cancelled
                && message.Reason == ModelTurnReason.CallerCancelled && message.AssistantResponse is null
                && task?.State == HostTaskState.Unknown && task.Revision.Value == running.TaskRevision.Value + 1;
            if (message.Request != running.Request || message.Generation != running.Generation
                || message.Execution is null || task?.Request != running.Request
                || !(dispatched || stopped) || ReadRun(connection, running.Request.TaskId) != runId)
            { throw new InvalidOperationException("The reviewed running task is no longer the exact current execution."); }
            RequireDispositionIdle(connection, target.Authority.SessionId, null, running.Request.TaskId, WorkHoldCheck.ReviewedDeletion);
            var original = message with { Revision = 2, Outcome = null, Reason = null };
            var usage = ReadModelUsage(connection, target.Authority.SessionId, cancellationToken)
                .SingleOrDefault(value => value.Provenance.Turn == original.Execution!.Turn);
            var settlement = ReadAttemptSettlement(connection, running.Request.RequestId);
            var preview = DescribeDisposition(connection, target, null, Guid.NewGuid(),
                new(running, original)
                {
                    ModelUsage = usage, PendingModelUsage = usage is null,
                    AttemptSettlement = settlement, PendingAttemptSettlement = settlement is null, Run = runId,
                });
            database.VerifyFiles();
            cancellationToken.ThrowIfCancellationRequested();
            return preview;
        }, cancellationToken));

    public async ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session,
        HostRevision expectedGeneration, long expectedMetadataRevision, CancellationToken cancellationToken)
    {
        await WithdrawDetailsOffersAsync(session, expectedGeneration, cancellationToken).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            var target = RequireDispositionTarget(connection, session, expectedGeneration, expectedMetadataRevision);
            RequireDispositionIdle(connection, session, null, check: WorkHoldCheck.ReviewedDeletion);
            var preview = DescribeDisposition(connection, target, null, Guid.NewGuid());
            database.VerifyFiles();
            cancellationToken.ThrowIfCancellationRequested();
            return preview;
        }, cancellationToken).ConfigureAwait(false);
    }

    public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview,
        Func<bool> canControl, CancellationToken cancellationToken) =>
        DisposeSessionAsync(request, preview, canControl, null, cancellationToken);

    private async ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview,
        Func<bool> canControl, SessionRetentionApplyReview? retentionReview, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentNullException.ThrowIfNull(canControl);
        var check = retentionReview is null ? WorkHoldCheck.ReviewedDeletion : WorkHoldCheck.Ordinary;
        var receipt = await RunHostMutationAsync(request, "session.disposition", (connection, transaction, intent, audit) =>
        {
            RequireFreshMetadataIntent(intent);
            if (retentionReview is not null)
            { ApplyReviewedRetentionPolicy(connection, transaction, intent, audit, retentionReview); }
            if (request.SessionId != preview.Session.Authority.SessionId)
            {
                throw new InvalidOperationException("Disposition requires the exact previewed session ID.");
            }
            var target = RequireDispositionTarget(connection, request.SessionId, preview.Session.Authority.Generation,
                preview.Session.Metadata?.Revision.Value ?? 0);
            if (preview.StoppedWork is { } stopped)
            {
                var message = ReadConversationMessage(connection, stopped.Target.Request.RequestId);
                var task = ReadTask(connection, stopped.Target.Request.TaskId);
                var expected = stopped.Message with
                { Revision = 3, Outcome = ModelTurnOutcome.Cancelled, Reason = ModelTurnReason.CallerCancelled };
                if (message != expected || task?.Request != stopped.Target.Request
                    || task.Revision.Value != stopped.Target.TaskRevision.Value + 1
                    || task.State != expected.ExpectedTaskState || ReadRun(connection, task.Request.TaskId) != runId)
                { throw new InvalidOperationException("Only the reviewed, physically joined cancellation may be disposed. Review again."); }
                var usage = ReadModelUsage(connection, request.SessionId, cancellationToken)
                    .SingleOrDefault(value => value.Provenance.Turn == expected.Execution!.Turn);
                if (stopped.PendingModelUsage && stopped.ModelUsage is not null
                    || usage is null || usage.Provenance != expected.Execution
                    || !stopped.PendingModelUsage && usage != stopped.ModelUsage)
                { throw new InvalidOperationException("The inventoried original terminal model usage is absent or changed. Review again."); }
            }
            RequireDispositionIdle(connection, request.SessionId, request.TaskId, preview.StoppedWork?.Target.Request.TaskId, check);
            if (preview.ConfirmationId == Guid.Empty
                || retentionReview is null
                    && preview != DescribeDisposition(connection, target, request.TaskId, preview.ConfirmationId, preview.StoppedWork))
            {
                throw new InvalidOperationException("Session records changed after preview. Obtain a fresh preview and confirmation.");
            }
            var removed = new WorkSessionAuthorization(request.SessionId,
                new(checked(target.Authority.Generation.Value + 1)), false);
            var completed = intent.Next(HostTaskState.Succeeded);
            var memories = MemoryInvalidations(connection, request.SessionId);
            var attachments = AttachmentInvalidation(connection, request.SessionId);
            database.RequireEmptyArtifactInventory();
            Execute(connection, transaction, "PRAGMA secure_delete=ON; PRAGMA journal_size_limit=0;");
            var sequence = AppendAudit(connection, transaction, intent, removed, audit,
                changes: [SessionChange(removed, 2), TaskChange(completed), .. memories.Select(MemoryChange), .. attachments,
                    .. KnowledgeSourceBindingInvalidation(connection, request.SessionId)]);
            RevokeKnowledgeSourceBinding(connection, transaction, request.SessionId, sequence);
            RevokeAttachment(connection, transaction, request.SessionId, sequence);
            WriteSession(connection, transaction, removed, 2, sequence);
            foreach (var memory in memories) { WriteMemory(connection, transaction, memory, sequence); }
            WindowsSqliteHostTaskStore.WriteTask(connection, transaction, completed);
            if (retentionReview is not null)
            { CompleteRetentionApplication(connection, transaction, intent, removed, audit); }
            SessionHistoryPersistence.Redact(connection, transaction, request.SessionId);
            RemoveConversation(connection, transaction, request.SessionId);
            RemoveCurrentAuthority(connection, transaction, request.SessionId);
            Execute(connection, transaction, """
                DELETE FROM session_screenshots WHERE session_id=$id;
                DELETE FROM session_model_usage WHERE session_id=$id;
                DELETE FROM host_task_waits WHERE task_id IN (SELECT task_id FROM host_tasks WHERE session_id=$id);
                DELETE FROM host_observations WHERE session_id=$id;
                DELETE FROM host_questions WHERE session_id=$id;
                DELETE FROM scoped_grants WHERE session_id=$id;
                DELETE FROM session_metadata WHERE session_id=$id;
                DELETE FROM session_provider_profile WHERE session_id=$id;
                DELETE FROM session_provider_baseline WHERE session_id=$id;
                """, ("$id", Id(request.SessionId)));
            return new SessionDispositionReceipt(request.SessionId, removed.Generation, preview);
        }, cancellationToken, canControl, requireIdle: preview.StoppedWork is null,
            check: check).ConfigureAwait(false);
        try
        {
            await Task.Run(() =>
            {
                using var lease = database.AcquireReadLease(CancellationToken.None);
                database.ClearCommittedJournal();
                database.RequireEmptyArtifactInventory();
                using (var connection = Open(created: false, CancellationToken.None))
                {
                    RebuildRetiredContent(connection);
                }
                database.ClearCommittedJournal();
                database.RequireEmptyArtifactInventory();
            }, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or SqliteException)
        {
            throw new IOException("Session disposition committed, but owned-copy removal acceptance is unconfirmed. "
                + "Inspect durable authority and storage recovery before any fresh review; do not infer rollback or retry automatically.", exception);
        }
        return receipt;
    }

    private static void RebuildRetiredContent(SqliteConnection connection)
    {
        // secure_delete cannot retroactively clear earlier free space. Open keeps the rebuild in memory.
        // Revocation has committed; caller cancellation cannot imply rollback or interrupt copy acceptance.
        RestrictedSqliteDatabase.ResetProgressBudget(connection, CancellationToken.None);
        using var cleanup = connection.CreateCommand();
        cleanup.CommandText = "PRAGMA secure_delete=ON; PRAGMA journal_size_limit=0; VACUUM;";
        cleanup.ExecuteNonQuery();
    }

    private static SessionDispositionPreview DescribeDisposition(SqliteConnection connection,
        SessionWorkspaceEntry target, HostId<TaskIdentity>? control, Guid confirmation, SessionStoppedWorkReview? stopped = null)
        => DescribeDispositionInventory(connection, target, confirmation,
            DispositionRevision(connection, target.Authority.SessionId, control, stopped), stopped?.Target.Request.RequestId) with
        { StoppedWork = stopped };

    private static SessionDispositionPreview DescribeDispositionInventory(SqliteConnection connection,
        SessionWorkspaceEntry target, Guid confirmation, string revision, HostId<RequestIdentity>? stoppedRequest = null)
    {
        var session = target.Authority.SessionId;
        using var screenshots = connection.CreateCommand();
        screenshots.CommandText = "SELECT count(*) FROM session_screenshots WHERE session_id=$id AND request_id<>$stopped;";
        screenshots.Parameters.AddWithValue("$id", Id(session));
        screenshots.Parameters.AddWithValue("$stopped", stoppedRequest is { } stopped ? Id(stopped) : string.Empty);
        return new(confirmation, target, revision,
            CountDispositionRows(connection, "host_questions", session), CountDispositionRows(connection, "scoped_grants", session),
            CountDispositionRows(connection, "host_observations", session), CountDispositionRows(connection, "host_task_waits", session))
        {
            Attachments = ReadAttachmentRow(connection, session)?.Attachment is null ? 0 : 1,
            KnowledgeSourceBindings = ReadKnowledgeSourceBindingRow(connection, session)?.Binding is null ? 0 : 1,
            ProviderProfiles = CountDispositionRows(connection, "session_provider_profile", session),
            ConversationMessages = CountDispositionRows(connection, "conversation_messages", session),
            KoraEntries = CountDispositionRows(connection, "conversation_kora_entries", session),
            SavedConversationDrafts = CountDispositionRows(connection, "conversation_drafts", session),
            Screenshots = (long)(screenshots.ExecuteScalar() ?? throw new InvalidDataException("Disposition screenshot count is unavailable.")),
        };
    }

    private static SessionWorkspaceEntry RequireDispositionTarget(SqliteConnection connection,
        HostId<SessionIdentity> session, HostRevision generation, long metadataRevision)
    {
        var row = RequireSession(connection, session);
        var metadata = ReadMetadata(connection, session);
        if (row.State == 2 || row.Authority.Generation != generation || (metadata?.Revision.Value ?? 0) != metadataRevision)
        {
            throw new InvalidOperationException("The exact session generation or metadata revision conflicts. Refresh before previewing.");
        }
        return new(row.Authority, metadata);
    }

    private void RequireDispositionIdle(SqliteConnection connection, HostId<SessionIdentity> session,
        HostId<TaskIdentity>? control, HostId<TaskIdentity>? reviewedReplacementIntent = null,
        WorkHoldCheck check = WorkHoldCheck.Ordinary)
    {
        if (HasWorkHold(connection, session, control, reviewedReplacementIntent, check))
        {
            throw new InvalidOperationException(check == WorkHoldCheck.ExplicitLifecycle
                ? "Session lifecycle is blocked by unresolved work or questions."
                : "Disposition is blocked by live, unresolved or Unknown work/questions. No work was abandoned.");
        }
    }

    private bool HasWorkHold(SqliteConnection connection, HostId<SessionIdentity> session,
        HostId<TaskIdentity>? control, HostId<TaskIdentity>? reviewedReplacementIntent, WorkHoldCheck check)
    {
        if (check != WorkHoldCheck.Ordinary && liveControlSessions.Contains(session)) { return true; }
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT task_id FROM host_tasks WHERE session_id=$id AND state IN (0,1,7) AND task_id<>$control
                AND task_id<>$replacement
            ORDER BY task_id;
            """;
        command.Parameters.AddWithValue("$id", Id(session));
        command.Parameters.AddWithValue("$control", control is { } task ? Id(task) : string.Empty);
        command.Parameters.AddWithValue("$replacement", reviewedReplacementIntent is { } replacement ? Id(replacement) : string.Empty);
        var blockers = new List<HostId<TaskIdentity>>();
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read()) { blockers.Add(new(ParseId(rows.GetString(0)))); }
        }
        foreach (var question in ReadQuestions(connection, session).Where(q => q.Status == QuestionStatus.Pending))
        {
            if (check is not (WorkHoldCheck.ExplicitLifecycle or WorkHoldCheck.ReviewedDeletion)
                || question.SessionGeneration != RequireSession(connection, session).Authority.Generation)
            { return true; }
            var owner = ReadTask(connection, question.Key.Request.TaskId);
            if (owner is null || !question.Key.Request.IsWithinIntent(owner.Request)) { return true; }
            if (owner.IsTerminal) { continue; } // Unknown owners still need exact settlement below.
            if (check == WorkHoldCheck.ReviewedDeletion && control is not null || question.DetailsOffer is null
                || owner.State != HostTaskState.IntentRecorded || owner.Request != question.Key.Request
                || !blockers.Remove(owner.Request.TaskId))
            { return true; }
        }
        return blockers.Any(id => ConversationTaskBlocks(connection, ReadTask(connection, id)!, check: check));
    }

    private static long CountDispositionRows(SqliteConnection connection, string table, HostId<SessionIdentity> session)
    {
        using var command = connection.CreateCommand();
        command.CommandText = string.Equals(table, "host_task_waits", StringComparison.Ordinal)
            ? "SELECT count(*) FROM host_task_waits WHERE task_id IN (SELECT task_id FROM host_tasks WHERE session_id=$id);"
            : "SELECT count(*) FROM " + table + " WHERE session_id=$id;";
        command.Parameters.AddWithValue("$id", Id(session));
        return (long)(command.ExecuteScalar() ?? throw new InvalidDataException("Disposition row count is unavailable."));
    }

    private static string DispositionRevision(SqliteConnection connection, HostId<SessionIdentity> session,
        HostId<TaskIdentity>? control, SessionStoppedWorkReview? stopped = null)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var terminalUsage = stopped is { PendingModelUsage: true, ModelUsage: null };
        var terminalSettlement = stopped is { PendingAttemptSettlement: true, AttemptSettlement: null };
        if (stopped is not null)
        {
            var settlement = ReadAttemptSettlement(connection, stopped.Target.Request.RequestId);
            if (stopped.Run == Guid.Empty || ReadRun(connection, stopped.Target.Request.TaskId) != stopped.Run
                || stopped.PendingAttemptSettlement && stopped.AttemptSettlement is not null
                || settlement is not null && (settlement.Execution != stopped.Message.Execution
                    || settlement.Generation != stopped.Target.Generation || settlement.Run != stopped.Run
                    || settlement.TerminalRevision.Value != stopped.Target.TaskRevision.Value + 1)
                || !terminalSettlement && settlement != stopped.AttemptSettlement)
            { throw new InvalidOperationException("The reviewed original turn's settlement changed. Review again."); }
            if (terminalSettlement)
            {
                Append("reviewed-terminal-attempt-settlement");
                Append(HostInteractionCodec.Encode(stopped.Message.Execution));
                Append(stopped.Target.Generation.Value.ToString(CultureInfo.InvariantCulture));
                Append((stopped.Target.TaskRevision.Value + 1).ToString(CultureInfo.InvariantCulture));
                Append(stopped.Run.ToString("D"));
            }
            var usage = ReadModelUsage(connection, session, CancellationToken.None)
                .SingleOrDefault(value => value.Provenance.Turn == stopped.Message.Execution!.Turn);
            if (usage is not null && usage.Provenance != stopped.Message.Execution
                || stopped.ModelUsage is not null && usage != stopped.ModelUsage)
            { throw new InvalidOperationException("The reviewed original turn's model usage changed. Review again."); }
            // The running review inventories one not-yet-observed terminal sample, not arbitrary new usage.
            // Existing samples remain exact; shared usage validation binds any new sample to its audited source.
            if (terminalUsage)
            {
                Append("reviewed-terminal-model-usage");
                Append(HostInteractionCodec.Encode(stopped.Message.Execution));
            }
        }
        // Length framing covers exact live records and all task transitions, not a UI page or global audit head.
        foreach (var query in new[]
        {
            "SELECT * FROM work_sessions WHERE session_id=$id ORDER BY session_id;",
            "SELECT * FROM session_metadata WHERE session_id=$id ORDER BY session_id;",
            "SELECT * FROM host_observations WHERE session_id=$id ORDER BY request_id;",
            "SELECT * FROM host_questions WHERE session_id=$id ORDER BY question_id;",
            "SELECT * FROM scoped_grants WHERE session_id=$id ORDER BY approval_id;",
            "SELECT * FROM session_permission WHERE session_id=$id ORDER BY session_id;",
            "SELECT * FROM session_admissions WHERE session_id=$id ORDER BY admission_id;",
            "SELECT * FROM reviewed_memory WHERE session_id=$id ORDER BY memory_id;",
            "SELECT * FROM session_file WHERE session_id=$id ORDER BY session_id;",
            "SELECT * FROM session_knowledge_source WHERE session_id=$id ORDER BY session_id;",
            "SELECT * FROM session_provider_profile WHERE session_id=$id ORDER BY session_id;",
            "SELECT * FROM session_provider_baseline WHERE session_id=$id ORDER BY session_id;",
            "SELECT * FROM session_provider_state WHERE session_id=$id;",
            "SELECT * FROM session_metadata_source WHERE session_id=$id;",
            "SELECT * FROM host_control_sessions WHERE session_id=$id;",
            "SELECT c.* FROM task_original_control c JOIN host_tasks t USING(task_id) WHERE t.session_id=$id ORDER BY c.task_id;",
            "SELECT * FROM conversation_drafts WHERE session_id=$id ORDER BY session_id;",
            "SELECT * FROM conversation_answer_reviews WHERE session_id=$id ORDER BY request_id;",
            "SELECT * FROM conversation_presentation WHERE session_id=$id ORDER BY request_id;",
            "SELECT * FROM session_visible_output WHERE session_id=$id;",
            "SELECT * FROM session_model_usage WHERE session_id=$id AND turn_id<>$terminalUsageTurn ORDER BY turn_id;",
            // Digest-bound metadata only; the running reviewed turn's own screenshots are removed with it.
            """
            SELECT screenshot_id,session_id,request_id,task_id,generation,audit_sequence,captured_at,image_index,label,width,height,digest
            FROM session_screenshots WHERE session_id=$id AND request_id<>$stoppedRequest ORDER BY screenshot_id;
            """,
            "SELECT * FROM conversation_messages WHERE session_id=$id AND request_id<>$stoppedRequest ORDER BY sequence;",
            "SELECT * FROM conversation_recovery_state WHERE session_id=$id AND request_id<>$stoppedRequest ORDER BY request_id;",
            "SELECT * FROM conversation_kora_entries WHERE session_id=$id ORDER BY sequence;",
            "SELECT * FROM conversation_retry_links WHERE session_id=$id ORDER BY request_id;",
            "SELECT * FROM conversation_attempt_settlements WHERE session_id=$id AND request_id<>$terminalSettlementRequest ORDER BY request_id;",
            "SELECT * FROM session_queue WHERE session_id=$id ORDER BY task_id;",
            "SELECT * FROM session_queue_order WHERE session_id=$id ORDER BY order_id;",
            "SELECT * FROM host_tasks WHERE session_id=$id AND task_id<>$control AND task_id<>$stoppedTask ORDER BY task_id;",
            """
            SELECT * FROM session_history WHERE session_id=$id
                AND (json_extract(projection,'$.TaskId') IS NULL OR json_extract(projection,'$.TaskId')<>$control)
                AND NOT (coalesce(json_extract(projection,'$.TaskId'),'')=$stoppedTask AND $stoppedTask<>''
                    AND json_extract(projection,'$.Kind')=$taskKind
                    AND json_extract(projection,'$.SourceRevision')=$stoppedRevision
                    AND json_extract(projection,'$.TaskState')=$unknownState)
                ORDER BY sequence;
            """,
            "SELECT w.* FROM host_task_waits w JOIN host_tasks t ON t.task_id=w.task_id WHERE t.session_id=$id ORDER BY w.task_id;",
        })
        {
            Append(query);
            using var command = connection.CreateCommand();
            command.CommandText = query;
            command.Parameters.AddWithValue("$id", Id(session));
            command.Parameters.AddWithValue("$control", control is { } task ? Id(task) : string.Empty);
            command.Parameters.AddWithValue("$stoppedTask", stopped is null ? string.Empty : Id(stopped.Target.Request.TaskId));
            command.Parameters.AddWithValue("$stoppedRequest", stopped is null ? string.Empty : Id(stopped.Target.Request.RequestId));
            command.Parameters.AddWithValue("$terminalSettlementRequest", terminalSettlement
                ? Id(stopped!.Target.Request.RequestId) : string.Empty);
            command.Parameters.AddWithValue("$terminalUsageTurn", terminalUsage
                ? Id(stopped!.Message.Execution!.Turn) : string.Empty);
            command.Parameters.AddWithValue("$taskKind", (int)SessionHistoryKind.Task);
            command.Parameters.AddWithValue("$stoppedRevision", stopped is null ? 0 : stopped.Target.TaskRevision.Value + 1);
            command.Parameters.AddWithValue("$unknownState", (int)HostTaskState.Unknown);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                Append("row");
                for (var index = 0; index < reader.FieldCount; index++)
                {
                    Append(reader.IsDBNull(index) ? "null" : "value");
                    Append(Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture) ?? string.Empty);
                }
            }
        }
        return Convert.ToHexString(hash.GetHashAndReset());

        void Append(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            hash.AppendData(Encoding.ASCII.GetBytes(bytes.Length.ToString(CultureInfo.InvariantCulture) + ":"));
            hash.AppendData(bytes);
        }
    }
}