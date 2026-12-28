namespace Kora.Core.Mcp;

/// <summary>Host custody of per-source access. Neither source files nor models supply credentials.</summary>
public interface IMcpAccessBroker
{
    /// <summary>Read only local state for this source.</summary>
    McpAccessStatus ReadStatus(string serverId, long sourceRevision);

    /// <summary>Check the reviewed endpoint or complete interactive authorization.</summary>
    Task<McpAccessStatus> AuthorizeAsync(string serverId, long sourceRevision, McpEndpoint endpoint,
        McpAccessAction action, McpAccessPresenter present, Func<CancellationToken, Task> validate, CancellationToken token);

    /// <summary>Withdraw leases and remove local credentials even if they cannot be read.</summary>
    Task<McpAccessStatus> SignOutAsync(string serverId, CancellationToken token);

    /// <summary>Refresh only under the exact current connection approval, before dispatch.</summary>
    Task RefreshAsync(McpAccountReference account, Func<CancellationToken, Task> validate, CancellationToken token);
}
