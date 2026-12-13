using Kora.Core.Auditing;
using Kora.Core.Diagnostics;

namespace Kora;

internal sealed partial class EvidenceViewModel
{
    private static bool IsTypedRequest(EvidenceRecord? record) =>
        record is { Host: not null, Audit: not null }
        && (record.Reference.Source == EvidenceSource.Audit
            || record.Reference.Source == EvidenceSource.AuthorityAudit && record.AuthorityProvenance is not null);

    private string DescribeRequest()
    {
        if (selected is null && inspectedRequest is { } subject && page is not null)
        {
            if (page.Records.Count == 0)
            {
                return "The selected request evidence is missing, removed or unavailable. Its current work state and final outcome cannot be determined from this evidence. No safe action on that work is available from this message.";
            }
            if (page.Status is not EvidencePageStatus.Available || page.UnavailableSources.Count > 0)
            {
                return "The request evidence is unavailable or incomplete. Its current work state and final outcome cannot be determined. No safe action on that work is available from this message.";
            }
            var events = page.Records;
            var requested = events.Any(record => record.Audit?.Outcome == SecurityAuditOutcome.Requested
                || record.AuthorityProvenance?.RequestedAudit?.Outcome == SecurityAuditOutcome.Requested);
            var terminals = events.Where(record => record.Audit is { Outcome: not SecurityAuditOutcome.Requested })
                .Select(record => record.Audit!.Outcome.ToString()).Distinct(StringComparer.Ordinal).ToArray();
            return SourceDisclosure(subject) + " "
                + (requested ? "Evidence of the request is saved. " : "Evidence of the request is not saved on this page. ")
                + (terminals.Length > 0 ? "Saved final outcomes: " + string.Join(", ", terminals) + ". "
                    : "No final outcome is saved on this page. It may be pending or missing; this does not prove the work is running. ")
                + (page.Cursor is not null ? "The snapshot is incomplete; choose Next page. " : string.Empty)
                + "Select an event to inspect its exact outcome, reason and retention. Related diagnostics are separate and give no permission to act.";
        }
        if (selected is null)
        {
            return "Select a typed audit record, then Read request outcomes. Diagnostic correlation alone is not audit authority.";
        }
        if (selected.Host is null)
        {
            return "Uncorrelated diagnostic: no original host request, parent, authority or outcome is inferred.";
        }
        if (!IsTypedRequest(selected))
        {
            return "This shows diagnostic correlation only, not an authoritative audit outcome. Parent and explicit links show only the records checked here. Missing evidence is not success.";
        }
        var audit = selected.Audit!;
        var requestedAudit = selected.AuthorityProvenance?.RequestedAudit;
        return SourceDisclosure(selected) + " " + audit.ActionId + ": "
            + (requestedAudit is null ? string.Empty : requestedAudit.Outcome + " -> ")
            + audit.Outcome + (audit.ReasonCode is null ? "." : " (" + audit.ReasonCode + ").")
            + " Retention: " + selected.Retention + ". "
            + (audit.Outcome == SecurityAuditOutcome.Requested
                ? "The final outcome has not been inspected. Pending or unavailable evidence is not success. " : string.Empty)
            + "Read request outcomes freshly checks this exact session, host request and audit correlation, without the search filters. "
            + "Choose Show related diagnostics separately to follow the recorded connections. Neither read grants permission to run or approve anything.";
    }

    private static string SourceDisclosure(EvidenceRecord record) =>
        record.Reference.Source == EvidenceSource.AuthorityAudit
            ? "Canonical committed interaction audit."
            : "Typed diagnostic audit projection; not an atomic interaction receipt.";
}
