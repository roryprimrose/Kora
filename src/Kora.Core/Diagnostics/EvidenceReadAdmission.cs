using Kora.Core.Hosting;

namespace Kora.Core.Diagnostics;

/// <summary>Original user-channel admission for private evidence reads; never model or effect authority.</summary>
public static class EvidenceReadAdmission
{
    /// <summary>Allows native inspection, or uninvoked activated-voice reads of logs and committed authority audit.</summary>
    public static bool IsAllowed(HostRequest request, EvidenceSource source)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.InvocationId is null && (request.Origin == RequestOrigin.LocalUi
            || request.Origin == RequestOrigin.ActivatedVoice && source is EvidenceSource.Log or EvidenceSource.AuthorityAudit);
    }

    /// <summary>Requires an exact session scope for activated-voice diagnostic log queries.</summary>
    public static bool IsAllowed(HostRequest request, EvidenceQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return IsAllowed(request, query.Source)
            && (request.Origin != RequestOrigin.ActivatedVoice || !query.ApplicationOnly)
            && (request.Origin != RequestOrigin.ActivatedVoice || query.Source != EvidenceSource.Log
                || query.SessionId is not null && query.Record is not { Source: not EvidenceSource.Log });
    }
}
