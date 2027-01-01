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
        var entry = ReadWorkspaceEntry(connection, RequireSession(connection, session));
        database.VerifyFiles();
        cancellationToken.ThrowIfCancellationRequested();
        return entry;
    }, cancellationToken));

    private static SessionWorkspaceEntry ReadWorkspaceEntry(SqliteConnection connection, SessionRow record)
    {
        if (record.State == 2) { throw new InvalidOperationException("Removed sessions are not browsable."); }
        return new(record.Authority, ReadMetadata(connection, record.Authority.SessionId));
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
            "session.title.placeholder", canControl, ReadNewChatReceipt, cancellationToken);

    public ValueTask<NewChatReceipt?> CreateAutomaticSessionIfNoActiveAsync(HostRequest request,
        Func<bool> canControl, CancellationToken cancellationToken)
    {
        var name = new SessionName(SessionName.Default);
        RequireMetadataControl(request, name, canControl);
        return RunHostMutationAsync<NewChatReceipt?>(request, "session.title.placeholder",
            (connection, transaction, intent, audit) =>
            {
                if (HasListedActiveConversation(connection, transaction, cancellationToken)) { return null; }
                var session = WriteNamedSession(connection, transaction, intent, audit, name, SessionNameSource.AutomaticPlaceholder);
                return ReadNewChatReceipt(connection, session);
            }, cancellationToken, canControl);
    }

    private static NewChatReceipt ReadNewChatReceipt(SqliteConnection connection, SessionWorkspaceEntry session) =>
        new(session, new(session.Authority, 0, 0, [], null), ReadSessionPermission(connection, session.Authority));

    private ValueTask<T> CreateNamedSessionCoreAsync<T>(HostRequest request, SessionName name,
        SessionNameSource source, string action, Func<bool> canControl,
        Func<SqliteConnection, SessionWorkspaceEntry, T> receipt, CancellationToken cancellationToken)
    {
        RequireMetadataControl(request, name, canControl);
        return RunHostMutationAsync(request, action, (connection, transaction, intent, audit) =>
            receipt(connection, WriteNamedSession(connection, transaction, intent, audit, name, source)),
            cancellationToken, canControl);
    }

    private SessionWorkspaceEntry WriteNamedSession(SqliteConnection connection, SqliteTransaction transaction,
        HostTaskRecord intent, SecurityAuditEvent audit, SessionName name, SessionNameSource source)
    {
        RequireFreshMetadataIntent(intent);
        var id = intent.Request.SessionId;
        if (ReadSession(connection, id) is not null)
        {
            throw new InvalidOperationException("The durable work-session identity already exists.");
        }
        var metadata = new SessionMetadata(id, new(1), name) { NameSource = source };
        var authority = WriteNewSession(connection, transaction, intent, audit, metadata, CaptureProviderBaseline(), area: null);
        return new(authority, metadata);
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
                changes: [.. MetadataChanges(metadata), TaskChange(completed)]);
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
            // A user rename is final: automatic naming never replaces it.
            var metadata = new SessionMetadata(request.SessionId, new(checked(expectedMetadataRevision + 1)), name)
            { NameSource = SessionNameSource.Protected };
            var sequence = AppendAudit(connection, transaction, intent, session.Authority, audit,
                changes: MetadataChanges(metadata));
            WriteMetadata(connection, transaction, metadata, sequence);
            return new SessionWorkspaceEntry(session.Authority, metadata);
        }, cancellationToken, canControl, requireIdle: false);
    }

    /// <summary>Commits a fresh ordinary host-created session with its fixed name; it never becomes a reusable control session.</summary>
    private WorkSessionAuthorization WriteNamedHostSession(SqliteConnection connection, SqliteTransaction transaction,
        HostTaskRecord intent, SecurityAuditEvent audit, HostId<SessionIdentity> id, string name,
        Kora.Core.Providers.SessionProviderBaseline? baseline = null) =>
        WriteNewSession(connection, transaction, intent, audit,
            new SessionMetadata(id, new(1), new(name)) { NameSource = SessionNameSource.Protected }, baseline, area: null);

    /// <summary>Commits a fresh session, its name source and any host control area in the same audited transaction.</summary>
    private WorkSessionAuthorization WriteNewSession(SqliteConnection connection, SqliteTransaction transaction,
        HostTaskRecord intent, SecurityAuditEvent audit, SessionMetadata metadata,
        Kora.Core.Providers.SessionProviderBaseline? baseline, HostControlArea? area)
    {
        var session = new WorkSessionAuthorization(metadata.SessionId, new(1), true);
        var policy = InitialSessionPermission(session);
        List<AuthorityChange> changes = [SessionChange(session, 0), .. MetadataChanges(metadata)];
        if (baseline is not null) { changes.Add(BaselineChange(session.SessionId, baseline)); }
        if (area is not null) { changes.Add(HostControlChange(session.SessionId, area)); }
        var sequence = AppendAudit(connection, transaction, intent, session, audit, permissionPolicy: policy, changes: changes);
        WriteSession(connection, transaction, session, state: 0, sequence, policy);
        WriteMetadata(connection, transaction, metadata, sequence);
        WriteProviderBaseline(connection, transaction, session.SessionId, baseline, sequence);
        if (area is not null) { WriteHostControlArea(connection, transaction, session.SessionId, area, sequence); }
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
        command.CommandText = """
            SELECT m.session_id,m.revision,m.name,m.audit_sequence,s.revision,s.source,s.audit_sequence
            FROM session_metadata m LEFT JOIN session_metadata_source s USING(session_id) WHERE m.session_id=$id;
            """;
        command.Parameters.AddWithValue("$id", Id(session));
        using var reader = command.ExecuteReader();
        return reader.Read() ? DecodeNamedMetadata(connection, reader) : null;
    }

    private static SessionMetadata DecodeNamedMetadata(SqliteConnection connection, SqliteDataReader reader)
    {
        var metadata = DecodeMetadata(connection, reader);
        if (reader.IsDBNull(4) || reader.GetInt64(4) != metadata.Revision.Value
            || reader.GetInt64(5) is not (>= (long)SessionNameSource.Protected and <= (long)SessionNameSource.Model))
        { throw new InvalidDataException("The saved session name has no matching name source."); }
        var source = (SessionNameSource)reader.GetInt64(5);
        // A protected name is final and needs no link; only an automatic name is open to replacement.
        if (source == SessionNameSource.Protected)
        {
            if (!reader.IsDBNull(6))
            { throw new InvalidDataException("A protected session name source must not claim an automatic commit."); }
            return metadata;
        }
        if (reader.IsDBNull(6))
        { throw new InvalidDataException("An automatic session name source has no commit."); }
        var sequence = reader.GetInt64(6);
        metadata = metadata with { NameSource = source };
        var audit = ValidateRowAuthority(connection, sequence, MetadataSourceChange(metadata));
        if (sequence != reader.GetInt64(3) || audit.Request.SessionId != metadata.SessionId
            || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded
            || source == SessionNameSource.AutomaticPlaceholder && !Same(metadata.Name.Value, SessionName.Default)
            || !Same(audit.Audit.ActionId, AutomaticNameAction(source)))
        { throw new InvalidDataException("The session name source is not bound to the commit that saved its name."); }
        return metadata;
    }

    // Only these exact writers can leave a name open to automatic replacement.
    private static string AutomaticNameAction(SessionNameSource source) => source switch
    {
        SessionNameSource.AutomaticPlaceholder => "session.title.placeholder",
        SessionNameSource.FirstPrompt => "session.title.provisional",
        SessionNameSource.Model => "session.title.generated",
        _ => throw new InvalidDataException("The session name source is not automatic."),
    };

    private static SessionMetadata DecodeMetadata(SqliteConnection connection, SqliteDataReader reader)
    {
        var metadata = new SessionMetadata(new(ParseId(reader.GetString(0))), new(reader.GetInt64(1)), new(reader.GetString(2)));
        _ = ValidateRowAuthority(connection, reader.GetInt64(3), MetadataChange(metadata));
        return metadata;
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

    /// <summary>Validates every current name source against its metadata revision and retained commit.</summary>
    private static void ValidateSessionSources(SqliteConnection connection)
    {
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT 1 FROM session_metadata_source s LEFT JOIN session_metadata m USING(session_id)
                WHERE m.session_id IS NULL LIMIT 1;
                """;
            if (command.ExecuteScalar() is not null)
            { throw new InvalidDataException("A session name source has no saved session name."); }
            command.CommandText = """
                SELECT m.session_id,m.revision,m.name,m.audit_sequence,s.revision,s.source,s.audit_sequence
                FROM session_metadata m LEFT JOIN session_metadata_source s USING(session_id);
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read()) { _ = DecodeNamedMetadata(connection, reader); }
        }
        using (var latest = connection.CreateCommand())
        {
            // A retained automatic source for the current name revision must still be current, so an automatic
            // source can't be rolled back. Earlier automatic sources before a later rename stay lawful history.
            latest.CommandText = """
                SELECT 1 FROM security_audit_events a, json_each(a.envelope,'$.Changes') c
                JOIN session_metadata m ON m.session_id=json_extract(c.value,'$.Id')
                    AND m.revision=json_extract(c.value,'$.Revision')
                LEFT JOIN session_metadata_source s ON s.session_id=m.session_id
                WHERE json_extract(c.value,'$.Kind')='metadata-source'
                AND (s.audit_sequence IS NULL OR s.audit_sequence<>a.sequence) LIMIT 1;
                """;
            if (latest.ExecuteScalar() is not null)
            { throw new InvalidDataException("A committed automatic session name source is missing or was rolled back."); }
        }
        ValidateHostControlSessions(connection);
    }

    private static AuthorityChange MetadataChange(SessionMetadata metadata) =>
        Change("metadata", Id(metadata.SessionId), metadata.Revision.Value, HostInteractionCodec.Encode(metadata));

    private sealed record MetadataSourceBinding(HostId<SessionIdentity> SessionId, long Revision, SessionNameSource Source);

    private static AuthorityChange MetadataSourceChange(SessionMetadata metadata) =>
        Change("metadata-source", Id(metadata.SessionId), metadata.Revision.Value, HostInteractionCodec.Encode(
            new MetadataSourceBinding(metadata.SessionId, metadata.Revision.Value, metadata.NameSource)));

    // A protected name records no source marker, so protected commits keep their pre-version 29 audit shape.
    private static AuthorityChange[] MetadataChanges(SessionMetadata metadata) =>
        metadata.NameSource == SessionNameSource.Protected
            ? [MetadataChange(metadata)]
            : [MetadataChange(metadata), MetadataSourceChange(metadata)];

    private void WriteMetadata(SqliteConnection connection, SqliteTransaction transaction,
        SessionMetadata metadata, long sequence)
    {
        if (!Enum.IsDefined(metadata.NameSource)
            || metadata.NameSource == SessionNameSource.AutomaticPlaceholder && !Same(metadata.Name.Value, SessionName.Default))
        { throw new InvalidDataException("The session name source is not valid for this name."); }
        MarkSessionListChanged();
        var written = Execute(connection, transaction, """
            INSERT INTO session_metadata VALUES($id,$revision,$name,$audit)
            ON CONFLICT(session_id) DO UPDATE SET revision=excluded.revision,name=excluded.name,audit_sequence=excluded.audit_sequence
            WHERE session_metadata.revision+1=excluded.revision;
            """, ("$id", Id(metadata.SessionId)), ("$revision", metadata.Revision.Value),
            ("$name", metadata.Name.Value), ("$audit", sequence));
        var sourced = Execute(connection, transaction, """
            INSERT INTO session_metadata_source(session_id,revision,source,audit_sequence) VALUES($id,$revision,$source,$audit)
            ON CONFLICT(session_id) DO UPDATE SET revision=excluded.revision,source=excluded.source,audit_sequence=excluded.audit_sequence
            WHERE session_metadata_source.revision+1=excluded.revision;
            """, ("$id", Id(metadata.SessionId)), ("$revision", metadata.Revision.Value),
            ("$source", (long)metadata.NameSource),
            ("$audit", metadata.NameSource == SessionNameSource.Protected ? DBNull.Value : sequence));
        if (written != 1 || sourced != 1)
        {
            throw new InvalidDataException("The durable metadata revision conflicts.");
        }
    }
}
