using Kora.Core.Hosting;

namespace Kora.Core.Authorization;

// The admitted host resolves these gates inside the storage transaction, not from reply/provider fields.
public sealed record HostAuthorizationPolicy(
    bool IsUnlocked,
    bool OtherMandatoryGatesSatisfied,
    bool IsProtectedCall,
    bool IgnoreReusableGrants,
    bool AllowSpokenApprovalsDuringCalls = false,
    bool AllowSpokenAlwaysApprovalsDuringCalls = false)
{
    // Retain the legacy serialized field, but call entry no longer withdraws exact grants.
    public bool AllowsReusableGrants => true;

    public bool AllowsApprovalChannel(RequestOrigin channel, OperationGrantScope scope = OperationGrantScope.Once) =>
        IsUnlocked && (channel == RequestOrigin.LocalUi
            || channel == RequestOrigin.ActivatedVoice && (!IsProtectedCall || AllowSpokenApprovalsDuringCalls
                && (scope != OperationGrantScope.Perpetual || AllowSpokenAlwaysApprovalsDuringCalls)));

    public bool AllowsVoiceOrCallSettings(RequestOrigin origin) =>
        origin == RequestOrigin.LocalUi || origin == RequestOrigin.ActivatedVoice && !IsProtectedCall;
}
