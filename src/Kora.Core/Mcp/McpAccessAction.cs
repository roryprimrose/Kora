namespace Kora.Core.Mcp;

/// <summary>Native-only actions, independent of connection and tool grants.</summary>
public enum McpAccessAction
{
    /// <summary>Check initialization without credentials.</summary>
    Check,
    /// <summary>Authorize this server in the browser.</summary>
    SignIn,
    /// <summary>Withdraw local access without contacting the server.</summary>
    SignOut,
}
