using Kora.Core.Mcp;

namespace Kora.Windows.Mcp;

/// <summary>OAuth operations for one exact reviewed resource. Token material never leaves the platform.</summary>
internal interface IMcpOAuthClient
{
    /// <summary>Review the provider and request browser consent before authorizing a new account.</summary>
    Task<McpOAuthTokens> SignInAsync(McpEndpoint endpoint, string? challenge, McpAccessPresenter present,
        Func<CancellationToken, Task> validate, CancellationToken token);
    /// <summary>Use the originally reviewed token endpoint without opening a browser or replaying an MCP request.</summary>
    Task<McpOAuthTokens> RefreshAsync(McpEndpoint endpoint, McpOAuthTokens previous,
        Func<CancellationToken, Task> validate, CancellationToken token);
}
