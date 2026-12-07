using System.Collections.Immutable;

using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    public bool SupportsKoraEntries => true;

    private void MigrateKoraEntries(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateAuthority(connection);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT 1 FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
            WHERE json_extract(c.value,'$.Kind')='kora-entry' LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("A downgraded schema cannot replace committed Kora chat entries."); }
        token.ThrowIfCancellationRequested();
        Execute(connection, transaction, HostInteractionSchema.KoraEntryTable);
        checkpoint?.BeforeCommit(connection, transaction);
    }

    public ValueTask<KoraEntryAdmission> AdmitKoraEntryAsync(HostRequest request, SessionWorkspaceEntry target,
        string command, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(command);
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            using var transaction = connection.BeginTransaction();
            var session = RequireSession(connection, request.SessionId);
            var metadata = ReadMetadata(connection, request.SessionId);
            if (request.SessionId != target.Authority.SessionId || session.State != 0
                || target != new SessionWorkspaceEntry(session.Authority, metadata)
                || ReadTask(connection, request.TaskId) is not null || ReadKoraEntry(connection, request.RequestId) is not null)
            { throw new InvalidOperationException("Chat commands require a fresh request for the exact existing Active session."); }
            if (Scalar(connection, "SELECT count(*) FROM conversation_kora_entries WHERE session_id=$id;", request.SessionId)
                >= KoraConversationEntry.MaximumSessionEntries)
            { throw new KoraEntryCapacityException(); }
            var admission = new KoraEntryAdmission(request, session.Authority.Generation, metadata?.Revision.Value ?? 0,
                Scalar(connection, "SELECT count(*) FROM conversation_messages WHERE session_id=$id;", request.SessionId),
                time.GetUtcNow().ToUniversalTime(), command);
            admission.Validate();
            database.VerifyFiles();
            token.ThrowIfCancellationRequested();
            return admission;
        }, token));
    }

    public async ValueTask<KoraConversationEntry> RetainKoraEntryAsync(KoraEntryAdmission admission,
        KoraEntryRetention retention, KoraEntryOutcome outcome, string title, string body, Func<bool> admitted,
        CancellationToken token, IReadOnlyList<SettingsLink>? settingsLinks = null)
    {
        ArgumentNullException.ThrowIfNull(admission);
        ArgumentNullException.ThrowIfNull(admitted);
        // Reject invalid or credential-like content before any intent is recorded.
        var proposed = KoraConversationEntry.Create(admission, 1, admission.SubmittedAt, retention, outcome, title, body, settingsLinks);
        var request = admission.Request;
        var retained = await RunHostMutationAsync(request, "conversation.kora-entry", (connection, transaction, intent, audit) =>
        {
            RequireFreshMetadataIntent(intent);
            var session = RequireSession(connection, request.SessionId);
            if (session.State != 0 || session.Authority.Generation != admission.Generation || !admitted()
                || ReadKoraEntry(connection, request.RequestId) is not null)
            { throw new InvalidOperationException("The chat's session changed before Kora's reply was kept; nothing was retargeted."); }
            var count = Scalar(connection, "SELECT count(*) FROM conversation_kora_entries WHERE session_id=$id;", request.SessionId);
            if (count >= KoraConversationEntry.MaximumSessionEntries) { throw new KoraEntryCapacityException(); }
            var completedAt = time.GetUtcNow().ToUniversalTime();
            var entry = KoraConversationEntry.Create(admission, count + 1,
                completedAt < admission.SubmittedAt ? admission.SubmittedAt : completedAt, retention, outcome, title, body,
                proposed.SettingsLinks);
            var completed = intent.Next(HostTaskState.Succeeded);
            var sequence = AppendAudit(connection, transaction, intent, session.Authority, audit,
                changes: [KoraEntryChange(entry), TaskChange(completed)], requestedAudit: ConversationRequestedAudit(audit));
            Execute(connection, transaction, "INSERT INTO conversation_kora_entries VALUES($request,$session,$sequence,$payload,$audit);",
                ("$request", Id(request.RequestId)), ("$session", Id(request.SessionId)), ("$sequence", entry.Sequence),
                ("$payload", HostInteractionCodec.Encode(entry)), ("$audit", sequence));
            WindowsSqliteHostTaskStore.WriteTask(connection, transaction, completed);
            TouchActivity(connection, transaction, request.SessionId);
            return entry;
        }, token, admitted, requireIdle: false).ConfigureAwait(false);
        var readback = await ReadKoraEntriesAsync(request.SessionId, token).ConfigureAwait(false);
        if (!readback.Contains(retained))
        { throw new IOException("Kora's reply readback is unconfirmed; inspect the chat without replaying the command."); }
        return retained;
    }

    public ValueTask<ImmutableArray<KoraConversationEntry>> ReadKoraEntriesAsync(HostId<SessionIdentity> session,
        CancellationToken token)
    {
        session.Validate();
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            using var transaction = connection.BeginTransaction();
            if (RequireSession(connection, session).State == 2)
            { throw new InvalidOperationException("Removed conversation content is unavailable."); }
            var entries = ReadKoraEntries(connection, session, token);
            database.VerifyFiles();
            token.ThrowIfCancellationRequested();
            return entries;
        }, token));
    }

    private static ImmutableArray<KoraConversationEntry> ReadKoraEntries(SqliteConnection connection,
        HostId<SessionIdentity> session, CancellationToken token)
    {
        var generation = RequireSession(connection, session).Authority.Generation;
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT request_id,sequence,payload,audit_sequence FROM conversation_kora_entries
            WHERE session_id=$id ORDER BY sequence;
            """;
        command.Parameters.AddWithValue("$id", Id(session));
        var entries = ImmutableArray.CreateBuilder<KoraConversationEntry>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            var entry = DecodeKoraEntry(connection, reader);
            if (entry.Request.SessionId != session || entry.Sequence != entries.Count + 1
                || entry.Generation.Value > generation.Value)
            { throw new InvalidDataException("The retained Kora chat entries are inconsistent with their exact session."); }
            entries.Add(entry);
        }
        return entries.ToImmutable();
    }

    private static KoraConversationEntry? ReadKoraEntry(SqliteConnection connection, HostId<RequestIdentity> request)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT request_id,sequence,payload,audit_sequence FROM conversation_kora_entries WHERE request_id=$id;
            """;
        command.Parameters.AddWithValue("$id", Id(request));
        using var reader = command.ExecuteReader();
        return reader.Read() ? DecodeKoraEntry(connection, reader) : null;
    }

    private static KoraConversationEntry DecodeKoraEntry(SqliteConnection connection, SqliteDataReader reader)
    {
        var payload = reader.GetString(2);
        var entry = HostInteractionCodec.Decode<KoraConversationEntry>(payload);
        entry.Validate();
        if (!Same(Id(entry.Request.RequestId), reader.GetString(0)) || entry.Sequence != reader.GetInt64(1)
            || !Same(payload, HostInteractionCodec.Encode(entry)))
        { throw new InvalidDataException("A retained Kora chat entry is malformed."); }
        ValidateRowAuthority(connection, reader.GetInt64(3), KoraEntryChange(entry));
        return entry;
    }

    private static AuthorityChange KoraEntryChange(KoraConversationEntry entry) =>
        Change("kora-entry", Id(entry.Request.RequestId), 1, HostInteractionCodec.Encode(entry));

    private static void ValidateKoraEntries(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        // Opening checks structure and audit binding only; content digests are verified when entries are read.
        command.CommandText = """
            SELECT 1 FROM conversation_kora_entries e LEFT JOIN work_sessions s ON s.session_id=e.session_id
            WHERE s.session_id IS NULL OR s.state=2 OR json_valid(e.payload)=0
                OR json_extract(e.payload,'$.Request.RequestId.Value') IS NOT e.request_id
                OR json_extract(e.payload,'$.Request.SessionId.Value') IS NOT e.session_id
                OR json_extract(e.payload,'$.Sequence') IS NOT e.sequence
                OR NOT EXISTS(SELECT 1 FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                    WHERE a.sequence=e.audit_sequence AND json_extract(c.value,'$.Kind')='kora-entry'
                        AND json_extract(c.value,'$.Id')=e.request_id)
            UNION ALL
            SELECT 1 FROM (
                SELECT json_extract(c.value,'$.Id') id,json_extract(a.envelope,'$.Request.SessionId.Value') session,
                    MAX(a.sequence) sequence
                FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                WHERE json_extract(c.value,'$.Kind')='kora-entry' GROUP BY json_extract(c.value,'$.Id')
            ) latest LEFT JOIN work_sessions s ON s.session_id=latest.session
            LEFT JOIN conversation_kora_entries e ON e.request_id=latest.id
            WHERE s.session_id IS NULL OR s.state<>2 AND (e.audit_sequence IS NULL OR e.audit_sequence<>latest.sequence)
            LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("A committed Kora chat entry is malformed, unproven, missing or stale."); }
    }
}
