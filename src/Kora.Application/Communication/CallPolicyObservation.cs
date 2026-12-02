using Kora.Core.Authorization;
using Kora.Core.Communication;

namespace Kora.Application.Communication;

public sealed record CallPolicyObservation(
    long Revision, CallState AutomaticState, bool ManualActive, CallAwareSettings Settings,
    bool ManualControlEvidenceUnavailable = false)
{
    public CallState EffectiveState => ManualActive ? CallState.Active : AutomaticState;
    public bool IsProtected => ManualControlEvidenceUnavailable || ManualActive || AutomaticState is not (CallState.Unavailable or CallState.Clear);
    public bool SuppressSpeech => ManualControlEvidenceUnavailable
        || AutomaticState is not (CallState.Unavailable or CallState.Clear or CallState.Active or CallState.Suspected)
        || IsProtected && Settings.ShowVisualTextDuringCalls;
    public bool AllowActivation => !ManualControlEvidenceUnavailable && (!IsProtected || Settings.AllowVoiceActivationDuringCalls);
    public bool AllowsPushToTalkCallException => !ManualControlEvidenceUnavailable
        && EffectiveState is CallState.Active or CallState.Suspected;
    public HostAuthorizationPolicy Authorization(bool unlocked, bool mandatoryGatesSatisfied) =>
        new(unlocked && !ManualControlEvidenceUnavailable, mandatoryGatesSatisfied && !ManualControlEvidenceUnavailable,
            IsProtected, IgnoreReusableGrants: false,
            AllowSpokenApprovalsDuringCalls: !ManualControlEvidenceUnavailable && Settings.AllowSpokenApprovalsDuringCalls,
            AllowSpokenAlwaysApprovalsDuringCalls: !ManualControlEvidenceUnavailable && Settings.AllowSpokenAlwaysApprovalsDuringCalls);
}
