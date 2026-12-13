using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Configuration;

/// <summary>
/// Read-only view of the provider mode a chat's next turn is admitted under: its seeded session policy, otherwise the
/// device default it would be seeded from. Presentation only; turn admission re-reads the policy itself.
/// </summary>
public interface ISessionProviderModeSource
{
    /// <summary>The chat's mode, or <see cref="ModelProviderMode.Unknown"/> when it cannot be confirmed.</summary>
    ModelProviderMode Observe(HostId<SessionIdentity> session);

    /// <summary>Whether an original-user processing review may lift a confirmed seeded default.</summary>
    bool CanAuthorizeHostedProcessing(HostId<SessionIdentity> session) =>
        Observe(session) is ModelProviderMode.LocalOnly or ModelProviderMode.LocalFirst or ModelProviderMode.HostedPreferred;

    /// <summary>Combines the durable chat decision with the independently enforced host policy.</summary>
    ModelProviderMode Observe(HostId<SessionIdentity> session, SessionHostedProcessingAuthorization authorization) =>
        !Enum.IsDefined(authorization) ? ModelProviderMode.Unknown
            : authorization == SessionHostedProcessingAuthorization.AllowEligibleHistory && CanAuthorizeHostedProcessing(session)
                ? ModelProviderMode.HostedPreferred : Observe(session);
}
