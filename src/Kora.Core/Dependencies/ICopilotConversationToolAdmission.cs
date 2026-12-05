using Kora.Core.Authorization;
using Kora.Core.Providers;

namespace Kora.Core.Dependencies;

/// <summary>Host-owned enablement evidence for phase-one Copilot conversation tools.</summary>
public interface ICopilotConversationToolAdmission
{
    /// <summary>
    /// Resolves the current signed-in Copilot profile only when tool-loop control, denied-tool zero effects
    /// and pinned-runtime first-round measurement evidence admit it; otherwise returns <c>null</c>.
    /// </summary>
    /// <param name="session">The exact Active session authority.</param>
    /// <param name="token">Cancellation for the admission read.</param>
    /// <returns>The admitted profile, or <c>null</c> when tools remain unavailable.</returns>
    /// <remarks>This read must not sign in, refresh execution credentials, send provider requests or enable a profile.</remarks>
    Task<ProviderProfileTuple?> ResolveAsync(WorkSessionAuthorization session, CancellationToken token);
}
