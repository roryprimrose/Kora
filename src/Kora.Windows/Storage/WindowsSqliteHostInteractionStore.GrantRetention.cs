using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    // A revoked row still pins its last audit until this same prefix transaction can retire both.
    private sealed class GrantRetention
    {
        private readonly SqliteConnection connection;
        private readonly string identity;
        private readonly long ceiling;
        private readonly Dictionary<string, Candidate> candidates = new(StringComparer.Ordinal);
        private long firstHeld = long.MaxValue;

        internal GrantRetention(SqliteConnection connection, string identity, long anchor, CancellationToken token)
        {
            this.connection = connection;
            this.identity = identity;
            ceiling = Math.Min(anchor, long.MaxValue - MaximumAuditRetentionRecords) + MaximumAuditRetentionRecords;
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT approval_id,audit_sequence FROM perpetual_grants
                ORDER BY audit_sequence,approval_id LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$limit", MaximumAuditRetentionRecords + 1);
            using (var rows = command.ExecuteReader())
            {
                while (rows.Read())
                {
                    token.ThrowIfCancellationRequested();
                    var sequence = rows.GetInt64(1);
                    var id = rows.GetString(0);
                    if (sequence > ceiling || candidates.Count == MaximumAuditRetentionRecords
                        || ReadExactGrant(connection, new(ParseId(id)), identity) is not
                            { OriginSessionRemoved: true, Grant: { Status: OperationGrantStatus.Revoked,
                                RevocationReason: "explicit-user-revocation" } grant }
                        || !ReadRetention(connection, grant.ApprovedProposal.Request.SessionId).Purged)
                    {
                        // The first non-candidate also protects every later row and all peers at this sequence.
                        firstHeld = sequence;
                        break;
                    }
                    candidates.Add(id, new(grant, sequence));
                }
            }
            if (candidates.Count == 0) { return; }
            command.CommandText = "SELECT payload FROM session_admissions;";
            using (var admissions = command.ExecuteReader())
            {
                while (admissions.Read())
                {
                    token.ThrowIfCancellationRequested();
                    var admission = HostInteractionCodec.Decode<SessionPermissionAdmission>(admissions.GetString(0));
                    if (admission.GrantId is { } id && candidates.TryGetValue(Id(id), out var candidate))
                    { firstHeld = Math.Min(firstHeld, candidate.Sequence); }
                }
            }
            command.CommandText = "SELECT MIN(p.audit_sequence) FROM saved_scripts s JOIN perpetual_grants p USING(approval_id);";
            if (command.ExecuteScalar() is long snapshot) { firstHeld = Math.Min(firstHeld, snapshot); }
        }

        internal void Observe(long sequence, AuthorityAudit audit)
        {
            if (candidates.Count == 0) { return; }
            var ids = ExactHistoryGrantIds(audit);
            if (audit.PermissionAdmission?.GrantId is { } admission) { ids = ids.Append(Id(admission)); }
            foreach (var id in ids.Distinct(StringComparer.Ordinal))
            {
                if (!candidates.TryGetValue(id, out var candidate) || candidate.Sequence >= firstHeld) { continue; }
                if (sequence > ceiling || ReadSession(connection, audit.Request.SessionId) is not { State: 2 } session
                    || session.Authority.Generation.Value <= audit.SessionGeneration.Value
                    || !ReadRetention(connection, audit.Request.SessionId).Purged
                    || audit.Outcome == HostInteractionOutcome.Revoked && audit.RequestedGrants is { } batch
                        && batch.Any(member => !candidates.TryGetValue(member.Id, out var peer) || peer.Sequence != sequence)
                    || !candidate.Observe(sequence, audit, id))
                { firstHeld = Math.Min(firstHeld, candidate.Sequence); }
            }
        }

        internal long FirstHeld(long otherReferences, long firstUnexpired)
        {
            var first = Math.Min(firstHeld, otherReferences);
            foreach (var item in candidates.Values.OrderByDescending(item => item.Sequence))
            {
                if (!item.Complete || item.LastReference >= first) { first = Math.Min(first, item.Sequence); }
            }
            // Keep a complete proof intact across staggered deadlines. Work backwards from issuance
            // so an overlapping request, conflict or shared batch cannot be split by a later hold.
            var reachable = first;
            foreach (var item in candidates.Values.Where(item => item.Sequence < reachable).OrderByDescending(item => item.IssuedAt))
            {
                if (item.LastReference >= Math.Min(first, firstUnexpired))
                { first = Math.Min(first, item.IssuedAt); }
            }
            return first;
        }

        internal void RemoveThrough(SqliteTransaction transaction, long through, CancellationToken token)
        {
            foreach (var (id, item) in candidates)
            {
                token.ThrowIfCancellationRequested();
                if (item.Sequence > through) { continue; }
                if (!item.Complete || item.LastReference > through || Execute(connection, transaction, """
                    DELETE FROM perpetual_grants WHERE approval_id=$id AND revision=$revision AND audit_sequence=$sequence;
                    """, ("$id", id), ("$revision", item.Grant.Revision.Value), ("$sequence", item.Sequence)) != 1)
                { throw new InvalidDataException("The removed permission no longer matches its audit proof."); }
            }
        }

        internal void VerifyRemoval(long through)
        {
            foreach (var item in candidates.Values)
            {
                if (item.Sequence <= through && ReadExactGrant(connection, item.Grant.Id, identity) is not null)
                { throw new IOException("Permission cleanup committed but its removal could not be confirmed."); }
            }
        }

        private sealed class Candidate(OperationGrant grant, long sequence)
        {
            internal OperationGrant Grant { get; } = grant;
            internal long Sequence { get; } = sequence;
            internal long IssuedAt { get; private set; }
            internal long LastReference { get; private set; }
            private long revision;
            internal bool Complete => revision == Grant.Revision.Value && LastReference >= Sequence;

            internal bool Observe(long position, AuthorityAudit audit, string id)
            {
                LastReference = position;
                var changes = audit.Changes.Where(change => change.Kind is "grant" && Same(change.Id, id)).ToArray();
                if (changes.Length == 0) { return revision != 0 && position != Sequence; }
                if (changes.Length != 1 || changes[0].Revision != revision + 1 || position > Sequence) { return false; }
                revision++;
                if (revision == 1)
                {
                    IssuedAt = position;
                    return position < Sequence && audit.Audit.ActionId is "approval.confirm"
                        && audit.Outcome == HostInteractionOutcome.Approved && audit.ApprovalId == Grant.Id
                        && audit.Request == Grant.ApprovedProposal.Request && audit.SessionGeneration == Grant.SessionGeneration
                        && changes[0] == GrantChange(Grant with
                        {
                            Revision = new(1), Status = OperationGrantStatus.Active, RevocationReason = null,
                            UseCount = 0, LastUsedAt = null,
                        });
                }
                if (position < Sequence)
                {
                    return revision < Grant.Revision.Value && audit.ApprovalId == Grant.Id
                        && audit.GrantRevision?.Value == revision && audit.Outcome == HostInteractionOutcome.Consumed;
                }
                if (changes[0] != GrantChange(Grant) || audit.Outcome != HostInteractionOutcome.Revoked
                    || audit.Audit.Outcome != SecurityAuditOutcome.Succeeded || audit.Audit.ReasonCode is not "explicit-user-revocation"
                    || audit.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                    || audit.Audit.Initiator != (audit.Request.Origin == RequestOrigin.ActivatedVoice
                        ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser))
                { return false; }
                return audit.Audit.ActionId switch
                {
                    "approval.revoke-exact" => audit.ApprovalId == Grant.Id && audit.RequestedAudit?.ApprovalId == Grant.Id.Value
                        && audit.RequestedGrantRevision?.Value == revision - 1,
                    "approval.revoke-exact-batch" => audit.RequestedGrants is { } batch && batch.Contains(GrantChange(Grant with
                    {
                        Revision = new(revision - 1), Status = OperationGrantStatus.Active, RevocationReason = null,
                    })),
                    _ => false,
                };
            }
        }
    }
}
