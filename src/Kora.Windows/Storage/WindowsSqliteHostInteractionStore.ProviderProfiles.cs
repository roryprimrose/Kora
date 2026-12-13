using System.Collections.Concurrent;

using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ISessionProviderProfileStore
{
    private const string ProviderProfileAction = "session.provider-profile";
    private readonly ConcurrentDictionary<HostId<SessionIdentity>, byte> heldProviderProfiles = new();

    private void MigrateProviderProfiles(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateConsolidatedAuthority(connection);
        SessionHistoryPersistence.Validate(connection);
        ValidateQueue(connection);
        ValidateRetention(connection);
        ValidateMemory(connection);
        ValidateAttachments(connection);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT 1 FROM security_audit_events a, json_each(a.envelope,'$.Changes') c
            WHERE json_extract(c.value,'$.Kind')='session-provider-profile'
                OR json_extract(a.envelope,'$.Audit.ActionId')='session.provider-profile' LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null) { throw new InvalidDataException("Downgraded provider policy authority cannot be recreated."); }
        token.ThrowIfCancellationRequested();
        Execute(connection, transaction, HostInteractionSchema.SessionProviderProfileTable);
        checkpoint?.BeforeCommit(connection, transaction);
    }

    // Version 22 admits per-model (schema-2) policy. Existing schema-1 rows are audit-chained and kept byte-for-byte:
    // their snapshot bindings keep the whole-revision rule until the user explicitly saves a new choice.
    private void MigrateProviderBindings(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateAuthority(connection);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM session_provider_profile WHERE json_extract(payload,'$.Schema')<>1 LIMIT 1;";
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("A downgraded schema cannot hold per-model provider bindings."); }
        token.ThrowIfCancellationRequested();
        checkpoint?.BeforeCommit(connection, transaction);
    }

    private void MigrateProviderProcessing(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateAuthority(connection);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM session_provider_profile WHERE json_extract(payload,'$.Schema') NOT IN (1,2) LIMIT 1;";
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("A downgraded schema cannot hold chat processing authorization."); }
        Execute(connection, transaction, """
            CREATE TEMP TABLE migration_provider_profiles AS SELECT * FROM session_provider_profile;
            DROP TABLE session_provider_profile;
            """);
        Execute(connection, transaction, HostInteractionSchema.SessionProviderProcessingTable);
        Execute(connection, transaction, """
            INSERT INTO session_provider_profile SELECT * FROM temp.migration_provider_profiles;
            DROP TABLE temp.migration_provider_profiles;
            """);
        token.ThrowIfCancellationRequested();
        checkpoint?.BeforeCommit(connection, transaction);
    }

    public ValueTask<SessionProviderProfile> ReadProviderProfile(HostId<SessionIdentity> session, CancellationToken token)
    {
        session.Validate();
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            var row = ReadProviderProfileRow(connection, session);
            database.VerifyFiles();
            return row with { Held = row.Held || heldProviderProfiles.ContainsKey(session) };
        }, token));
    }

    public ValueTask<SessionProviderProfile> CommitProviderProfile(HostRequest request, SessionProviderProfile expected,
        SessionProviderOverrides desired, Func<bool> admitted, CancellationToken token, SessionProviderProfile? source = null) =>
        CommitProviderProfileCore(request, expected, new SessionProviderProfileUpdate(desired, expected.HostedProcessing), admitted, source,
            expected.HostedProcessing == SessionHostedProcessingAuthorization.ExistingSessionMode ? desired.Serialize()
                : new SessionProviderProfileUpdate(desired, expected.HostedProcessing).Serialize(), ProviderProfileChangeKind.UserSelection, token);

    public ValueTask<SessionProviderProfile> CommitProviderProfile(HostRequest request, SessionProviderProfile expected,
        SessionProviderProfileUpdate update, Func<bool> admitted, SessionProviderProfile? source, CancellationToken token) =>
        CommitProviderProfile(request, expected, update, admitted, source, ProviderProfileChangeKind.UserSelection, token);

    public ValueTask<SessionProviderProfile> CommitProviderProfile(HostRequest request, SessionProviderProfile expected,
        SessionProviderProfileUpdate update, Func<bool> admitted, SessionProviderProfile? source,
        ProviderProfileChangeKind kind, CancellationToken token) =>
        CommitProviderProfileCore(request, expected, update, admitted, source, update.Serialize(), kind, token);

    private ValueTask<SessionProviderProfile> CommitProviderProfileCore(HostRequest request, SessionProviderProfile expected,
        SessionProviderProfileUpdate update, Func<bool> admitted, SessionProviderProfile? source, string payload,
        ProviderProfileChangeKind kind, CancellationToken token)
    {
        var reason = ProviderProfileChanges.Reason(kind);
        RequireLive(request);
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(admitted);
        var desired = update.Desired;
        if (kind == ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1
            && (request.Origin != RequestOrigin.LocalUi || request.InvocationId is not null || source is not null
                || update.HostedProcessing != expected.HostedProcessing || !IsThinkingUpgrade(expected.Desired, desired)))
        { throw new InvalidOperationException("A classified thinking upgrade cannot change processing, inherited fields or another model."); }
        return new(Task.Run(() =>
        {
            return tasks.WithCommittedIntent(request, (connection, intent) =>
                {
                    RequireValidatedAuthority(connection);
                    RequireFreshMetadataIntent(intent);
                    bool Live()
                    {
                        if (!admitted()) { return false; }
                        if (source is null) { return true; }
                        var current = ReadProviderProfileRow(connection, source.Session.SessionId);
                        return source.Session.SessionId != request.SessionId && !source.Held && !current.Held
                            && !heldProviderProfiles.ContainsKey(source.Session.SessionId)
                            && current.Session == source.Session && current.Revision == source.Revision
                            && current.HostedProcessing == source.HostedProcessing
                            && Same(current.Desired.Serialize(), source.Desired.Serialize())
                            && update.HostedProcessing == expected.HostedProcessing
                            && Same(desired.Serialize(), source.Desired.Serialize());
                    }
                    var previous = ReadProviderProfileRow(connection, request.SessionId);
                    if (request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                        || request.InvocationId is not null || !previous.Session.IsActive || previous.Held
                        || heldProviderProfiles.ContainsKey(request.SessionId) || expected.Held
                        || previous.Session != expected.Session || previous.Revision != expected.Revision
                        || previous.HostedProcessing != expected.HostedProcessing
                        || !Same(previous.Desired.Serialize(), expected.Desired.Serialize()) || !Live())
                    { throw new InvalidOperationException("Refresh the exact active session, generation, policy and private original-user admission."); }
                    var requested = ProviderProfileAudit(request, SecurityAuditOutcome.Requested, kind, reason);
                    using var activity = HostActivity.BeginAudit(request, requested);
                    // An unresolved durable requested receipt holds even the old policy across restart.
                    heldProviderProfiles.TryAdd(request.SessionId, 0);
                    using (var preflight = connection.BeginTransaction())
                    {
                        AppendAudit(connection, preflight, intent, previous.Session, requested);
                        Commit(preflight, request, token, Live);
                    }
                    var revision = checked(previous.Revision + 1);
                    var completed = intent.Next(HostTaskState.Succeeded);
                    var writing = ProviderProfileAudit(request, SecurityAuditOutcome.Requested, kind, reason);
                    using (var saved = HostActivity.BeginAudit(request, writing))
                    using (var transaction = connection.BeginTransaction())
                    {
                        var sequence = AppendAudit(connection, transaction, intent, previous.Session, writing,
                            changes: [ProviderProfileChange(request.SessionId, previous.Session.Generation, revision, payload)]);
                        Execute(connection, transaction, """
                            INSERT INTO session_provider_profile VALUES($id,$generation,$revision,$payload,$audit)
                            ON CONFLICT(session_id) DO UPDATE SET generation=excluded.generation,revision=excluded.revision,
                                payload=excluded.payload,audit_sequence=excluded.audit_sequence;
                            """, ("$id", Id(request.SessionId)), ("$generation", previous.Session.Generation.Value),
                            ("$revision", revision), ("$payload", payload), ("$audit", sequence));
                        Commit(transaction, request, token, Live);
                        saved.Complete(HostOperationOutcome.Completed);
                    }
                    database.VerifyFiles();
                    var readback = ReadProviderProfileRow(connection, request.SessionId);
                    if (readback.Revision != revision || !readback.Held
                        || readback.HostedProcessing != update.HostedProcessing || !Same(readback.Desired.Serialize(), desired.Serialize())
                        || kind == ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1 && !Live())
                    { throw new InvalidDataException("Held provider policy readback conflicts with the exact proposal."); }
                    var terminal = ProviderProfileAudit(request, SecurityAuditOutcome.Succeeded, kind, reason);
                    using (var receipt = HostActivity.BeginAudit(request, terminal))
                    using (var transaction = connection.BeginTransaction())
                    {
                        var sequence = AppendAudit(connection, transaction, intent, previous.Session, terminal,
                            changes: [ProviderProfileChange(request.SessionId, previous.Session.Generation, revision, payload), TaskChange(completed)]);
                        Execute(connection, transaction, "UPDATE session_provider_profile SET audit_sequence=$audit WHERE session_id=$id;",
                            ("$audit", sequence), ("$id", Id(request.SessionId)));
                        WindowsSqliteHostTaskStore.WriteTask(connection, transaction, completed);
                        Commit(transaction, request, token, Live);
                        receipt.Complete(HostOperationOutcome.Completed);
                    }
                    database.VerifyFiles();
                    var confirmed = ReadProviderProfileRow(connection, request.SessionId);
                    if (confirmed.Held || confirmed.Revision != revision
                        || confirmed.HostedProcessing != update.HostedProcessing || !Same(confirmed.Desired.Serialize(), desired.Serialize())
                        || kind == ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1 && !Live())
                    { throw new IOException("Provider policy committed but completion is held; inspect exact authority and control receipts."); }
                    heldProviderProfiles.TryRemove(request.SessionId, out _);
                    activity.Complete(HostOperationOutcome.Completed);
                    return confirmed;
                }, token);
        }, token));
    }

    private static bool IsThinkingUpgrade(SessionProviderOverrides before, SessionProviderOverrides after) =>
        before.Service == after.Service && before.Model == after.Model && before.Context == after.Context
        && (before.Reasoning is null ? after.Reasoning is null
            : before.Reasoning.Value is "off" && after.Reasoning?.Value is "default")
        && before.Binding is { Service: ProviderService.Local, Reasoning.Value: "off", Context.Value: "bounded", ModelBinding: not null } previous
        && after.Binding is { Service: ProviderService.Local, Reasoning.Value: "default", ModelBinding: not null } upgraded
        && !ProviderProfileRules.IsSnapshotBound(previous) && !ProviderProfileRules.IsSnapshotBound(upgraded)
        && previous.Account == upgraded.Account && previous.Model == upgraded.Model && previous.Context == upgraded.Context
        && previous.ModelBinding != upgraded.ModelBinding;

    private static SecurityAuditEvent ProviderProfileAudit(HostRequest request, SecurityAuditOutcome outcome,
        ProviderProfileChangeKind kind, string? reason) =>
        new(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, ProviderProfileAction, outcome,
            kind == ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1 ? SecurityAuditInitiator.System
                : request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand,
            Id(request.TaskId), reasonCode: reason);

    private static AuthorityChange ProviderProfileChange(HostId<SessionIdentity> session, HostRevision generation,
        long revision, string payload) => Change("session-provider-profile", Id(session), revision,
            generation.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" + payload);

    private static SessionProviderProfile ReadProviderProfileRow(SqliteConnection connection, HostId<SessionIdentity> session)
    {
        var owner = RequireSession(connection, session);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT generation,revision,CASE WHEN typeof(payload)='text' AND length(CAST(payload AS BLOB))<=8192
                THEN payload ELSE NULL END,audit_sequence
            FROM session_provider_profile WHERE session_id=$id;
            """;
        command.Parameters.AddWithValue("$id", Id(session));
        using var reader = command.ExecuteReader();
        SessionProviderOverrides desired = SessionProviderOverrides.Inherit;
        var processing = SessionHostedProcessingAuthorization.ExistingSessionMode;
        var revision = 0L;
        if (reader.Read())
        {
            var generation = new HostRevision(reader.GetInt64(0));
            revision = reader.GetInt64(1);
            if (generation.Value > owner.Authority.Generation.Value || reader.IsDBNull(2) || revision <= 0 || owner.State == 2)
            { throw new InvalidDataException("Invalid provider policy lifecycle, generation, revision or payload."); }
            var payload = reader.GetString(2);
            var profile = SessionProviderProfileUpdate.Parse(payload);
            desired = profile.Desired;
            processing = profile.HostedProcessing;
            ValidateRowAuthority(connection, reader.GetInt64(3), ProviderProfileChange(session, generation, revision, payload));
        }
        using var pending = connection.CreateCommand();
        pending.CommandText = """
            SELECT 1 FROM security_audit_events a
            WHERE json_extract(a.envelope,'$.Request.SessionId.Value')=$id
                AND json_extract(a.envelope,'$.Audit.ActionId')='session.provider-profile'
                AND json_extract(a.envelope,'$.Audit.Outcome')=0
                AND NOT EXISTS(SELECT 1 FROM security_audit_events t
                    WHERE json_extract(t.envelope,'$.Request.TaskId.Value')=json_extract(a.envelope,'$.Request.TaskId.Value')
                        AND json_extract(t.envelope,'$.Request.SessionId.Value')=$id
                        AND json_extract(t.envelope,'$.Audit.ActionId')='session.provider-profile'
                        AND t.sequence>a.sequence AND json_extract(t.envelope,'$.Audit.Outcome')=1) LIMIT 1;
            """;
        pending.Parameters.AddWithValue("$id", Id(session));
        return new(owner.Authority, revision, desired, pending.ExecuteScalar() is not null, processing);
    }

    private static void ValidateProviderProfiles(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id FROM session_provider_profile;";
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read()) { _ = ReadProviderProfileRow(connection, new(ParseId(reader.GetString(0)))); }
        }
        command.CommandText = """
            SELECT 1 FROM (
                SELECT json_extract(c.value,'$.Id') AS id,MAX(a.sequence) AS sequence
                FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                WHERE json_extract(c.value,'$.Kind')='session-provider-profile' GROUP BY json_extract(c.value,'$.Id')
            ) latest LEFT JOIN session_provider_profile p ON p.session_id=latest.id
                JOIN work_sessions s ON s.session_id=latest.id
            WHERE s.state<>2 AND (p.audit_sequence IS NULL OR p.audit_sequence<>latest.sequence) LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null) { throw new InvalidDataException("Missing or stale exact-session provider authority."); }
        command.CommandText = """
            SELECT 1 FROM security_audit_events t
            WHERE json_extract(t.envelope,'$.Audit.ActionId')='session.provider-profile'
                AND json_extract(t.envelope,'$.Audit.Outcome')=1
                AND NOT EXISTS(SELECT 1 FROM security_audit_events r
                    WHERE r.sequence<t.sequence AND json_extract(r.envelope,'$.Audit.ActionId')='session.provider-profile'
                        AND json_extract(r.envelope,'$.Audit.Outcome')=0
                        AND json_extract(r.envelope,'$.Request')=json_extract(t.envelope,'$.Request')
                        AND json_extract(r.envelope,'$.SessionGeneration')=json_extract(t.envelope,'$.SessionGeneration')) LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null) { throw new InvalidDataException("Provider policy lost its exact requested audit."); }
    }
}