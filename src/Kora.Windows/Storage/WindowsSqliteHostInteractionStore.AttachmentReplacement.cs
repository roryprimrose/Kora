using System.Security.Cryptography;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    public ValueTask<SessionFileAttachment> Replace(HostRequest request, SessionFileRemoval previous,
        LocalFileRevision revision, ReadOnlyMemory<byte> originalBytes, Func<bool> admitted, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(admitted);
        RequireLive(request);
        return new(Task.Run(() =>
        {
            var requested = ReplacementAudit(request, SecurityAuditOutcome.Requested);
            using var operation = HostActivity.BeginAudit(request, requested);
            try
            {
                var result = tasks.WithCommittedIdleIntent(request, (connection, intent) =>
                {
                    RequireValidatedAuthority(connection);
                    RequireFreshMetadataIntent(intent);
                    var old = RequireReplacementTarget(connection, request, previous, revision, admitted);
                    var validated = LocalFileRevision.Restore(revision.Review, originalBytes.Span, revision.AdmittedAt, revision.Reference);
                    if (!Same(validated.Text, revision.Text))
                    {
                        throw new InvalidDataException("The replacement projection must match authoritative original bytes.");
                    }
                    // The typed replacement hold is durable before attempting the swap. If COMMIT is
                    // uncertain, even a still-old row is held for exact native inspection.
                    var held = old.State.Next(AttachmentPhase.ReplacementRequested, old.Revision, request.TaskId);
                    using (var preflight = connection.BeginTransaction())
                    {
                        var sequence = AppendAudit(connection, preflight, intent,
                            RequireSession(connection, request.SessionId).Authority, requested, changes: [held.Binding()]);
                        WriteAttachmentState(connection, preflight, old.State, held, sequence);
                        Commit(preflight, request, token, admitted);
                    }
                    var storageRevision = checked(old.Revision + 1);
                    var descriptor = new AttachmentData(1, ReadMemoryProfile(connection), request.SessionId, previous.Generation,
                        revision.Reference, revision.Review.ReviewId, revision.Review.Request, revision.Review.Metadata,
                        revision.AdmittedAt, SessionFileAttachment.Projection, AttachmentMediaType(revision.Review.Metadata.CanonicalPath));
                    try
                    {
                        var swapping = ReplacementAudit(request, SecurityAuditOutcome.Requested);
                        using var swap = HostActivity.BeginAudit(request, swapping);
                        using var transaction = connection.BeginTransaction();
                        var current = RequireReplacementTarget(connection, request, previous, revision, admitted, ownPending: true);
                        var unverified = current.State.Next(AttachmentPhase.CopyUnverified, storageRevision, request.TaskId);
                        Execute(connection, transaction, "PRAGMA secure_delete=ON; PRAGMA journal_size_limit=0;");
                        var sequence = AppendAudit(connection, transaction, intent,
                            RequireSession(connection, request.SessionId).Authority, swapping,
                            changes: [AttachmentChange(descriptor, storageRevision), unverified.Binding()]);
                        var bytes = originalBytes.ToArray();
                        try { WriteAttachment(connection, transaction, descriptor, storageRevision, bytes, sequence); }
                        finally { CryptographicOperations.ZeroMemory(bytes); }
                        WriteAttachmentState(connection, transaction, current.State, unverified, sequence);
                        Commit(transaction, request, token, admitted);
                        swap.Complete(HostOperationOutcome.Completed);
                    }
                    catch (Exception exception) when (exception is not (InteractionCommitUncertainException or SqliteException))
                    {
                        // The transaction has rolled back. Release only this request's exact hold on the
                        // still-old copy; any other state keeps its hold for inspection.
                        var failed = ReplacementAudit(request, SecurityAuditOutcome.Failed);
                        using var failure = HostActivity.BeginAudit(request, failed);
                        using var transaction = connection.BeginTransaction();
                        var current = ReadAttachmentState(connection, request.SessionId);
                        var released = current is { Phase: AttachmentPhase.ReplacementRequested } && current.Task == request.TaskId
                            && current.StorageRevision == old.Revision
                            ? current.Next(AttachmentPhase.Published, old.Revision) : null;
                        var sequence = AppendAudit(connection, transaction, intent,
                            RequireSession(connection, request.SessionId).Authority, failed,
                            changes: released is null ? [] : [released.Binding()]);
                        if (released is not null) { WriteAttachmentState(connection, transaction, current, released, sequence); }
                        Commit(transaction, request, CancellationToken.None);
                        failure.Complete(HostOperationOutcome.Failed);
                        throw;
                    }
                    try
                    {
                        // Keep the task/database lease through connection release and both phases.
                        connection.Close();
                        checkpoint?.BeforeAttachmentCopyVerification();
                        database.ClearCommittedJournal();
                        database.RequireEmptyArtifactInventory();
                        using var certified = database.Open(created: false, token);
                        ValidateAuthority(certified);
                        var row = ReadAttachmentRow(certified, request.SessionId)
                            ?? throw new InvalidDataException("The committed replacement lost its exact row.");
                        if (row.State is not { Phase: AttachmentPhase.CopyUnverified } || row.State.Task != request.TaskId
                            || row.Revision != storageRevision || row.Data.Reference != revision.Reference)
                        {
                            throw new InvalidDataException("Copy certification does not own the captured revision.");
                        }
                        var terminal = ReplacementAudit(request, SecurityAuditOutcome.Succeeded);
                        using var certification = HostActivity.BeginAudit(request, terminal);
                        using var transaction = certified.BeginTransaction();
                        var completed = intent.Next(HostTaskState.Succeeded);
                        var published = row.State.Next(AttachmentPhase.Published, row.Revision);
                        var sequence = AppendAudit(certified, transaction, intent,
                            RequireSession(certified, request.SessionId).Authority, terminal,
                            changes: [AttachmentChange(row.Data, row.Revision), published.Binding(), TaskChange(completed)]);
                        Execute(certified, transaction, "UPDATE session_file SET audit_sequence=$audit WHERE session_id=$id;",
                            ("$audit", sequence), ("$id", Id(request.SessionId)));
                        WriteAttachmentState(certified, transaction, row.State, published, sequence);
                        WindowsSqliteHostTaskStore.WriteTask(certified, transaction, completed);
                        TouchActivity(certified, transaction, request.SessionId);
                        Commit(transaction, request, token, admitted);
                        certification.Complete(HostOperationOutcome.Completed);
                    }
                    catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException)
                    {
                        // Generic control bookkeeping must not mark a committed, held swap Denied.
                        throw new IOException("The swap committed but certification is held. Inspect exact copy recovery.", exception);
                    }
                    return new SessionFileAttachment(request.SessionId, previous.Generation, new(storageRevision), validated);
                }, token);
                operation.Complete(HostOperationOutcome.Completed);
                return result;
            }
            catch (OperationCanceledException)
            {
                operation.Complete(HostOperationOutcome.Cancelled);
                throw;
            }
            catch
            {
                operation.Complete(HostOperationOutcome.Failed);
                throw;
            }
        }, token));
    }

    private AttachmentRow RequireReplacementTarget(SqliteConnection connection, HostRequest request,
        SessionFileRemoval previous, LocalFileRevision revision, Func<bool> admitted, bool ownPending = false)
    {
        _ = RequireInspectionIdentity();
        var owner = RequireSession(connection, request.SessionId);
        RequireAttachmentReadable(connection, request.SessionId);
        RequireDispositionIdle(connection, request.SessionId, request.TaskId);
        database.RequireEmptyArtifactInventory();
        var old = ReadAttachmentRow(connection, request.SessionId);
        if (request.Origin != RequestOrigin.LocalUi || request.InvocationId is not null
            || previous.ConfirmationId == Guid.Empty || previous.Session != request.SessionId
            || !previous.BodyRetained || previous.ReplacementCopyVerificationPending || previous.ReplacementSwapUnconfirmed
            || !owner.Authority.IsActive || owner.Authority.Generation != previous.Generation
            || old?.Attachment is null
            || (ownPending
                ? old.State.Phase != AttachmentPhase.ReplacementRequested || old.State.Task != request.TaskId
                : old.State.Phase != AttachmentPhase.Published)
            || old.Revision != previous.StorageRevision.Value || old.Data.Reference != previous.File
            || !Same(previous.InventoryRevision, DispositionRevision(connection, request.SessionId, request.TaskId))
            || revision.Review.Request.Origin != RequestOrigin.LocalUi || revision.Review.Request.InvocationId is not null
            || revision.Review.Request.SessionId != request.SessionId || revision.Review.Request.TaskId != request.TaskId
            || revision.Reference.SourceId == old.Data.Reference.SourceId
            || revision.Reference.RevisionId == old.Data.Reference.RevisionId
            || revision.Reference.ItemId == old.Data.Reference.ItemId || !admitted())
        {
            throw new InvalidOperationException("The exact old attachment, inventory, active generation or new native capture changed. Review again.");
        }
        return old;
    }

    private static SecurityAuditEvent ReplacementAudit(HostRequest request, SecurityAuditOutcome outcome) =>
        new(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, "session.file.replace", outcome,
            SecurityAuditInitiator.LocalUser, Id(request.TaskId));

    private static AuthorityAudit ReadAttachmentAudit(SqliteConnection connection, long sequence)
    {
        var anchor = ReadAuditAnchor(connection);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT a.correlation_id,a.previous_hash,a.hash,
                CASE WHEN typeof(a.envelope)='text' AND length(CAST(a.envelope AS BLOB))<=131072
                    THEN a.envelope ELSE NULL END,p.hash
            FROM security_audit_events a LEFT JOIN security_audit_events p ON p.sequence=a.sequence-1
            WHERE a.sequence=$sequence;
            """;
        command.Parameters.AddWithValue("$sequence", sequence);
        using var row = command.ExecuteReader();
        if (!row.Read() || row.IsDBNull(3)
            || !Same(row.GetString(1), sequence == anchor.Sequence + 1 ? anchor.Hash : row.IsDBNull(4) ? string.Empty : row.GetString(4)))
        {
            throw new InvalidDataException("Attachment copy authority is missing, oversized or inconsistent.");
        }
        return DecodeAuthorityAudit(sequence, row.GetString(0), row.GetString(1), row.GetString(2), row.GetString(3));
    }

    private static void ValidateAttachmentRowAuthority(SqliteConnection connection, long sequence, AuthorityChange change)
    {
        if (!ReadAttachmentAudit(connection, sequence).Changes.Contains(change))
        {
            throw new InvalidDataException("Attachment metadata is not bound to its exact typed authoritative audit commit.");
        }
    }
}
