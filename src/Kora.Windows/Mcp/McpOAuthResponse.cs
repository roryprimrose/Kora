using System.Net;
using System.Text.Json;

namespace Kora.Windows.Mcp;

/// <summary>A bounded JSON exchange with an OAuth or protected-resource metadata endpoint.</summary>
internal readonly record struct McpOAuthResponse(HttpStatusCode Status, JsonElement? Body)
{
    internal bool IsSuccess => (int)Status is >= 200 and < 300;
    public override string ToString() => nameof(McpOAuthResponse);
}
