namespace Kora.Windows.Mcp;

/// <summary>Receives exactly one state-matched authorization response at its redirect URI.</summary>
internal interface IMcpOAuthCallbackListener : IDisposable
{
    /// <summary>Gets the exact redirect URI sent in registration, authorization and token requests.</summary>
    Uri RedirectUri { get; }

    /// <summary>Waits for the authorization response whose state matches <paramref name="state" />.</summary>
    /// <param name="state">The unguessable state sent in the authorization request.</param>
    /// <param name="token">Cancels waiting.</param>
    /// <returns>The matched callback.</returns>
    Task<McpOAuthCallback> ReceiveAsync(string state, CancellationToken token);
}
