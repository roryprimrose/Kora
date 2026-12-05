using Kora.Core.Mcp;

namespace Kora.Application.Mcp;

/// <summary>Volatile original-user source choice with a presentation-revision fence.</summary>
public sealed record ConversationMcpSourceSelection(string ServerId, McpAccountReference? Account, Func<bool> IsCurrent)
{
    public override string ToString() => nameof(ConversationMcpSourceSelection);
}
