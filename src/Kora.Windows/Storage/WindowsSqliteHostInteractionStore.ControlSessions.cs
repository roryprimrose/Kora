using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Automations;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IControlSessionLookup
{
    private const string HostControlKind = "host-control";

    /// <summary>One fixed area created only by its exact trusted host creator.</summary>
    private sealed record HostControlArea(string Key, string CreationAction, string Name);

    private static readonly HostControlArea BundledControlArea = new("bundled-control", "session.create.bundled-control", "Computer control");
    private static readonly HostControlArea SharedSkillControlArea = new("shared-skill-control", "session.create.shared-skill-control", "Shared skills");
    private static readonly HostControlArea OwnedSkillControlArea = new("owned-skill-control", "session.create.owned-skill-control", "Skill control");
    private static readonly HostControlArea InstructionControlArea = new("instruction-control", "session.create.instruction-control", "Instructions");
    private static readonly HostControlArea AutomationControlArea = new("automation-control", AutomationWrite.ControlSessionAction, "Automations");
    private static readonly HostControlArea ManualCallControlArea = new("manual-call-control", "session.create.manual-call-control", "Call control");
    private static readonly HostControlArea MaintenanceControlArea = new("maintenance-control", "session.create.maintenance-control", "Maintenance");
    private static readonly HostControlArea ExactGrantControlArea = new("exact-grant-control", "session.create.exact-grant-control", "Permission grants");
    private static readonly HostControlArea DiagnosticRetentionControlArea = new("diagnostic-retention-control", "session.create.diagnostic-retention-control", "Diagnostic retention");
    private static readonly HostControlArea AuditRetentionControlArea = new("audit-retention-control", "session.create.audit-retention-control", "Audit retention");
    private static readonly HostControlArea RoutingControlArea = new("routing-control", "session.create.routing-control", "Session routing");
    private static readonly HostControlArea LogonStartupControlArea = new("logon-startup-control", "session.create.logon-startup-control", "Startup at sign-in");
    private static readonly HostControlArea AudioControlArea = new("audio-control", "session.create.audio-control", "Audio control");

    // The explicit allowlist. Ordinary, named, scheduled, unknown or similarly named creation actions never
    // create or find a reusable control session.
    private static readonly HostControlArea[] HostControlAreas =
    [
        BundledControlArea, SharedSkillControlArea, OwnedSkillControlArea, InstructionControlArea, AutomationControlArea,
        ManualCallControlArea, MaintenanceControlArea, ExactGrantControlArea, DiagnosticRetentionControlArea,
        AuditRetentionControlArea, RoutingControlArea, LogonStartupControlArea, AudioControlArea,
    ];

    private static HostControlArea? HostControlAreaForAction(string action) =>
        Array.Find(HostControlAreas, area => Same(area.CreationAction, action));

    private static HostControlArea? HostControlAreaForKey(string key) =>
        Array.Find(HostControlAreas, area => Same(area.Key, key));

    // The typed row is the only current control-area authority. Its digest binds the session and area, so a row
    // whose creation commit was lawfully pruned stays self-verifying without reading audit history.
    private sealed record HostControlBinding(HostId<SessionIdentity> SessionId, string Area, string CreationAction);

    private static AuthorityChange HostControlChange(HostId<SessionIdentity> session, HostControlArea area) =>
        Change(HostControlKind, Id(session), 1, HostInteractionCodec.Encode(new HostControlBinding(session, area.Key, area.CreationAction)));

    private ValueTask<WorkSessionAuthorization> CreateHostControlSessionAsync(HostRequest request, HostControlArea area,
        Func<bool> admitted, string refusal, CancellationToken token, bool originAdmitted = true) =>
        RunHostMutationAsync(request, area.CreationAction, (connection, transaction, intent, audit) =>
        {
            if (!originAdmitted || ReadSession(connection, request.SessionId) is not null || !admitted())
            { throw new InvalidOperationException(refusal); }
            return WriteHostControlSession(connection, transaction, intent, audit, area);
        }, token, admitted, requireIdle: false,
            // Published only after the commit succeeded; a rolled-back or uncertain commit never becomes live control.
            committed: session => liveControlSessions.Add(session.SessionId));

    private WorkSessionAuthorization WriteHostControlSession(SqliteConnection connection, SqliteTransaction transaction,
        HostTaskRecord intent, SecurityAuditEvent audit, HostControlArea area)
    {
        if (!ReferenceEquals(HostControlAreaForKey(area.Key), area) || !Same(audit.ActionId, area.CreationAction)
            || audit.Outcome != SecurityAuditOutcome.Succeeded)
        { throw new InvalidOperationException("Only the exact trusted host creator can create a control session."); }
        return WriteNewSession(connection, transaction, intent, audit,
            new SessionMetadata(intent.Request.SessionId, new(1), new(area.Name)) { NameSource = SessionNameSource.Protected },
            baseline: null, area);
    }

    private static void WriteHostControlArea(SqliteConnection connection, SqliteTransaction transaction,
        HostId<SessionIdentity> session, HostControlArea area, long sequence)
    {
        if (Execute(connection, transaction, """
            INSERT INTO host_control_sessions(session_id,area,digest,audit_sequence)
            SELECT $id,$area,$digest,$sequence WHERE NOT EXISTS (SELECT 1 FROM host_control_sessions WHERE session_id=$id);
            """, ("$id", Id(session)), ("$area", area.Key), ("$digest", HostControlChange(session, area).Digest),
            ("$sequence", sequence)) != 1)
        { throw new InvalidOperationException("The control session already has an area."); }
    }

    public ValueTask<WorkSessionAuthorization?> FindControlSessionAsync(string creationAction, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrEmpty(creationAction);
        var area = HostControlAreaForAction(creationAction)
            ?? throw new ArgumentException("Only a host control area's creation action identifies a reusable session.", nameof(creationAction));
        return new(Task.Run(() =>
        {
            // The lease is exclusive, so retention can't remove the session between finding and reserving it.
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            using var command = connection.CreateCommand();
            // A session that ever held a question or grant is never reused: a Session grant must not outlive its run.
            command.CommandText = """
                SELECT c.session_id,c.area,c.digest,c.audit_sequence FROM host_control_sessions c
                JOIN work_sessions s USING(session_id)
                WHERE c.area=$area AND s.state=0
                    AND NOT EXISTS(SELECT 1 FROM host_questions q WHERE q.session_id=c.session_id)
                    AND NOT EXISTS(SELECT 1 FROM scoped_grants g WHERE g.session_id=c.session_id)
                ORDER BY c.audit_sequence DESC LIMIT 1;
                """;
            command.Parameters.AddWithValue("$area", area.Key);
            HostId<SessionIdentity>? found = null;
            using (var reader = command.ExecuteReader())
            {
                if (reader.Read())
                {
                    var row = DecodeHostControl(reader);
                    if (!ReferenceEquals(row.Area, area))
                    { throw new InvalidDataException("The stored control session area has changed."); }
                    VerifyRetainedHostControl(connection, row, ReadAuditAnchor(connection).Sequence);
                    found = row.SessionId;
                }
            }
            token.ThrowIfCancellationRequested();
            if (found is not { } id || ReadSession(connection, id) is not { State: 0 } session)
            {
                database.VerifyFiles();
                return (WorkSessionAuthorization?)null;
            }
            liveControlSessions.Add(id);
            database.VerifyFiles();
            return session.Authority;
        }, token));
    }

    private sealed record HostControlRow(HostId<SessionIdentity> SessionId, HostControlArea Area, AuthorityChange Change, long AuditSequence);

    // Columns: session_id, area, digest, audit_sequence.
    private static HostControlRow DecodeHostControl(SqliteDataReader row)
    {
        if (!Guid.TryParseExact(row.GetString(0), "D", out var id) || id == Guid.Empty
            || HostControlAreaForKey(row.GetString(1)) is not { } area || row.GetInt64(3) <= 0)
        { throw new InvalidDataException("A stored control session area is not a trusted host area."); }
        var session = new HostId<SessionIdentity>(id);
        var change = HostControlChange(session, area);
        if (!Same(change.Digest, row.GetString(2)))
        { throw new InvalidDataException("The stored control session area has changed."); }
        return new(session, area, change, row.GetInt64(3));
    }

    /// <summary>Integrity only: a retained creation commit must still contain this exact area; it never grants control.</summary>
    private static void VerifyRetainedHostControl(SqliteConnection connection, HostControlRow row, long retainedAfter)
    {
        if (row.AuditSequence <= retainedAfter) { return; }
        var audit = ValidateRowAuthority(connection, row.AuditSequence, row.Change);
        if (audit.Request.SessionId != row.SessionId || audit.IntentRevision.Value != 1
            || audit.SessionGeneration.Value != 1 || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded
            || !Same(audit.Audit.ActionId, row.Area.CreationAction)
            || !audit.Changes.Contains(SessionChange(new(row.SessionId, new(1), true), 0)))
        { throw new InvalidDataException("A control session area differs from its retained creation commit."); }
    }

    private static void ValidateHostControlSessions(SqliteConnection connection)
    {
        var retainedAfter = ReadAuditAnchor(connection).Sequence;
        // Retained creation commits of sessions that currently have an area. A retained creation is the
        // mandatory witness: the area must point exactly at it, never at a substituted or pruned sequence.
        var creations = new Dictionary<string, long>(StringComparer.Ordinal);
        using (var created = connection.CreateCommand())
        {
            created.CommandText = """
                SELECT json_extract(c.value,'$.Id'),a.sequence FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                WHERE json_extract(c.value,'$.Kind')='session' AND json_extract(c.value,'$.Revision')=1
                    AND json_extract(c.value,'$.Id') IN (SELECT session_id FROM host_control_sessions);
                """;
            using var reader = created.ExecuteReader();
            while (reader.Read())
            {
                if (reader.IsDBNull(0) || !creations.TryAdd(reader.GetString(0), reader.GetInt64(1)))
                { throw new InvalidDataException("A control session has more than one retained creation commit."); }
            }
        }
        var rows = new Dictionary<string, HostControlRow>(StringComparer.Ordinal);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT c.session_id,c.area,c.digest,c.audit_sequence,s.state FROM host_control_sessions c
                LEFT JOIN work_sessions s USING(session_id);
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var row = DecodeHostControl(reader);
                if (reader.IsDBNull(4) || reader.GetInt64(4) == 2)
                { throw new InvalidDataException("A control session area has no current session."); }
                var key = Id(row.SessionId);
                var witnessed = creations.TryGetValue(key, out var creation);
                // Above the anchor the retained creation is mandatory; at or below it the creation must be pruned too.
                if (witnessed ? creation != row.AuditSequence : row.AuditSequence > retainedAfter)
                { throw new InvalidDataException("A control session area is not bound to its retained creation commit."); }
                VerifyRetainedHostControl(connection, row, retainedAfter);
                rows.Add(key, row);
            }
        }
        using var retained = connection.CreateCommand();
        retained.CommandText = """
            SELECT a.sequence,json_extract(c.value,'$.Id'),json_extract(c.value,'$.Digest'),s.state
            FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                LEFT JOIN work_sessions s ON s.session_id=json_extract(c.value,'$.Id')
            WHERE json_extract(c.value,'$.Kind')=$kind;
            """;
        retained.Parameters.AddWithValue("$kind", HostControlKind);
        using var changes = retained.ExecuteReader();
        while (changes.Read())
        {
            if (changes.IsDBNull(1) || changes.IsDBNull(2))
            { throw new InvalidDataException("A retained control session area is malformed."); }
            if (rows.TryGetValue(changes.GetString(1), out var row))
            {
                if (row.AuditSequence != changes.GetInt64(0) || !Same(row.Change.Digest, changes.GetString(2)))
                { throw new InvalidDataException("A control session area was duplicated or rolled back."); }
            }
            // Only a removed chat lawfully drops its area while the creation commit is retained.
            else if (changes.IsDBNull(3) || changes.GetInt64(3) != 2)
            { throw new InvalidDataException("A retained control session area lost its current state."); }
        }
    }
}