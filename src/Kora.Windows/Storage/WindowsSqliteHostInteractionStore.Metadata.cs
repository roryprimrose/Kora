using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session,
        CancellationToken cancellationToken) => new(Task.Run(() =>
    {
        using var lease = database.AcquireReadLease(cancellationToken);
        using var connection = Open(created: false, cancellationToken);
        var entry = ReadWorkspaceEntry(connection, session);
        database.VerifyFiles();
        cancellationToken.ThrowIfCancellationRequested();
        return entry;
    }, cancellationToken));

    private static SessionWorkspaceEntry ReadWorkspaceEntry(SqliteConnection connection, HostId<SessionIdentity> session)
    {
        var record = RequireSession(connection, session);
        if (record.State == 2) { throw new InvalidOperationException("Removed sessions are not browsable."); }
        return new(record.Authority, ReadMetadata(connection, session));
    }

    private void MigrateMetadata(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ValidateAudit(connection);
        ValidateRows(connection);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT 1 FROM security_audit_events a, json_each(a.envelope,'$.Changes') c
            WHERE json_extract(c.value,'$.Kind')='metadata' LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        {
            throw new InvalidDataException("A legacy schema cannot contain newer committed metadata. Downgrade or data loss is refused.");
        }
        Execute(connection, transaction, HostInteractionSchema.MetadataTable);
        checkpoint?.BeforeCommit(connection, transaction);
    }

    public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit,
        CancellationToken cancellationToken)
    {
        WindowsSqliteHostTaskStore.ValidatePage(after, limit);
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT session_id,generation,state FROM work_sessions
                WHERE state<>2 AND session_id>$after ORDER BY session_id LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$after", after?.ToString("D") ?? string.Empty);
            command.Parameters.AddWithValue("$limit", limit + 1);
            using var reader = command.ExecuteReader();
            var rows = new List<SessionWorkspaceEntry>();
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var authority = DecodeSession(reader).Authority;
                rows.Add(new(authority, ReadMetadata(connection, authority.SessionId)));
            }
            database.VerifyFiles();
            cancellationToken.ThrowIfCancellationRequested();
            return new SessionPage<SessionWorkspaceEntry>([.. rows.Take(limit)],
                rows.Count > limit ? rows[limit - 1].Authority.SessionId.Value : null);
        }, cancellationToken));
    }

    public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name,
        Func<bool> canControl, CancellationToken cancellationToken) =>
        CreateNamedSessionCoreAsync(request, name, SessionNameSource.Protected, "session.create.named",
            canControl, static (_, session) => session, cancellationToken);

    public ValueTask<NewChatReceipt> CreateAutomaticSessionAsync(HostRequest request,
        Func<bool> canControl, CancellationToken cancellationToken) =>
        CreateNamedSessionCoreAsync(request, new(SessionName.Default), SessionNameSource.AutomaticPlaceholder,
            "session.title.placeholder", canControl,
            static (connection, session) => new NewChatReceipt(session, new(session.Authority, 0, 0, [], null),
                ReadSessionPermission(connection, session.Authority)), cancellationToken);

    private ValueTask<T> CreateNamedSessionCoreAsync<T>(HostRequest request, SessionName name,
        SessionNameSource source, string action, Func<bool> canControl,
        Func<SqliteConnection, SessionWorkspaceEntry, T> receipt, CancellationToken cancellationToken)
    {
        RequireMetadataControl(request, name, canControl);
        return RunHostMutationAsync(request, action, (connection, transaction, intent, audit) =>
        {
            RequireFreshMetadataIntent(intent);
            if (ReadSession(connection, request.SessionId) is not null)
            {
                throw new InvalidOperationException("The durable work-session identity already exists.");
            }
            var authority = new WorkSessionAuthorization(request.SessionId, new(1), true);
            var metadata = new SessionMetadata(request.SessionId, new(1), name) { NameSource = source };
            var baseline = CaptureProviderBaseline();
            var sequence = AppendAudit(connection, transaction, intent, authority, audit,
                changes: baseline is null ? [SessionChange(authority, 0), MetadataChange(metadata)]
                    : [SessionChange(authority, 0), MetadataChange(metadata), BaselineChange(authority.SessionId, baseline)]);
            WriteSession(connection, transaction, authority, 0, sequence);
            WriteMetadata(connection, transaction, metadata, sequence);
            WriteProviderBaseline(connection, transaction, authority.SessionId, baseline, sequence);
            return receipt(connection, new(authority, metadata));
        }, cancellationToken, canControl);
    }

    public ValueTask<SessionWorkspaceEntry> SetAutomaticSessionNameAsync(HostRequest request,
        SessionWorkspaceEntry expected, SessionName name, SessionNameSource source, string? prompt,
        ConversationMessage? answer, Func<bool> canControl, CancellationToken cancellationToken)
    {
        RequireMetadataControl(request, name, canControl);
        if (source == SessionNameSource.FirstPrompt)
        {
            if (prompt is null || answer is not null) { throw new InvalidDataException("An interim title needs original prompt text only."); }
            ConversationText.Validate(prompt, submission: true);
            if (SessionName.Derive(prompt) != name) { throw new InvalidDataException("The interim title does not match its original prompt."); }
        }
        else if (source == SessionNameSource.Model)
        {
            if (prompt is not null || answer is null) { throw new InvalidDataException("A generated title needs its retained answer only."); }
            answer.Validate();
        }
        else { throw new InvalidDataException("Only interim and generated automatic name transitions are admitted."); }
        return RunHostMutationAsync(request, source == SessionNameSource.FirstPrompt
            ? "session.title.provisional" : "session.title.generated", (connection, transaction, intent, audit) =>
        {
            RequireFreshMetadataIntent(intent);
            var session = RequireSession(connection, request.SessionId);
            var previous = ReadMetadata(connection, request.SessionId);
            var requiredSource = source == SessionNameSource.FirstPrompt
                ? SessionNameSource.AutomaticPlaceholder : SessionNameSource.FirstPrompt;
            if (request.SessionId != expected.Authority.SessionId || session.State != 0
                || new SessionWorkspaceEntry(session.Authority, previous) != expected
                || previous?.NameSource != requiredSource)
            { throw new InvalidOperationException("The exact automatic name source changed; no name was replaced."); }
            if (answer is not null)
            {
                var actual = ReadConversationMessage(connection, answer.Request.RequestId);
                var task = ReadTask(connection, answer.Request.TaskId);
                if (actual != answer || answer.Request.SessionId != request.SessionId
                    || answer.Generation != session.Authority.Generation
                    || answer.Outcome != Kora.Core.Dependencies.ModelTurnOutcome.Succeeded
                    || answer.AssistantResponse?.ProposedSessionTitle != name
                    || answer.ExecutionMetadataRevision != previous.Revision.Value
                    || task?.Request != answer.Request || task.State != HostTaskState.Succeeded
                    || task.Revision.Value != answer.Revision
                    || !ReadConversationPath(connection, request.SessionId).IsActive(answer))
                { throw new InvalidOperationException("The generated title's canonical successful answer is no longer eligible."); }
            }
            var metadata = new SessionMetadata(request.SessionId, new(checked(previous.Revision.Value + 1)), name)
            { NameSource = source };
            var completed = intent.Next(HostTaskState.Succeeded);
            var sequence = AppendAudit(connection, transaction, intent, session.Authority, audit,
                changes: [MetadataChange(metadata), TaskChange(completed)]);
            WriteMetadata(connection, transaction, metadata, sequence);
            WindowsSqliteHostTaskStore.WriteTask(connection, transaction, completed);
            return new SessionWorkspaceEntry(session.Authority, metadata);
        }, cancellationToken, canControl, requireIdle: false);
    }

    public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision expectedGeneration,
        long expectedMetadataRevision, SessionName name, Func<bool> canControl, CancellationToken cancellationToken)
    {
        RequireMetadataControl(request, name, canControl);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedMetadataRevision);
        return RunHostMutationAsync(request, "session.rename", (connection, transaction, intent, audit) =>
        {
            RequireFreshMetadataIntent(intent);
            var session = RequireSession(connection, request.SessionId);
            var previous = ReadMetadata(connection, request.SessionId);
            if (session.State == 2 || session.Authority.Generation != expectedGeneration
                || (previous?.Revision.Value ?? 0) != expectedMetadataRevision)
            {
                throw new InvalidOperationException("The exact session generation or metadata revision conflicts. Refresh before retrying.");
            }
            var metadata = new SessionMetadata(request.SessionId, new(checked(expectedMetadataRevision + 1)), name);
            var sequence = AppendAudit(connection, transaction, intent, session.Authority, audit,
                changes: [MetadataChange(metadata)]);
            WriteMetadata(connection, transaction, metadata, sequence);
            return new SessionWorkspaceEntry(session.Authority, metadata);
        }, cancellationToken, canControl, requireIdle: false);
    }

    /// <summary>Commits a fresh host-owned session with its fixed name in the same audited transaction; never unnamed.</summary>
    private WorkSessionAuthorization WriteNamedHostSession(SqliteConnection connection, SqliteTransaction transaction,
        HostTaskRecord intent, SecurityAuditEvent audit, HostId<SessionIdentity> id, string name,
        Kora.Core.Providers.SessionProviderBaseline? baseline = null)
    {
        var session = new WorkSessionAuthorization(id, new(1), true);
        var metadata = new SessionMetadata(id, new(1), new(name));
        var sequence = AppendAudit(connection, transaction, intent, session, audit,
            changes: baseline is null ? [SessionChange(session, 0), MetadataChange(metadata)]
                : [SessionChange(session, 0), MetadataChange(metadata), BaselineChange(session.SessionId, baseline)]);
        WriteSession(connection, transaction, session, state: 0, sequence);
        WriteMetadata(connection, transaction, metadata, sequence);
        WriteProviderBaseline(connection, transaction, session.SessionId, baseline, sequence);
        return session;
    }

    private static void RequireMetadataControl(HostRequest request, SessionName name, Func<bool> canControl)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(canControl);
        if (request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || !canControl())
        {
            throw new InvalidOperationException("Session metadata requires original trusted user input and current host admission.");
        }
    }

    private static void RequireFreshMetadataIntent(HostTaskRecord intent)
    {
        if (intent.State != HostTaskState.IntentRecorded || intent.Revision.Value != 1
            || intent.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
        {
            throw new InvalidOperationException("Session metadata requires a fresh original-user control intent.");
        }
    }

    private static SessionMetadata? ReadMetadata(SqliteConnection connection, HostId<SessionIdentity> session)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id,revision,name,audit_sequence FROM session_metadata WHERE session_id=$id;";
        command.Parameters.AddWithValue("$id", Id(session));
        using var reader = command.ExecuteReader();
        return reader.Read() ? DecodeMetadata(connection, reader) : null;
    }

    private static SessionMetadata DecodeMetadata(SqliteConnection connection, SqliteDataReader reader)
    {
        var metadata = new SessionMetadata(new(ParseId(reader.GetString(0))), new(reader.GetInt64(1)), new(reader.GetString(2)));
        var sequence = reader.GetInt64(3);
        ValidateRowAuthority(connection, sequence, MetadataChange(metadata));
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT envelope FROM security_audit_events WHERE sequence=$sequence;";
        command.Parameters.AddWithValue("$sequence", sequence);
        if (command.ExecuteScalar() is not string json) { return metadata; }
        var audit = HostInteractionCodec.Decode<AuthorityAudit>(json);
        if (audit.Request.SessionId != metadata.SessionId || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded)
        { return metadata; }
        return metadata with
        {
            NameSource = audit.Audit.ActionId switch
            {
                "session.title.placeholder" => SessionNameSource.AutomaticPlaceholder,
                "session.title.provisional" => SessionNameSource.FirstPrompt,
                "session.title.generated" => SessionNameSource.Model,
                _ => SessionNameSource.Protected,
            },
        };
    }

    private static void ValidateMetadata(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id,revision,name,audit_sequence FROM session_metadata;";
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read()) { _ = DecodeMetadata(connection, reader); }
        }
        ValidateMetadataProvenance(connection);
    }

    private static void ValidateMetadataProvenance(SqliteConnection connection)
    {
        // Legacy absence is valid only when no metadata commit ever existed for that identity.
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT 1 FROM (
                SELECT json_extract(c.value,'$.Id') AS id, MAX(a.sequence) AS sequence
                FROM security_audit_events a, json_each(a.envelope,'$.Changes') c
                WHERE json_extract(c.value,'$.Kind')='metadata' GROUP BY json_extract(c.value,'$.Id')
            ) latest LEFT JOIN work_sessions s ON s.session_id=latest.id
            LEFT JOIN session_metadata m ON m.session_id=latest.id
            WHERE (s.state IS NULL OR s.state<>2)
            AND (m.audit_sequence IS NULL OR m.audit_sequence<>latest.sequence) LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        {
            throw new InvalidDataException("Committed session metadata is missing; replacement is forbidden.");
        }
    }

    private static AuthorityChange MetadataChange(SessionMetadata metadata) =>
        Change("metadata", Id(metadata.SessionId), metadata.Revision.Value, HostInteractionCodec.Encode(metadata));

    private void WriteMetadata(SqliteConnection connection, SqliteTransaction transaction,
        SessionMetadata metadata, long sequence)
    {
        MarkSessionListChanged();
        var written = Execute(connection, transaction, """
            INSERT INTO session_metadata VALUES($id,$revision,$name,$audit)
            ON CONFLICT(session_id) DO UPDATE SET revision=excluded.revision,name=excluded.name,audit_sequence=excluded.audit_sequence
            WHERE session_metadata.revision+1=excluded.revision;
            """, ("$id", Id(metadata.SessionId)), ("$revision", metadata.Revision.Value),
            ("$name", metadata.Name.Value), ("$audit", sequence));
        if (written != 1)
        {
            throw new InvalidDataException("The durable metadata revision conflicts.");
        }
    }
}
