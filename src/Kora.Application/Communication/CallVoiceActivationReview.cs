using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Application.Configuration;

namespace Kora.Application.Communication;

internal sealed class CallVoiceActivationReview(
    CallCommunicationPolicy owner, CallPolicyObservation observation,
    CallAwareSettings? savedSettings, Func<bool> eligible)
{
    private int consumed;

    internal CallPolicyObservation Observation { get; } = observation;
    internal CallAwareSettings? SavedSettings { get; } = savedSettings;
    internal bool IsEligible => eligible();

    internal bool TryConsume(CallCommunicationPolicy policy, CallAwareSettings settings) =>
        Interlocked.Exchange(ref consumed, 1) == 0
        && ReferenceEquals(owner, policy)
        && settings == Observation.Settings with { AllowVoiceActivationDuringCalls = true };
    internal sealed class CallSettingsVoiceReview(
    CallCommunicationPolicy owner, CallPolicyObservation observation, CallAwareSettings? savedSettings,
    CallAwareSettings desired, string settingId, Func<bool> eligible, TimeProvider time)
    {
        private readonly HostRequest request = HostActivity.RequireCurrent().Request;
        private readonly DateTimeOffset expires = time.GetUtcNow().AddMinutes(2);
        private bool readback;
        private bool confirmed;
        private int consumed;

        internal CallPolicyObservation Observation { get; } = observation;
        internal CallAwareSettings? SavedSettings { get; } = savedSettings;
        internal CallAwareSettings Desired { get; } = desired;
        internal string SettingId { get; } = settingId;
        internal bool IsEligible => time.GetUtcNow() < expires && eligible();
        internal void CompleteReadback() => readback = IsEligible;

        internal bool Confirm(string target)
        {
            var input = HostActivity.RequireCurrent().Request;
            confirmed = readback && !confirmed && string.Equals(target, SettingId, StringComparison.Ordinal) && IsEligible
                && input.Origin == RequestOrigin.ActivatedVoice && input.InvocationId is null
                && input.RequestId != request.RequestId;
            return confirmed;
        }

        internal bool TryConsume(CallCommunicationPolicy policy, CallAwareSettings settings, RequestOrigin origin) =>
            Interlocked.Exchange(ref consumed, 1) == 0 && ReferenceEquals(owner, policy)
            && origin == RequestOrigin.ActivatedVoice && request.Origin == origin && request.InvocationId is null
            && confirmed && settings == Desired && IsEligible && Desired == (SettingId switch
            {
                InCallFeedbackCommand.SpokenApprovalsId => Observation.Settings with { AllowSpokenApprovalsDuringCalls = Desired.AllowSpokenApprovalsDuringCalls },
                InCallFeedbackCommand.SpokenAlwaysApprovalsId => Observation.Settings with { AllowSpokenAlwaysApprovalsDuringCalls = Desired.AllowSpokenAlwaysApprovalsDuringCalls },
                InCallFeedbackCommand.VoiceActivationId => Observation.Settings with { AllowVoiceActivationDuringCalls = Desired.AllowVoiceActivationDuringCalls },
                _ => null,
            });
    }
}