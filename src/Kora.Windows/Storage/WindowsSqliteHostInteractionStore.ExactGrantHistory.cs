using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    private readonly byte[] exactHistoryCursorKey = RandomNumberGenerator.GetBytes(32);

    public async ValueTask<ExactGrantHistoryPage> ReadExactGrantHistoryAsync(ExactGrantInspection inspected,
        HostRequest viewer, ExactGrantHistoryQuery query, long controlRevision, Guid admissionId,
        string? cursor, Func<bool> admitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inspected);
        ArgumentNullException.ThrowIfNull(admitted);
        ArgumentNullException.ThrowIfNull(query);
        if (controlRevision <= 0 || admissionId == Guid.Empty)
        {
            throw new InvalidOperationException("Exact history requires a known native control revision and read admission identity.");
        }
        inspected.Grant.Id.Validate();
        RequireLive(viewer);
        if (viewer.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || !admitted())
        {
            throw new InvalidOperationException("Exact history requires current original-user read admission.");
        }
        using var activity = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Evidence);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(ExactGrantHistoryPage.RequestSeconds), time);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var result = await Task.Run(() => ReadExactHistory(inspected, viewer, query, controlRevision, admissionId, cursor, admitted, deadline.Token),
                deadline.Token).ConfigureAwait(false);
            RequireLive(viewer);
            if (!admitted()) { throw new InvalidOperationException("No late private exact history is admitted."); }
            deadline.Token.ThrowIfCancellationRequested();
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
    }

    private ExactGrantHistoryPage ReadExactHistory(ExactGrantInspection inspected, HostRequest viewer,
        ExactGrantHistoryQuery query, long controlRevision, Guid admissionId, string? cursor, Func<bool> admitted, CancellationToken token)
    {
        using var lease = database.AcquireReadLease(token);
        var identity = RequireInspectionIdentity();
        if (!Same(inspected.StoreIdentity, identity) || !admitted())
        {
            throw new InvalidOperationException("The inspected private exact-grant source or read admission changed.");
        }
        using var connection = database.OpenReadOnly(token);
        using var transaction = connection.BeginTransaction(deferred: true);
        var now = time.GetUtcNow();
        var continuation = cursor is null ? null : DecodeExactHistoryCursor(cursor, inspected, viewer,
            query, controlRevision, admissionId, identity, now);
        var snapshot = ReadAuditSnapshot(connection, identity, continuation?.Snapshot);
        var anchor = ReadAuditAnchor(connection);
        var current = ReadExactGrant(connection, inspected.Grant.Id, identity);
        if (current is null)
        {
            if (continuation is not null) { throw new InvalidDataException("The exact retained continuation record is unavailable."); }
            VerifyExactHistoryRead(identity, admitted, token);
            return new(null, [], null, now, snapshot.AuthorityCeiling!.Value, snapshot.AuthorityCeilingDigest!, 0, 0, false);
        }
        if (current.Grant.Revision.Value < inspected.Grant.Revision.Value
            || current.Grant.ApprovedProposal != inspected.Grant.ApprovedProposal)
        {
            throw new InvalidDataException("The exact retained grant was replaced by older or different authority.");
        }
        var after = continuation?.After;
        if (after is not null)
        {
            using var predecessor = connection.CreateCommand();
            predecessor.CommandText = """
                SELECT a.correlation_id,a.hash,a.previous_hash,
                    CASE WHEN length(CAST(a.envelope AS BLOB))<=131072 THEN a.envelope ELSE NULL END,p.hash
                FROM security_audit_events a LEFT JOIN security_audit_events p ON p.sequence=a.sequence-1
                WHERE a.sequence=$sequence;
                """;
            predecessor.Parameters.AddWithValue("$sequence", after.CommittedTicks);
            using var row = predecessor.ExecuteReader();
            if (!row.Read() || row.IsDBNull(3) || !Same(row.GetString(0), after.Id) || !Same(row.GetString(1), after.CommitDigest!)
                || !Same(row.GetString(2), after.CommittedTicks == anchor.Sequence + 1 ? anchor.Hash : row.IsDBNull(4) ? string.Empty : row.GetString(4)))
            {
                throw new InvalidDataException("The exact history continuation predecessor is missing or changed.");
            }
            _ = DecodeAuthorityAudit(after.CommittedTicks, row.GetString(0), row.GetString(2), row.GetString(1), row.GetString(3));
        }
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT a.sequence,a.correlation_id,a.previous_hash,a.hash,
                CASE WHEN length(CAST(a.envelope AS BLOB))<=131072 THEN a.envelope ELSE NULL END,p.hash
            FROM security_audit_events a LEFT JOIN security_audit_events p ON p.sequence=a.sequence-1
            WHERE a.sequence>$after AND a.sequence<=$ceiling ORDER BY a.sequence LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$after", after?.CommittedTicks ?? anchor.Sequence);
        command.Parameters.AddWithValue("$ceiling", snapshot.AuthorityCeiling!.Value);
        command.Parameters.AddWithValue("$limit", ExactGrantHistoryPage.MaximumScannedRows);
        using var rows = command.ExecuteReader();
        var records = ImmutableArray.CreateBuilder<ExactGrantHistoryEntry>();
        var scannedThrough = after;
        var validatedThrough = after?.CommittedTicks ?? anchor.Sequence;
        var scanned = 0;
        var nonmatching = 0;
        var outputBound = false;
        var expires = continuation?.ExpiresAt ?? now.AddMinutes(ExactGrantHistoryPage.SnapshotMinutes);
        ExactGrantHistoryPage Page(bool more, bool limited) => new(current, records.ToImmutable(),
            more ? EncodeExactHistoryCursor(new(inspected.Grant.Id, GrantChange(inspected.Grant).Digest, viewer,
                controlRevision, admissionId, query.Digest, identity, expires, snapshot, scannedThrough!)) : null,
            now, snapshot.AuthorityCeiling.Value, snapshot.AuthorityCeilingDigest!, scannedThrough?.CommittedTicks ?? anchor.Sequence, scanned, limited, nonmatching);
        while (rows.Read())
        {
            token.ThrowIfCancellationRequested();
            if (!admitted()) { throw new InvalidOperationException("Exact history read admission changed during scanning."); }
            var sequence = rows.GetInt64(0);
            if (sequence != validatedThrough + 1 || rows.IsDBNull(4)
                || !Same(rows.GetString(2), sequence == anchor.Sequence + 1 ? anchor.Hash : rows.IsDBNull(5) ? string.Empty : rows.GetString(5)))
            {
                throw new InvalidDataException("The exact history prefix is oversized, missing or has an inconsistent predecessor.");
            }
            var audit = DecodeAuthorityAudit(sequence, rows.GetString(1), rows.GetString(2), rows.GetString(3), rows.GetString(4));
            validatedThrough = sequence;
            scanned++;
            var position = new EvidencePosition(sequence, EvidenceSource.AuthorityAudit, rows.GetString(1), -1, rows.GetString(3));
            var entry = ExactHistoryEntry(audit, inspected.Grant.Id, sequence, rows.GetString(3), now);
            if (entry?.Provenance.Changes.Any(change => change.Revision > current.Grant.Revision.Value
                || change.Revision == current.Grant.Revision.Value && !Same(change.Digest, GrantChange(current.Grant).Digest)) == true)
            {
                throw new InvalidDataException("The retained exact grant disagrees with its committed history.");
            }
            var matches = entry is not null && query.Matches(entry);
            // Validate the rest of this bounded prefix even after the output budget fills.
            // The continuation remains at the last delivered position so no matching row is skipped.
            if (outputBound)
            {
                if (!matches) { nonmatching++; }
                continue;
            }
            if (matches)
            {
                records.Add(entry!);
                var previousPosition = scannedThrough;
                scannedThrough = position;
                if (records.Count > ExactGrantHistoryPage.MaximumRecords
                    || ExactGrantHistoryPage.Serialize(Page(sequence < snapshot.AuthorityCeiling, false)).Length > ExactGrantHistoryPage.MaximumBytes)
                {
                    records.RemoveAt(records.Count - 1);
                    scannedThrough = previousPosition;
                    if (records.Count == 0) { throw new InvalidDataException("Exact history metadata exceeds the complete serialized page budget."); }
                    outputBound = true;
                    continue;
                }
            }
            else { nonmatching++; }
            scannedThrough = position;
            if (records.Count == ExactGrantHistoryPage.MaximumRecords) { outputBound = true; }
        }
        var more = (scannedThrough?.CommittedTicks ?? anchor.Sequence) < snapshot.AuthorityCeiling;
        var limited = scanned == ExactGrantHistoryPage.MaximumScannedRows && more;
        if (validatedThrough < snapshot.AuthorityCeiling && scanned < ExactGrantHistoryPage.MaximumScannedRows)
        {
            throw new InvalidDataException("The exact history snapshot contains a missing suffix.");
        }
        var page = Page(more, limited);
        if (ExactGrantHistoryPage.Serialize(page).Length > ExactGrantHistoryPage.MaximumBytes)
        {
            throw new InvalidDataException("Exact history exceeds the complete serialized output budget.");
        }
        VerifyExactHistoryRead(identity, admitted, token);
        if (ReadExactGrant(connection, inspected.Grant.Id, identity) != current)
        {
            throw new InvalidDataException("The retained exact grant changed during its history read.");
        }
        return page;
    }

    private void VerifyExactHistoryRead(string identity, Func<bool> admitted, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        database.VerifyFiles();
        if (!Same(identity, RequireInspectionIdentity()) || !admitted())
        {
            throw new InvalidOperationException("The private source or native exact history read admission changed.");
        }
    }

    private static IEnumerable<string> ExactHistoryGrantIds(AuthorityAudit audit)
    {
        // A generic audit's ApprovalId can be a question. Only the typed grant or an exact request identifies a grant.
        if (audit.ApprovalId is { } grant) { yield return Id(grant); }
        if (audit.Audit.ActionId is "approval.revoke-exact" && audit.RequestedAudit?.ApprovalId is { } requested)
        { yield return requested.ToString("D"); }
        foreach (var change in audit.Changes)
        {
            if (change.Kind is "grant") { yield return change.Id; }
        }
        foreach (var change in audit.RequestedGrants ?? [])
        {
            if (change.Kind is "grant") { yield return change.Id; }
        }
    }

    private static ExactGrantHistoryEntry? ExactHistoryEntry(AuthorityAudit audit, HostId<ApprovalIdentity> id,
        long sequence, string digest, DateTimeOffset now)
    {
        if (!ExactHistoryGrantIds(audit).Contains(Id(id), StringComparer.Ordinal)) { return null; }
        var provenance = AuditProvenance(audit, sequence, digest);
        var changes = provenance.Changes.Where(change => Same(change.Kind, "grant") && Same(change.Id, Id(id))).ToArray();
        var requested = provenance.RequestedGrants?.Where(change => Same(change.Kind, "grant") && Same(change.Id, Id(id))).ToArray();
        return new(audit.Request, audit.CommittedAt, audit.DueAt,
            audit.DueAt <= now ? EvidenceSegmentStatus.ExpiredButPresent : EvidenceSegmentStatus.Present, audit.Audit,
            provenance with { Changes = changes, RequestedGrants = requested },
            provenance.Changes.Count - changes.Length, (provenance.RequestedGrants?.Count ?? 0) - (requested?.Length ?? 0));
    }

    private string EncodeExactHistoryCursor(ExactHistoryContinuation value)
    {
        var bytes = Encoding.UTF8.GetBytes(HostInteractionCodec.Encode(value));
        return Convert.ToBase64String(bytes) + "." + Convert.ToBase64String(HMACSHA256.HashData(exactHistoryCursorKey, bytes));
    }

    private ExactHistoryContinuation DecodeExactHistoryCursor(string cursor, ExactGrantInspection inspected,
        HostRequest viewer, ExactGrantHistoryQuery query, long controlRevision, Guid admissionId,
        string identity, DateTimeOffset now)
    {
        try
        {
            if (cursor.Length > 2048) { throw new InvalidDataException("The exact history cursor exceeds its bound."); }
            var parts = cursor.Split('.');
            if (parts.Length != 2) { throw new InvalidDataException("The exact history cursor is malformed."); }
            var bytes = Convert.FromBase64String(parts[0]);
            if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(exactHistoryCursorKey, bytes), Convert.FromBase64String(parts[1])))
            {
                throw new InvalidDataException("The exact history cursor is not issued by this host store lifetime.");
            }
            var value = HostInteractionCodec.Decode<ExactHistoryContinuation>(Encoding.UTF8.GetString(bytes));
            if (value.GrantId != inspected.Grant.Id || !Same(value.InspectedDigest, GrantChange(inspected.Grant).Digest)
                || value.Viewer != viewer || value.ControlRevision != controlRevision || value.AdmissionId != admissionId
                || !Same(value.QueryDigest, query.Digest) || !Same(value.StoreIdentity, identity) || value.ExpiresAt <= now
                || value.After.Source != EvidenceSource.AuthorityAudit || value.After.Ordinal != -1
                || value.After.CommittedTicks <= 0 || value.After.CommittedTicks > value.Snapshot.AuthorityCeiling
                || !IsHex(value.After.CommitDigest ?? string.Empty, 64))
            {
                throw new InvalidDataException("The exact history cursor is foreign, stale or has an invalid position.");
            }
            return value;
        }
        catch (FormatException exception) { throw new InvalidDataException("The exact history cursor is malformed.", exception); }
    }

    private sealed record ExactHistoryContinuation(HostId<ApprovalIdentity> GrantId, string InspectedDigest, HostRequest Viewer,
        long ControlRevision, Guid AdmissionId, string QueryDigest,
        string StoreIdentity, DateTimeOffset ExpiresAt, EvidenceSnapshot Snapshot, EvidencePosition After);
}
