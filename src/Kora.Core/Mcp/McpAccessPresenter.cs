namespace Kora.Core.Mcp;

/// <summary>Null cancels. An approved sign-in may supply a registered public client ID.</summary>
public delegate Task<string?> McpAccessPresenter(McpAccessReview review, CancellationToken token);
