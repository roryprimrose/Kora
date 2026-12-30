namespace Kora.Application.Mcp;

public sealed class McpUnavailableException : InvalidOperationException
{
    public McpUnavailableException() : base("Kora can't use this MCP connection. Review the server and its access in Customizations > MCP Servers.") { }
}
