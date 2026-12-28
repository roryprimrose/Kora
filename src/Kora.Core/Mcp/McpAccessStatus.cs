namespace Kora.Core.Mcp;

/// <summary>Local observations only. None of these states grants an MCP operation.</summary>
public enum McpAccessStatus
{
    /// <summary>Access has not been checked.</summary>
    Unknown,
    /// <summary>Credential-free initialization succeeded.</summary>
    Public,
    /// <summary>The server challenged the client for a bearer token.</summary>
    SignInRequired,
    /// <summary>A sign-in is saved, not necessarily accepted by the server.</summary>
    SignedIn,
    /// <summary>The saved sign-in needs to be removed.</summary>
    SignInExpired,
    /// <summary>The challenge is not supported.</summary>
    Unsupported,
    /// <summary>Local access state could not be read.</summary>
    Unavailable,
}
