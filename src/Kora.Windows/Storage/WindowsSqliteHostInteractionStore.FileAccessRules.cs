using System.Collections.Immutable;

using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IFileAccessRuleStore
{
    private const string FileAccessRuleKind = "file-access-rule";
    private static readonly string[] FileAccessActions =
    [
        "file-access.decide", "file-access.use", "file-access.deny", "file-access.automatic", "file-access.release-run",
        "file-access.content-revoke", "file-access.revoke", "file-access.narrow", "file-access.revoke-batch",
    ];

    // Additive: every existing row, audit hash and Perpetual grant is kept byte-for-byte.
    private void MigrateFileAccessRules(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateAuthority(connection);
        using var prior = connection.CreateCommand();
        prior.Transaction = transaction;
        prior.CommandText = """
            SELECT 1 FROM security_audit_events a, json_each(a.envelope,'$.Changes') c
            WHERE json_extract(c.value,'$.Kind')='file-access-rule' LIMIT 1;
            """;
        if (prior.ExecuteScalar() is not null)
        { throw new InvalidDataException("A downgraded schema cannot replace committed file-access rules."); }
        token.ThrowIfCancellationRequested();
        Execute(connection, transaction, HostInteractionSchema.FileAccessRuleTable);
        checkpoint?.BeforeCommit(connection, transaction);
    }

    public ValueTask<FileAccessRuleCommit?> TransactAsync(HostRequest request, FileAccessRuleSelector selector,
        Func<FileAccessRuleSnapshot, FileAccessRuleCommit?> transition, Func<bool> admitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(transition);
        ArgumentNullException.ThrowIfNull(admitted);
        RequireLive(request);
        return new(Task.Run(() =>
        {
            // The terminal outcome is decided by the transition; the correlation is fixed before any storage work.
            var correlation = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
                "file-access.decide", SecurityAuditOutcome.Requested, SecurityAuditInitiator.System, Id(request.TaskId));
            using var activity = HostActivity.BeginAudit(request, correlation);
            try
            {
                var result = tasks.WithCommittedIntent(request, (connection, intent) =>
                {
                    using var storage = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Storage);
                    RequireValidatedAuthority(connection);
                    using var transaction = connection.BeginTransaction();
                    var session = RequireSession(connection, request.SessionId).Authority;
                    var level = session.IsActive ? ReadSessionPermission(connection, session).Level : SessionPermissionLevel.ReviewAll;
                    var snapshot = new FileAccessRuleSnapshot(session, level, ReadActiveFileAccessRules(connection, selector));
                    var commit = transition(snapshot);
                    if (commit is null)
                    {
                        storage.Complete(HostOperationOutcome.Completed);
                        return null;
                    }
                    commit.Validate(snapshot, request, selector);
                    var audit = new SecurityAuditEvent(correlation.CorrelationId, SecurityAuditCategory.SecurityApproval,
                        commit.ActionId, commit.Outcome, commit.Initiator, Id(request.TaskId), reasonCode: commit.ReasonCode);
                    var payloads = commit.Rules.Select(rule => (Rule: rule, Payload: HostInteractionCodec.Encode(rule))).ToArray();
                    var sequence = AppendAudit(connection, transaction, intent, session, audit,
                        changes: [.. payloads.Select(item => FileAccessChange(item.Rule, item.Payload))],
                        fileAccessRequestedRules: commit.ReviewedRules.IsDefault ? null
                            : [.. commit.ReviewedRules.Select(rule => FileAccessChange(rule, HostInteractionCodec.Encode(rule)))]);
                    foreach (var (rule, payload) in payloads)
                    {
                        WriteFileAccessRule(connection, transaction, rule, payload, sequence);
                        if (rule.Lifetime == OperationGrantScope.Session)
                        { changedPermissions.GetOrCreateValue(transaction).Add(rule.SessionId); }
                    }
                    Commit(transaction, request, cancellationToken, admitted);
                    storage.Complete(HostOperationOutcome.Completed);
                    return commit;
                }, cancellationToken);
                activity.Complete(HostOperationOutcome.Completed);
                return result;
            }
            catch (OperationCanceledException)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                throw;
            }
            catch
            {
                activity.Complete(HostOperationOutcome.Failed);
                throw;
            }
        }, cancellationToken));
    }

    public ValueTask<FileAccessRulePage> ReadActivePageAsync(HostId<ApprovalIdentity>? after, CancellationToken cancellationToken)
    {
        after?.Validate();
        return new(Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            var identity = RequireInspectionIdentity();
            using var connection = database.OpenReadOnly(cancellationToken);
            RequireValidatedAuthority(connection);
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT rule_id,source_partition,skill_id,revision,active,payload,audit_sequence FROM file_access_rules
                WHERE active=1 AND rule_id>$after ORDER BY rule_id LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$after", after is { } cursor ? Id(cursor) : string.Empty);
            command.Parameters.AddWithValue("$limit", FileAccessRulePage.MaximumRules + 1);
            var rules = ImmutableArray.CreateBuilder<FileAccessRule>();
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read()) { rules.Add(DecodeFileAccessRule(connection, reader)); }
            }
            cancellationToken.ThrowIfCancellationRequested();
            database.VerifyFiles();
            if (!Same(identity, RequireInspectionIdentity()))
            { throw new InvalidDataException("File-access rule storage changed during inspection."); }
            var more = rules.Count > FileAccessRulePage.MaximumRules;
            var page = rules.Take(FileAccessRulePage.MaximumRules).ToImmutableArray();
            return new FileAccessRulePage(page, more ? page[^1].Id : null);
        }, cancellationToken));
    }

    private static ImmutableArray<FileAccessRule> ReadActiveFileAccessRules(SqliteConnection connection, FileAccessRuleSelector selector)
    {
        using var command = connection.CreateCommand();
        if (selector.RuleId is { } id)
        {
            command.CommandText = """
                SELECT rule_id,source_partition,skill_id,revision,active,payload,audit_sequence FROM file_access_rules
                WHERE active=1 AND rule_id=$id;
                """;
            command.Parameters.AddWithValue("$id", Id(id));
        }
        else if (!selector.RuleIds.IsEmpty)
        {
            var parameters = selector.RuleIds.Select((_, index) => "$rule" + index).ToArray();
            command.CommandText = """
                SELECT rule_id,source_partition,skill_id,revision,active,payload,audit_sequence FROM file_access_rules
                WHERE active=1 AND rule_id IN (
                """ + string.Join(",", parameters) + ") ORDER BY rule_id;";
            for (var index = 0; index < parameters.Length; index++)
            { command.Parameters.AddWithValue(parameters[index], Id(selector.RuleIds[index])); }
        }
        else
        {
            command.CommandText = """
                SELECT rule_id,source_partition,skill_id,revision,active,payload,audit_sequence FROM file_access_rules
                WHERE active=1 AND source_partition=$source AND skill_id=$skill ORDER BY rule_id;
                """;
            command.Parameters.AddWithValue("$source", selector.Script!.SourcePartition);
            command.Parameters.AddWithValue("$skill", selector.Script.SkillId);
        }
        using var reader = command.ExecuteReader();
        var rules = ImmutableArray.CreateBuilder<FileAccessRule>();
        while (reader.Read()) { rules.Add(DecodeFileAccessRule(connection, reader)); }
        return rules.ToImmutable();
    }

    private static FileAccessRule DecodeFileAccessRule(SqliteConnection connection, SqliteDataReader reader)
    {
        var payload = reader.GetString(5);
        var rule = HostInteractionCodec.Decode<FileAccessRule>(payload);
        rule.Validate();
        if (!Same(reader.GetString(0), Id(rule.Id)) || !Same(reader.GetString(1), rule.Script.SourcePartition)
            || !Same(reader.GetString(2), rule.Script.SkillId) || reader.GetInt64(3) != rule.Revision.Value
            || reader.GetInt64(4) != (rule.IsActive ? 1 : 0) || !Same(payload, HostInteractionCodec.Encode(rule)))
        { throw new InvalidDataException("The persisted file-access rule identity or projection is invalid."); }
        ValidateRowAuthority(connection, reader.GetInt64(6), FileAccessChange(rule, payload));
        return rule;
    }

    private static AuthorityChange FileAccessChange(FileAccessRule rule, string payload) =>
        Change(FileAccessRuleKind, Id(rule.Id), rule.Revision.Value, payload);

    private static void WriteFileAccessRule(SqliteConnection connection, SqliteTransaction transaction, FileAccessRule rule,
        string payload, long sequence) =>
        Execute(connection, transaction, """
            INSERT INTO file_access_rules VALUES($id,$source,$skill,$revision,$active,$payload,$audit)
            ON CONFLICT(rule_id) DO UPDATE SET revision=excluded.revision,active=excluded.active,
                payload=excluded.payload,audit_sequence=excluded.audit_sequence;
            """, ("$id", Id(rule.Id)), ("$source", rule.Script.SourcePartition), ("$skill", rule.Script.SkillId),
            ("$revision", rule.Revision.Value), ("$active", rule.IsActive ? 1 : 0), ("$payload", payload), ("$audit", sequence));

    private static void ValidateFileAccessRules(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT rule_id,source_partition,skill_id,revision,active,payload,audit_sequence FROM file_access_rules;";
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read()) { _ = DecodeFileAccessRule(connection, reader); }
        }
        command.CommandText = """
            SELECT 1 FROM (
                SELECT json_extract(c.value,'$.Id') id,MAX(a.sequence) sequence
                FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                WHERE json_extract(c.value,'$.Kind')='file-access-rule' GROUP BY json_extract(c.value,'$.Id')
            ) latest LEFT JOIN file_access_rules r ON r.rule_id=latest.id
            WHERE r.audit_sequence IS NULL OR r.audit_sequence<>latest.sequence LIMIT 1;
            """;
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("A committed file-access rule is missing or stale."); }
    }

    // File-access audits carry only rule changes and their own terminal outcome; they never mint grants or questions.
    private static void ValidateFileAccessAudit(AuthorityAudit audit)
    {
        var fileAccess = audit.Audit.ActionId.StartsWith("file-access.", StringComparison.Ordinal);
        var ruleChanges = audit.Changes.Count(change => Same(change.Kind, FileAccessRuleKind));
        if (!fileAccess)
        {
            if (ruleChanges != 0 || audit.FileAccessRequestedRules is not null)
            { throw new InvalidDataException("Only file-access audits may change file-access rules."); }
            return;
        }
        if (!FileAccessActions.Contains(audit.Audit.ActionId, StringComparer.Ordinal)
            || ruleChanges != audit.Changes.Length
            || audit.Audit.Outcome is not (SecurityAuditOutcome.Succeeded or SecurityAuditOutcome.Denied or SecurityAuditOutcome.Failed)
            || audit.Audit.ReasonCode is null || audit.Audit.ApprovalId is not null || audit.Audit.AutomaticApproval is not null
            || audit.RequestedAudit is not null || audit.RequestedGrantRevision is not null || audit.RequestedGrants is not null
            || audit.Outcome is not null || audit.QuestionId is not null || audit.ApprovalId is not null)
        { throw new InvalidDataException("A file-access audit is malformed or claims unrelated authority."); }
        var batch = Same(audit.Audit.ActionId, "file-access.revoke-batch");
        if (batch != (audit.FileAccessRequestedRules is not null)
            || batch && (audit.Request.InvocationId is not null
                || audit.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || audit.Audit.Initiator != (audit.Request.Origin == RequestOrigin.ActivatedVoice
                    ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser)
                || audit.FileAccessRequestedRules!.Length is < 1 or > FileAccessRulePage.MaximumRules
                || audit.FileAccessRequestedRules.Any(change => !IsValidAuthorityChange(change) || !Same(change.Kind, FileAccessRuleKind))
                || audit.FileAccessRequestedRules.Select(change => change.Id).Distinct(StringComparer.Ordinal).Count()
                    != audit.FileAccessRequestedRules.Length
                || audit.Audit.Outcome == SecurityAuditOutcome.Denied
                    && (ruleChanges != 0 || !Same(audit.Audit.ReasonCode, "file-access-preview-changed"))
                || audit.Audit.Outcome == SecurityAuditOutcome.Succeeded
                    && (!Same(audit.Audit.ReasonCode, FileAccessRule.RemovedReason) || ruleChanges != audit.FileAccessRequestedRules.Length
                        || audit.FileAccessRequestedRules.Any(before => !audit.Changes.Any(after => Same(before.Id, after.Id)
                            && before.Revision < long.MaxValue && after.Revision == before.Revision + 1)))
                || audit.Audit.Outcome == SecurityAuditOutcome.Failed))
        { throw new InvalidDataException("File-access batch audit does not certify the complete original-user selection."); }
    }
}
