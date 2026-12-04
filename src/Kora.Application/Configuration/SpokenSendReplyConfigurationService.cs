using Kora.Application.Communication;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Application.Configuration;

public sealed class SpokenSendReplyConfigurationService(ConversationalReplyConfigurationService configuration)
{
    public SpokenSendReplyConfigurationService(LocalSpokenSendReplyPreferences preferences,
        AudioControlAdmission admission, ISecurityAuditLog auditLog)
        : this(new ConversationalReplyConfigurationService(preferences, admission, auditLog)) { }

    public event EventHandler? Changed
    {
        add => configuration.Changed += value;
        remove => configuration.Changed -= value;
    }

    public ConversationalReplyState? Get() => configuration.Get();
    public void Observe() => configuration.Observe();

    public Task<bool> SetAsync(bool enabled, long expectedRevision, long callRevision,
        RequestOrigin origin, SecurityAuditInitiator initiator, CallCommunicationPolicy policy,
        Func<bool> eligible, CancellationToken token) =>
        configuration.SetAsync(enabled, expectedRevision, callRevision, origin, initiator, policy, eligible, token);
}
