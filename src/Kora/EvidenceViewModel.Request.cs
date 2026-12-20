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
        if (selected is null && inspectedRequest is not null && page is not null)
        {
            if (page.Records.Count == 0)
            {
                return "No records match this request and audit reference. Choose Back to results.";
            }
            if (page.Status is not EvidencePageStatus.Available || page.UnavailableSources.Count > 0)
            {
                return "These request records are incomplete or unavailable. They do not establish the final outcome. Choose Back to results.";
            }
            return page.Cursor is not null
                ? "More records match this request and audit reference. These are not the full history of the action."
                : "Select a record to inspect what it requested, allowed or completed.";
        }
        if (selected is null)
        {
            return "Select an audit record to inspect its request. A diagnostic link alone doesn't prove an outcome.";
        }
        if (selected.Host is null)
        {
            return "Uncorrelated diagnostic: no original host request, parent, authority or outcome is inferred.";
        }
        if (!IsTypedRequest(selected))
        {
            return "This shows diagnostic correlation only, not an authoritative audit outcome. Parent and explicit links show only the records checked here. Missing evidence is not success.";
        }
        return AuditRecordDetails.Create(selected).Summary;
    }
}
