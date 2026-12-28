using Kora.Core.Hosting;

namespace Kora.Core.Mcp;

/// <summary>Explicit HTTPS access selection. Public access has no account or secret and is never a fallback.</summary>
public sealed record McpAccountReference
{
    public McpAccountReference(Guid accountId, HostRevision revision, Guid secretReference, McpEndpoint destination,
        string? serverId = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (accountId == Guid.Empty || secretReference == Guid.Empty || revision.Value <= 0)
        { throw new InvalidDataException("MCP requires an exact revisioned delegated account and protected secret reference."); }
        AccountId = accountId;
        Revision = revision;
        SecretReference = secretReference;
        Destination = destination;
        ServerId = serverId;
    }

    private McpAccountReference(string serverId, McpEndpoint destination)
    {
        McpCapabilitySelection.ValidateServer(serverId);
        ArgumentNullException.ThrowIfNull(destination);
        ServerId = serverId;
        Destination = destination;
        IsPublic = true;
    }

    public static McpAccountReference Public(string serverId, McpEndpoint destination) => new(serverId, destination);
    public string? ServerId { get; }
    public bool IsPublic { get; }
    public Guid AccountId { get; }
    public HostRevision Revision { get; }
    public Guid SecretReference { get; }
    public McpEndpoint Destination { get; }

    public override string ToString() => nameof(McpAccountReference);
}
