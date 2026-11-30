using Kora.Core.Providers;

namespace Kora.Core.Dependencies;

/// <summary>An owned Copilot transport lease for the canonical host continuation loop.</summary>
public interface ICopilotToolTurnRuntime : ICopilotTurnRuntime
{
    /// <summary>Opens an exact account-bound transport without sending content or executing tools.</summary>
    /// <param name="provenance">The original host-issued turn.</param>
    /// <param name="profile">The exact admitted account and catalogue profile.</param>
    /// <param name="context">The immutable versioned conversation context.</param>
    /// <param name="admit">Independent admission and audit for every physical content send.</param>
    /// <param name="current">Live host authority, revalidated across asynchronous work.</param>
    /// <param name="token">Cancellation of the entire owned turn.</param>
    /// <returns>An owned bounded transport, or <c>null</c> when unavailable.</returns>
    /// <remarks>
    /// The transport returns complete validated proposal batches before native callbacks proceed.
    /// Callbacks execute no effects: only results supplied by the next canonical request may resume them.
    /// Every physical exchange must fit that request's remaining budgets before transmission, and disposal
    /// must join the owned send, callbacks and runtime rather than merely request cancellation.
    /// <see cref="ICopilotTurnRuntime.IsQuiescent"/> remains false until that transport lease is fully joined.
    /// </remarks>
    Task<IModelToolTransport?> OpenToolTurnAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
        ModelContextEnvelope context, Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit,
        Func<CancellationToken, ValueTask<bool>> current, CancellationToken token);
}
