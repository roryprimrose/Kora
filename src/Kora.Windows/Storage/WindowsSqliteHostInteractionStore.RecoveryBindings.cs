using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IConversationRecoveryStore
{
    // These facts can justify managing a closed local owner, never retrying a request.
    private enum RecoveryPhase { Open, Blocked, Ended, Recovered, EffectPossible }
    private enum RecoveryStep { Other, Submit, RestrictedSubmit, Dispatch, RootQuestion, Answer, Recover, Close, BeforeEffect }

    private sealed record RecoveryBinding(ConversationMessageReference Message, Guid Run,
        ModelTurnProvenance? Execution, ImmutableArray<HostRequest> Peers, RecoveryPhase Phase);

    private sealed record RecoveryWrite(string Payload, string Digest)
    {
        internal static readonly RecoveryWrite Remove = new(string.Empty, string.Empty);

        internal static RecoveryWrite Save(RecoveryBinding value)
        {
            var payload = HostInteractionCodec.Encode(value);
            return new(payload, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(payload))));
        }
    }

    private void MigrateConversationRecovery(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateAuthority(connection);
        token.ThrowIfCancellationRequested();
        // There is no trustworthy old equivalent of the independent peer set or the pre-effect fence.
        Execute(connection, transaction, HostInteractionSchema.ConversationRecoveryTable);
        checkpoint?.BeforeCommit(connection, transaction);
        ValidateRecoveryBindings(connection);
    }

    public async ValueTask DisqualifyRecoveryAsync(ModelTurnProvenance execution, HostRevision generation,
        Func<bool> admitted, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(execution);
        ArgumentNullException.ThrowIfNull(admitted);
        var request = HostActivity.RequireCurrent().Request;
        if (!request.IsWithinIntent(execution.Request) || execution.Request.InvocationId is not null)
        { throw new InvalidOperationException("Only the live execution or its exact child may mark a possible effect."); }
        Func<bool>? marked = null;
        await RunHostMutationAsync(request, "conversation.effect-fence", (connection, transaction, intent, audit) =>
        {
            var session = RequireSession(connection, request.SessionId).Authority;
            var binding = ReadRecoveryBinding(connection, request.RequestId);
            var message = ReadConversationMessage(connection, request.RequestId);
            if (!admitted() || !session.IsActive || session.Generation != generation
                || intent.Request != execution.Request || intent.State != HostTaskState.DispatchRecorded || intent.Revision.Value != 2
                || message?.Execution != execution || message.Generation != generation || message.Outcome is not null
                || binding is null || binding.Execution != execution || binding.Message != ConversationMessageReference.From(message)
                || binding.Run != runId || ReadRun(connection, request.TaskId) != runId
                || ObserveConversationTask(connection, intent, session)?.CurrentSource != true)
            { throw new InvalidOperationException("The exact active turn cannot record an effect boundary."); }

            AppendAudit(connection, transaction, intent, session, audit, recoveryStep: RecoveryStep.BeforeEffect);
            marked = () => ReadRecoveryBinding(connection, request.RequestId) is { Phase: RecoveryPhase.EffectPossible } current
                && current.Execution == execution && current.Run == runId && current.Message == binding.Message
                && RequireSession(connection, request.SessionId).Authority == session && ReadTask(connection, request.TaskId) == intent
                && ReadRun(connection, request.TaskId) == runId;
            return true;
        }, token, () => admitted() && marked?.Invoke() == true, requireIdle: false).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!admitted()) { throw new InvalidOperationException("The turn retired while recording its effect boundary."); }
    }

    private RecoveryWrite? PrepareRecoveryWrite(SqliteConnection connection, HostTaskRecord intent,
        HostRequest request, RecoveryStep step, ConversationMessage? message, ConversationContinuation? continuation)
    {
        if (step is RecoveryStep.Submit or RecoveryStep.RestrictedSubmit)
        {
            if (message is not { Revision: 1, Outcome: null, Execution: null } || message.Request != request
                || intent.Request != request || ReadRun(connection, request.TaskId) != runId)
            { throw new InvalidDataException("The submission lacks its exact task and run."); }
            return RecoveryWrite.Save(new(ConversationMessageReference.From(message), runId, null,
                continuation is null ? [] : [.. continuation.Unconfirmed.Keys.OrderBy(key => key.RequestId.Value)],
                step == RecoveryStep.Submit ? RecoveryPhase.Open : RecoveryPhase.Blocked));
        }

        var previous = ReadRecoveryBinding(connection, intent.Request.RequestId);
        if (previous is null || previous.Message.Request != intent.Request)
        {
            if (step is RecoveryStep.Dispatch or RecoveryStep.BeforeEffect)
            { throw new InvalidOperationException("The submitted request has no current recovery binding."); }
            return null;
        }
        if (step == RecoveryStep.Close) { return RecoveryWrite.Remove; }
        if (step == RecoveryStep.BeforeEffect)
        { return RecoveryWrite.Save(previous with { Phase = RecoveryPhase.EffectPossible }); }
        if (step is RecoveryStep.Other or RecoveryStep.RootQuestion)
        {
            if (step == RecoveryStep.RootQuestion && request == intent.Request && previous.Message.Revision == 2)
            { return null; }
            if (previous.Phase is RecoveryPhase.Blocked or RecoveryPhase.EffectPossible) { return null; }
            return RecoveryWrite.Save(previous with { Phase = RecoveryPhase.Blocked });
        }
        if (message is null || message.Request != request || request != intent.Request
            || message.Revision != previous.Message.Revision + 1 || message.Generation != previous.Message.Generation
            || message.Sequence != previous.Message.Sequence || ReadRun(connection, request.TaskId) != previous.Run)
        { throw new InvalidDataException("The recovery transition lost its original message, task or run."); }
        var next = previous with { Message = ConversationMessageReference.From(message), Execution = message.Execution };
        if (step == RecoveryStep.Dispatch)
        {
            if (previous.Run != runId || message.Revision != 2 || message.Execution is null)
            { throw new InvalidOperationException("Only this run's exact submission may start execution."); }
            return RecoveryWrite.Save(next);
        }
        if (previous.Phase != RecoveryPhase.Open || previous.Message.Revision != 2 || previous.Execution != message.Execution)
        { return RecoveryWrite.Remove; }
        if (step == RecoveryStep.Answer && message.Outcome is ModelTurnOutcome.TimedOut or ModelTurnOutcome.Cancelled)
        { return RecoveryWrite.Save(next with { Phase = RecoveryPhase.Ended }); }
        if (step == RecoveryStep.Recover && previous.Run != runId && IsUnconfirmedReply(message))
        { return RecoveryWrite.Save(next with { Phase = RecoveryPhase.Recovered }); }
        return RecoveryWrite.Remove;
    }

    private static void WriteRecoveryBinding(SqliteConnection connection, SqliteTransaction transaction,
        HostRequest request, long sequence, RecoveryWrite change)
    {
        var count = change == RecoveryWrite.Remove
            ? Execute(connection, transaction, """
                DELETE FROM conversation_recovery_state WHERE request_id=$id AND session_id=$session;
                """, ("$id", Id(request.RequestId)), ("$session", Id(request.SessionId)))
            : Execute(connection, transaction, """
                INSERT INTO conversation_recovery_state VALUES($id,$session,$payload,$digest,$sequence)
                ON CONFLICT(request_id) DO UPDATE SET payload=excluded.payload,digest=excluded.digest,
                    audit_sequence=excluded.audit_sequence WHERE session_id=excluded.session_id;
                """, ("$id", Id(request.RequestId)), ("$session", Id(request.SessionId)),
                ("$payload", change.Payload), ("$digest", change.Digest), ("$sequence", sequence));
        if (count != 1) { throw new InvalidDataException("The conversation recovery binding changed during commit."); }
    }

    private static RecoveryBinding? ReadRecoveryBinding(SqliteConnection connection, HostId<RequestIdentity> id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id,payload,digest FROM conversation_recovery_state WHERE request_id=$id;";
        command.Parameters.AddWithValue("$id", Id(id));
        using var row = command.ExecuteReader();
        if (!row.Read()) { return null; }
        var payload = row.GetString(1);
        var value = HostInteractionCodec.Decode<RecoveryBinding>(payload);
        if (value.Message is null || value.Peers.IsDefault || value.Run == Guid.Empty || !Enum.IsDefined(value.Phase))
        { throw new InvalidDataException("The conversation recovery binding is incomplete."); }
        value.Message.Validate();
        var owner = value.Message.Request;
        var canonical = RecoveryWrite.Save(value);
        if (owner.RequestId != id || !Same(Id(owner.SessionId), row.GetString(0))
            || !Same(canonical.Payload, payload) || !Same(canonical.Digest, row.GetString(2))
            || value.Peers.Length >= value.Message.Sequence
            || value.Peers.Any(peer => peer is null || peer.SessionId != owner.SessionId || peer == owner
                || peer.Origin != RequestOrigin.LocalUi || peer.InvocationId is not null)
            || value.Peers.Distinct().Count() != value.Peers.Length)
        { throw new InvalidDataException("The recovery binding differs from its exact request, session or peers."); }
        return value;
    }

    private static void ValidateRecoveryBindings(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT b.request_id,b.audit_sequence,b.digest,json_extract(m.payload,'$.Request'),
                json_extract(m.payload,'$.Generation.Value'),m.sequence,m.revision,json_extract(m.payload,'$.Execution'),
                json_extract(a.envelope,'$.RecoveryDigest'),json_extract(a.envelope,'$.Request.TaskId.Value'),s.state
            FROM conversation_recovery_state b
            LEFT JOIN conversation_messages m ON m.request_id=b.request_id AND m.session_id=b.session_id
            LEFT JOIN work_sessions s ON s.session_id=b.session_id
            LEFT JOIN security_audit_events a ON a.sequence=b.audit_sequence;
            """;
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                var id = new HostId<RequestIdentity>(ParseId(rows.GetString(0)));
                var binding = ReadRecoveryBinding(connection, id)!;
                var request = binding.Message.Request;
                if (rows.IsDBNull(3) || rows.IsDBNull(10) || rows.GetInt64(10) == 2
                    || rows.IsDBNull(8) || rows.IsDBNull(9) || !Same(rows.GetString(8), rows.GetString(2))
                    || !Same(rows.GetString(9), Id(request.TaskId))
                    || HostInteractionCodec.Decode<HostRequest>(rows.GetString(3)) != request
                    || rows.GetInt64(4) != binding.Message.Generation.Value || rows.GetInt64(5) != binding.Message.Sequence
                    || rows.GetInt64(6) != binding.Message.Revision || ReadRun(connection, request.TaskId) != binding.Run
                    || (rows.IsDBNull(7) ? null : HostInteractionCodec.Decode<ModelTurnProvenance>(rows.GetString(7))) != binding.Execution
                    || ReadTask(connection, request.TaskId) is not { } task || task.Request != request
                    || task.Revision.Value != binding.Message.Revision
                    || task.State != (binding.Message.Revision switch
                    {
                        1 => HostTaskState.IntentRecorded,
                        2 => HostTaskState.DispatchRecorded,
                        _ => HostTaskState.Unknown,
                    }))
                { throw new InvalidDataException("The recovery binding lost its exact committed task or message."); }
            }
        }
        command.CommandText = """
            WITH latest AS (
                SELECT json_extract(envelope,'$.Request.RequestId.Value') AS id,
                    json_extract(envelope,'$.Request.SessionId.Value') AS session,MAX(sequence) AS seq
                FROM security_audit_events WHERE json_type(envelope,'$.RecoveryDigest')='text' GROUP BY 1,2
            )
            SELECT 1 FROM latest l JOIN work_sessions s ON s.session_id=l.session
                JOIN security_audit_events a ON a.sequence=l.seq
                LEFT JOIN conversation_recovery_state b ON b.request_id=l.id AND b.session_id=l.session
            WHERE s.state<>2 AND b.audit_sequence IS NOT
                CASE WHEN json_extract(a.envelope,'$.RecoveryDigest')<>'' THEN l.seq END LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("A committed recovery binding is missing or stale."); }
    }
}
