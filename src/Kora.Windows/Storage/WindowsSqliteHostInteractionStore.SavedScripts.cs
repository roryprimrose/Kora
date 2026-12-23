using System.Security.Cryptography;
using System.Text.Json;

using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ISavedScriptStore
{
    private static void SaveReviewedScript(SqliteConnection connection, SqliteTransaction transaction,
        HostInteractionSnapshot before, HostInteractionCommit commit, OperationGrant[] changes)
    {
        var grant = changes.SingleOrDefault(item => item.Revision.Value == 1 && item.Scope != OperationGrantScope.Once
            && SavedScriptInspection.IsModelReview(item.ApprovedProposal));
        if (grant is null && commit.SavedScript is null) { return; }
        if (grant is not { Status: OperationGrantStatus.Active } || commit.SavedScript is not { } script
            || commit.Audit.ActionId is not "approval.confirm"
            || commit.Decision is not { Outcome: HostInteractionOutcome.Approved,
                Question: { Status: QuestionStatus.Answered, Spec.SourceId: "script-review" } answer }
            || commit.Decision.Grant != grant || answer.Proposal != grant.ApprovedProposal
            || !commit.Snapshot.Questions.Contains(answer)
            || !before.Questions.Any(question => question.Status == QuestionStatus.Pending
                && question.Key.Next() == answer.Key && question.Proposal == answer.Proposal
                && question.Spec.Matches(answer.Spec)))
        { throw new InvalidDataException("A saved script requires its exact live review and new permission."); }

        script.Validate(grant.ApprovedProposal);
        var key = RandomNumberGenerator.GetBytes(32);
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(script);
        try
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16];
            var ciphertext = new byte[plaintext.Length];
            using var aes = new AesGcm(key, tag.Length);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, grant.Id.Value.ToByteArray());
            var id = Id(grant.Id);
            if (Execute(connection, transaction, """
                INSERT INTO saved_scripts(approval_id,scoped_id,wrapped_key,nonce,tag,ciphertext)
                VALUES($id,$scoped,$key,$nonce,$tag,$ciphertext);
                """, ("$id", id), ("$scoped", IsRetained(grant.Scope) ? DBNull.Value : id),
                ("$key", CurrentUserKeyProtection.Protect(key)), ("$nonce", nonce), ("$tag", tag),
                ("$ciphertext", ciphertext)) != 1)
            { throw new InvalidDataException("The script review could not be saved with its permission."); }
        }
        catch (CryptographicException error)
        { throw new IOException("The script review could not be protected for the current user.", error); }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public ValueTask<SavedScriptInspection?> ReadSavedScriptAsync(ExactGrantInspection inspected,
        HostId<SessionIdentity>? managementSession, Func<bool> admitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inspected);
        ArgumentNullException.ThrowIfNull(admitted);
        return new(Task.Run(() =>
        {
            if (!admitted() || !SavedScriptInspection.IsCurrent(inspected, managementSession)) { return null; }
            using var lease = database.AcquireReadLease(cancellationToken);
            var identity = RequireInspectionIdentity();
            using var connection = database.OpenReadOnly(cancellationToken);
            using var transaction = connection.BeginTransaction(deferred: true);
            _ = ReadAuditSnapshot(connection, identity, null);
            var current = ReadExactGrant(connection, inspected.Grant.Id, identity);
            if (current != inspected || current.Grant.ApprovedProposal.Binding.Target != inspected.Grant.ApprovedProposal.Binding.Target
                || !admitted()) { return null; }
            var script = ReadProtectedScript(connection, current.Grant);
            database.VerifyFiles();
            cancellationToken.ThrowIfCancellationRequested();
            return Same(identity, RequireInspectionIdentity()) && admitted() ? script : null;
        }, cancellationToken));
    }

    private static SavedScriptInspection? ReadProtectedScript(SqliteConnection connection, OperationGrant grant)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT scoped_id,wrapped_key,nonce,tag,ciphertext FROM saved_scripts WHERE approval_id=$id;
            """;
        command.Parameters.AddWithValue("$id", Id(grant.Id));
        using var row = command.ExecuteReader();
        if (!row.Read()) { return null; }
        if (row.IsDBNull(0) != IsRetained(grant.Scope)
            || !row.IsDBNull(0) && !Same(row.GetString(0), Id(grant.Id))
            || row.GetBytes(1, 0, null, 0, 0) is < 1 or > 4096
            || row.GetBytes(2, 0, null, 0, 0) != 12 || row.GetBytes(3, 0, null, 0, 0) != 16
            || row.GetBytes(4, 0, null, 0, 0) is < 1 or > 262144)
        { throw new InvalidDataException("The saved script envelope is invalid."); }
        byte[]? key = null;
        var ciphertext = row.GetFieldValue<byte[]>(4);
        var plaintext = new byte[ciphertext.Length];
        try
        {
            key = CurrentUserKeyProtection.Unprotect(row.GetFieldValue<byte[]>(1));
            if (key.Length != 32) { throw new InvalidDataException("The saved script key is invalid."); }
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(row.GetFieldValue<byte[]>(2), ciphertext, row.GetFieldValue<byte[]>(3), plaintext,
                grant.Id.Value.ToByteArray());
            var script = JsonSerializer.Deserialize<SavedScriptInspection>(plaintext)
                ?? throw new InvalidDataException("The saved script is missing.");
            script.Validate(grant.ApprovedProposal);
            return script;
        }
        catch (Exception error) when (error is CryptographicException or JsonException)
        { throw new InvalidDataException("The saved script could not be verified for this permission.", error); }
        finally
        {
            if (key is not null) { CryptographicOperations.ZeroMemory(key); }
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
