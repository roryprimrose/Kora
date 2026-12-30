namespace Kora.Windows.Mcp;

internal sealed record McpOAuthTokens(string AccessToken, string? RefreshToken, DateTimeOffset ExpiresAt,
    string ClientId, Uri Issuer, Uri TokenEndpoint)
{
    public override string ToString() => nameof(McpOAuthTokens);
}
