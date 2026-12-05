using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Application.Configuration;

/// <summary>
/// Read-only view of the provider mode a chat's next turn is admitted under: its seeded session policy, otherwise the
/// device default it would be seeded from. Presentation only; turn admission re-reads the policy itself.
/// </summary>
public interface ISessionProviderModeSource
{
    /// <summary>The chat's mode, or <see cref="ModelProviderMode.Unknown"/> when it cannot be confirmed.</summary>
    ModelProviderMode Observe(HostId<SessionIdentity> session);
}
