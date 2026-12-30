namespace Kora.Windows.Mcp;

/// <summary>The state-matched authorization response delivered to the redirect URI.</summary>
internal sealed record McpOAuthCallback(string? Code, string? Error, string? Issuer)
{
    public override string ToString() => nameof(McpOAuthCallback);
}
