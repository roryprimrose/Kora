using System.Security.Cryptography;
using System.Text;

using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Providers;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IAutomationStore
{
    // Even a full page of linked runs leaves room for a maximally escaped prompt and provider profile.
    private const int AutomationRunsPerPage = 256;

    internal const string AutomationTable = """
        CREATE TABLE automations(
            automation_id TEXT NOT NULL,
            revision INTEGER NOT NULL CHECK(revision>0),
            wrapped_key BLOB,
            nonce BLOB NOT NULL CHECK(length(nonce)=12),
            tag BLOB NOT NULL CHECK(length(tag)=16),
            ciphertext BLOB NOT NULL CHECK(length(ciphertext) BETWEEN 1 AND 131072),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence),
            page INTEGER NOT NULL CHECK(page>=0),
            CHECK((page=0 AND wrapped_key IS NOT NULL AND length(wrapped_key) BETWEEN 1 AND 4096)
                OR (page>0 AND wrapped_key IS NULL)),
            PRIMARY KEY(automation_id,page)) STRICT
        """;

    public ValueTask<WorkSessionAuthorization> CreateAutomationControlAsync(HostRequest request,
        Func<bool> admitted, CancellationToken token) =>
        RunHostMutationAsync(request, AutomationWrite.ControlSessionAction, (connection, transaction, intent, audit) =>
        {
            if (ReadSession(connection, request.SessionId) is not null || !admitted())
            { throw new InvalidOperationException("Automation control session admission changed."); }
            return WriteNamedHostSession(connection, transaction, intent, audit, request.SessionId, "Automations");
        }, token, admitted, requireIdle: false);

    public Task<AutomationRunStatus> RecoverAutomationRunAsync(HostId<SessionIdentity> session, CancellationToken token) =>
        Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            return ReadScheduledTerminal(connection, session) is { } message
                ? AutomationDispatchResult.Classify(message) : AutomationRunStatus.Uncertain;
        }, token);

    private static ConversationMessage? ReadScheduledTerminal(SqliteConnection connection, HostId<SessionIdentity> session)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload,audit_sequence FROM conversation_messages WHERE session_id=$id AND sequence=1;";
        command.Parameters.AddWithValue("$id", Id(session));
        using var row = command.ExecuteReader();
        if (!row.Read()) { return null; }
        var message = DecodeConversationMessage(connection, row.GetString(0), row.GetInt64(1));
        var task = ReadTask(connection, message.Request.TaskId);
        return message.Request.SessionId == session && message.Request.Origin == RequestOrigin.Scheduled
            && task is { IsTerminal: true } && task.Request == message.Request && task.State == message.ExpectedTaskState
            ? message : null;
    }

    public Task<IReadOnlyList<AutomationRecord>> ReadAutomationsAsync(CancellationToken token) =>
        Task.Run<IReadOnlyList<AutomationRecord>>(() =>
        {
            using var lease = database.AcquireReadLease(token);
            using var connection = Open(created: false, token);
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT automation_id,revision,wrapped_key,nonce,tag,ciphertext,audit_sequence,page
                FROM automations ORDER BY automation_id,page;
                """;
            using var rows = command.ExecuteReader();
            var result = new List<AutomationRecord>();
            while (rows.Read())
            {
                token.ThrowIfCancellationRequested();
                var record = ReadAutomation(connection, rows, token);
                bool Retained(HostId<SessionIdentity> session) => ReadSession(connection, session) is { State: 0 or 1 };
                var history = record.Entry.History.Where(run => run.Status == AutomationRunStatus.Running
                    || run.SessionId is not { } session || Retained(session)).ToArray();
                result.Add(record with
                {
                    Entry = record.Entry with { History = history },
                    BlockedSessionId = record.BlockedSessionId is { } blocked && Retained(blocked) ? blocked : null,
                });
            }
            database.VerifyFiles();
            return result;
        }, token);

    public async ValueTask CommitAutomationAsync(HostRequest request, SessionPermissionPolicy expected,
        AutomationWrite write, Func<bool> admitted, CancellationToken token)
    {
        write.Validate();
        await RunHostMutationAsync(request, write.Action, (connection, transaction, intent, audit) =>
        {
            var session = RequireSession(connection, request.SessionId).Authority;
            if (request.InvocationId is not null || !session.IsActive || intent.State != HostTaskState.IntentRecorded
                || intent.Revision.Value != 1 || ReadSessionPermission(connection, session) != expected
                || (AutomationWrite.IsSystemAction(write.Action) ? request.Origin != RequestOrigin.HostSystem
                    : request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)) || !admitted())
            { throw new InvalidOperationException("The automation lost its original input or session permission."); }
            var id = write.Id.ToString("D");
            if (write.Replacement is { } record)
            {
                if (Same(write.Action, "automation.bind") && (record.Entry.History.Count == 0
                    || record.Entry.History[0]?.SessionId is not { } bound
                    || ReadSession(connection, bound) is not null))
                { throw new InvalidOperationException("The scheduled session identity is not fresh."); }
                WriteAutomation(connection, transaction, intent, session, expected, audit, record, write.ExpectedRevision, token);
            }
            else
            {
                if (Execute(connection, transaction, "DELETE FROM automations WHERE automation_id=$id AND revision=$revision;",
                    ("$id", id), ("$revision", write.ExpectedRevision)) < 1)
                { throw new InvalidOperationException("The automation changed before deletion."); }
                AppendAudit(connection, transaction, intent, session, audit,
                    changes: [Change("automation", id, checked(write.ExpectedRevision + 1), "deleted")],
                    requestedAudit: audit.WithOutcome(SecurityAuditOutcome.Requested), permissionPolicy: expected);
            }
            return true;
        }, token, admitted, requireIdle: false).ConfigureAwait(false);
    }

    private void WriteAutomation(SqliteConnection connection, SqliteTransaction transaction, HostTaskRecord intent,
        WorkSessionAuthorization session, SessionPermissionPolicy policy, SecurityAuditEvent audit,
        AutomationRecord record, long expectedRevision, CancellationToken token)
    {
        var plaintext = Encoding.UTF8.GetBytes(HostInteractionCodec.Encode(AutomationPayload.From(record)));
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16];
            var ciphertext = new byte[plaintext.Length];
            using var aes = new AesGcm(key, tag.Length);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, record.Entry.Id.ToByteArray());
            var id = record.Entry.Id.ToString("D");
            var sequence = AppendAudit(connection, transaction, intent, session, audit,
                changes: [Change("automation", id, record.Entry.Revision, Convert.ToBase64String(ciphertext))],
                requestedAudit: audit.WithOutcome(SecurityAuditOutcome.Requested), permissionPolicy: policy);
            var sql = expectedRevision == 0
                ? "INSERT INTO automations VALUES($id,$revision,$key,$nonce,$tag,$ciphertext,$audit,0) ON CONFLICT DO NOTHING;"
                : """
                  UPDATE automations SET revision=$revision,wrapped_key=$key,nonce=$nonce,tag=$tag,
                      ciphertext=$ciphertext,audit_sequence=$audit WHERE automation_id=$id AND revision=$revision-1 AND page=0;
                  """;
            if (Execute(connection, transaction, sql, ("$id", id), ("$revision", record.Entry.Revision),
                ("$key", CurrentUserKeyProtection.Protect(key)), ("$nonce", nonce), ("$tag", tag),
                ("$ciphertext", ciphertext), ("$audit", sequence)) != 1)
            { throw new InvalidOperationException("The automation changed before the write."); }
            Execute(connection, transaction, "DELETE FROM automations WHERE automation_id=$id AND page>0;", ("$id", id));
            var page = 0;
            foreach (var runs in record.Entry.History.Skip(AutomationRunsPerPage).Chunk(AutomationRunsPerPage))
            {
                token.ThrowIfCancellationRequested();
                page++;
                var bytes = Encoding.UTF8.GetBytes(HostInteractionCodec.Encode(new HistoryPage(page, runs)));
                try
                {
                    RandomNumberGenerator.Fill(nonce);
                    ciphertext = new byte[bytes.Length];
                    aes.Encrypt(nonce, bytes, ciphertext, tag, record.Entry.Id.ToByteArray());
                    if (Execute(connection, transaction,
                        "INSERT INTO automations VALUES($id,$revision,NULL,$nonce,$tag,$ciphertext,$audit,$page);",
                        ("$id", id), ("$revision", record.Entry.Revision), ("$nonce", nonce), ("$tag", tag),
                        ("$ciphertext", ciphertext), ("$audit", sequence), ("$page", page)) != 1)
                    { throw new InvalidDataException("The automation history could not be saved."); }
                }
                finally { CryptographicOperations.ZeroMemory(bytes); }
            }
        }
        catch (CryptographicException error)
        { throw new IOException("The automation could not be protected for the current user.", error); }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static AutomationRecord ReadAutomation(SqliteConnection connection, SqliteDataReader row, CancellationToken token)
    {
        var id = ParseId(row.GetString(0));
        var revision = row.GetInt64(1);
        var sequence = row.GetInt64(6);
        if (row.GetInt64(7) != 0 || row.IsDBNull(2) || row.GetBytes(2, 0, null, 0, 0) is < 1 or > 4096)
        { throw new InvalidDataException("The saved automation envelope is invalid."); }
        var ciphertext = AutomationCiphertext(row);
        ValidateRowAuthority(connection, sequence,
            Change("automation", id.ToString("D"), revision, Convert.ToBase64String(ciphertext)));
        var plaintext = new byte[ciphertext.Length];
        byte[]? key = null;
        try
        {
            key = CurrentUserKeyProtection.Unprotect(row.GetFieldValue<byte[]>(2));
            if (key.Length != 32) { throw new InvalidDataException("The automation key is invalid."); }
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(row.GetFieldValue<byte[]>(3), ciphertext, row.GetFieldValue<byte[]>(4), plaintext, id.ToByteArray());
            var payload = HostInteractionCodec.Decode<AutomationPayload>(Encoding.UTF8.GetString(plaintext));
            if (payload.RunCount < 0 || payload.History is null
                || payload.History.Count != Math.Min(payload.RunCount, AutomationRunsPerPage))
            { throw new InvalidDataException("The saved automation history is incomplete."); }
            // The audited root binds the exact count and a fresh key per revision. Authenticate every
            // continuation against that key and its position before exposing even the live cursor.
            var history = payload.History.ToList();
            for (var page = 1; history.Count < payload.RunCount; page++)
            {
                token.ThrowIfCancellationRequested();
                if (!row.Read() || ParseId(row.GetString(0)) != id || row.GetInt64(1) != revision
                    || !row.IsDBNull(2) || row.GetInt64(6) != sequence || row.GetInt64(7) != page)
                { throw new InvalidDataException("A saved automation history page is missing or stale."); }
                var encrypted = AutomationCiphertext(row);
                var bytes = new byte[encrypted.Length];
                try
                {
                    aes.Decrypt(row.GetFieldValue<byte[]>(3), encrypted, row.GetFieldValue<byte[]>(4), bytes, id.ToByteArray());
                    var part = HostInteractionCodec.Decode<HistoryPage>(Encoding.UTF8.GetString(bytes));
                    if (part.Page != page || part.Runs is null
                        || part.Runs.Length != Math.Min(AutomationRunsPerPage, payload.RunCount - history.Count))
                    { throw new InvalidDataException("A saved automation history page is invalid."); }
                    history.AddRange(part.Runs);
                }
                finally { CryptographicOperations.ZeroMemory(bytes); }
            }
            var record = (payload with { History = history }).Restore();
            record.Validate();
            if (record.Entry.Id != id || record.Entry.Revision != revision)
            { throw new InvalidDataException("The saved automation identity or revision changed."); }
            return record;
        }
        catch (ConversationCredentialException error)
        { throw new InvalidDataException("The saved automation failed credential screening.", error); }
        catch (CryptographicException error)
        { throw new InvalidDataException("The saved automation could not be verified for this user.", error); }
        finally
        {
            if (key is not null) { CryptographicOperations.ZeroMemory(key); }
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static byte[] AutomationCiphertext(SqliteDataReader row)
    {
        if (row.GetBytes(3, 0, null, 0, 0) != 12 || row.GetBytes(4, 0, null, 0, 0) != 16
            || row.GetBytes(5, 0, null, 0, 0) is < 1 or > 131072)
        { throw new InvalidDataException("The encrypted automation page is invalid."); }
        return row.GetFieldValue<byte[]>(5);
    }

    private sealed record HistoryPage(int Page, AutomationRun[] Runs);

    // Model-bound choices omit the default catalogue revision. Keep their canonical schema with the profile owner.
    private sealed record AutomationPayload(Guid Id, long Revision, string Name, string Prompt, AutomationSchedule Schedule,
        string Profile, bool Paused, DateTimeOffset? NextUtc, DateTimeOffset? MissedUtc, List<AutomationRun> History,
        DateTimeOffset? ConsumedUtc, Guid? ClaimId, HostId<SessionIdentity>? BlockedSessionId, int RunCount)
    {
        internal static AutomationPayload From(AutomationRecord record)
        {
            var entry = record.Entry;
            var draft = entry.Draft;
            return new(entry.Id, entry.Revision, draft.Name, draft.Prompt, draft.Schedule,
                new ProviderProfilePreferences(draft.Model.Service, [draft.Model]).Serialize(),
                entry.Paused, entry.NextUtc, entry.MissedUtc, entry.History.Take(AutomationRunsPerPage).ToList(),
                record.ConsumedUtc, record.ClaimId, record.BlockedSessionId, entry.History.Count);
        }

        internal AutomationRecord Restore()
        {
            var profile = ProviderProfilePreferences.Parse(Profile ?? throw new InvalidDataException("Missing automation model."));
            if (profile.Tuples.Count != 1 || profile.For(profile.Service) is not { } model)
            { throw new InvalidDataException("A single saved automation model is required."); }
            return new(new(Id, Revision, new(Name, Prompt, Schedule, model), Paused, NextUtc, MissedUtc, History),
                ConsumedUtc, ClaimId, BlockedSessionId);
        }
    }

    private static bool ValidateAutomationAudit(AuthorityAudit audit)
    {
        var system = AutomationWrite.IsSystemAction(audit.Audit.ActionId);
        if (!system && !AutomationWrite.IsManagementAction(audit.Audit.ActionId))
        {
            if (audit.Changes.Any(change => Same(change.Kind, "automation")))
            { throw new InvalidDataException("Automation changes require an automation action."); }
            return false;
        }
        if (audit.Request.InvocationId is not null || (system ? audit.Request.Origin != RequestOrigin.HostSystem
                : audit.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
            || audit.Audit.Initiator != (system ? SecurityAuditInitiator.System : audit.Request.Origin == RequestOrigin.LocalUi
                ? SecurityAuditInitiator.TypedCommand : SecurityAuditInitiator.VoiceCommand)
            || audit.PermissionPolicy is not { } policy || policy.SessionId != audit.Request.SessionId
            || policy.Generation != audit.SessionGeneration || policy.Revision.Value <= 0 || !Enum.IsDefined(policy.Level)
            || audit.RequestedGrantRevision is not null || audit.RequestedGrants is not null || audit.ApprovalId is not null
            || audit.QuestionId is not null || audit.Audit.ApprovalId is not null || audit.Outcome is not null
            || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded || audit.Changes is not [{ Kind: "automation" }])
        { throw new InvalidDataException("Automation changes require exact session authority without grants."); }
        return true;
    }
}
