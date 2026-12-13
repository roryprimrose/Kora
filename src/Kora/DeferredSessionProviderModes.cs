using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

/// <summary>
/// The conversation host's per-chat provider mode for the session model owner. The host depends on that owner, so it is
/// resolved on first use, after both exist.
/// </summary>
internal sealed class DeferredSessionProviderModes(Lazy<ModelTurnHost> host) : ISessionProviderModeSource
{
    public ModelProviderMode Observe(HostId<SessionIdentity> session) => ((ISessionProviderModeSource)host.Value).Observe(session);
    public bool CanAuthorizeHostedProcessing(HostId<SessionIdentity> session) =>
        ((ISessionProviderModeSource)host.Value).CanAuthorizeHostedProcessing(session);
    public ModelProviderMode Observe(HostId<SessionIdentity> session, SessionHostedProcessingAuthorization authorization) =>
        ((ISessionProviderModeSource)host.Value).Observe(session, authorization);
}
