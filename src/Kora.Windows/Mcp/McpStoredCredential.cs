using Kora.Core.Mcp;

namespace Kora.Windows.Mcp;

internal sealed record McpStoredCredential(string ServerId, Uri Destination, Guid AccountId, Guid SecretReference,
    McpOAuthTokens Tokens)
{
    internal McpAccountReference Reference => new(AccountId, new(1), SecretReference, new(Destination), ServerId);
    public override string ToString() => nameof(McpStoredCredential);
}
