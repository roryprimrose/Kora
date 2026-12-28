namespace Kora.Core.Mcp;

/// <summary>Private destinations and scope for native review only.</summary>
public sealed record McpAccessReview(McpEndpoint Endpoint, Uri? Issuer = null, string? Scopes = null)
{
    public override string ToString() => nameof(McpAccessReview);
}
