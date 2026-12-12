using Kora.Core.Authorization;
using Kora.Core.Providers;

namespace Kora.Core.Dependencies;

/// <summary>Host-owned exact signed-in-profile admission for governed Copilot conversation tools.</summary>
public interface ICopilotConversationToolAdmission
{
    /// <summary>
    /// Resolves the exact current signed-in Copilot profile for the Active session; otherwise returns <c>null</c>.
    /// </summary>
    /// <param name="session">The exact Active session authority.</param>
    /// <param name="token">Cancellation for the admission read.</param>
    /// <returns>The admitted profile, or <c>null</c> when tools remain unavailable.</returns>
    /// <remarks>This read must not sign in, refresh execution credentials, send provider requests or enable a profile.</remarks>
    Task<ProviderProfileTuple?> ResolveAsync(WorkSessionAuthorization session, CancellationToken token);

    /// <summary>Revalidates the host-issued captured context of an admitted turn, not a caller-supplied profile.</summary>
    Task<bool> ValidateCapturedAsync(WorkSessionAuthorization session, ModelToolContext context, CancellationToken token);
}
