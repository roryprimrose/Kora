namespace Kora.Windows.Mcp;

/// <summary>Machine-local, user-protected credentials keyed by the host-derived server ID.</summary>
internal interface IMcpCredentialStore
{
    /// <summary>Check for a saved record without decoding it.</summary>
    bool Exists(string serverId);
    /// <summary>Return null only for a missing credential.</summary>
    McpStoredCredential? Read(string serverId);
    /// <summary>Replace a single protected record atomically.</summary>
    void Write(McpStoredCredential credential);
    /// <summary>Delete even unreadable credentials.</summary>
    void Delete(string serverId);
}
