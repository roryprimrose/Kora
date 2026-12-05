using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora;

/// <summary>
/// The conversation host's per-chat provider mode for the session model owner. The host depends on that owner, so it is
/// resolved on first use, after both exist.
/// </summary>
internal sealed class DeferredSessionProviderModes(Lazy<ModelTurnHost> host) : ISessionProviderModeSource
{
    public ModelProviderMode Observe(HostId<SessionIdentity> session) => ((ISessionProviderModeSource)host.Value).Observe(session);
}
