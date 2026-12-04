using System.Collections.Immutable;

using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    private ModelTurnConstraints? ResourceConstraints(bool includeScript = true)
    {
        var metadata = metadataTool?.IsAvailable == true;
        var page = conversationPageTool?.IsAvailable == true;
        var mcp = conversationMcpTool?.IsAvailable == true;
        var script = includeScript && conversationScriptTool?.IsAvailable == true;
        if (!metadata && !page && !mcp && !script) { return null; }
        var tools = ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation).Select(tool => tool.Id);
        if (metadata) { tools = tools.Append(SessionMetadataTool.Id); }
        if (page) { tools = tools.Append(Kora.Core.Network.LocalWebPageTool.Descriptor.Id); }
        if (mcp) { tools = tools.Append(Kora.Core.Mcp.ConversationMcpTool.Id); }
        if (script) { tools = tools.Append(Kora.Core.Scripts.ConversationScriptTool.Id); }
        return new(3, tools.ToImmutableArray(),
            ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
            ModelToolProtocol.MaximumInputUtf8Bytes, ModelToolProtocol.MaximumOutputUtf8Bytes,
            (int)ModelToolProtocol.Deadline.TotalMilliseconds);
    }

    private static string ResourcePolicy(ModelTurnConstraints constraints) =>
        (constraints.ToolIds.Contains(SessionMetadataTool.Id, StringComparer.Ordinal) ? SessionMetadataTool.ConversationPolicy : string.Empty)
        + " " + (constraints.ToolIds.Contains(Kora.Core.Network.LocalWebPageTool.Descriptor.Id, StringComparer.Ordinal)
            ? Kora.Core.Network.LocalWebPageTool.ConversationPolicy : string.Empty)
        + " " + (constraints.ToolIds.Contains(Kora.Core.Mcp.ConversationMcpTool.Id, StringComparer.Ordinal)
            ? Kora.Core.Mcp.ConversationMcpTool.Policy : string.Empty)
        + " " + (constraints.ToolIds.Contains(Kora.Core.Scripts.ConversationScriptTool.Id, StringComparer.Ordinal)
            ? Kora.Core.Scripts.ConversationScriptTool.Policy : string.Empty);
}
