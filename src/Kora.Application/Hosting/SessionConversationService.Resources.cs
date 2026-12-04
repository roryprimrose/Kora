using System.Collections.Immutable;

using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    /// <summary>
    /// The conversation's tools and the reply size this turn captures for its service. Without any resource tool and at
    /// the smallest size, the turn keeps the unconstrained conversation contract. Services without a reply size choice
    /// keep the smallest size.
    /// </summary>
    private ModelTurnConstraints? ResourceConstraints(ModelProviderIdentity provider, bool includeScript = true)
    {
        // Copilot has no reply size choice; it keeps the smallest size and its own conversation constraints.
        var output = provider == ModelProviderIdentity.Copilot ? ModelToolProtocol.MaximumOutputUtf8Bytes
            : replySizes?.CaptureOutputUtf8Bytes(provider) ?? ModelToolProtocol.MaximumOutputUtf8Bytes;
        var metadata = metadataTool?.IsAvailable == true;
        var page = conversationPageTool?.IsAvailable == true;
        var mcp = conversationMcpTool?.IsAvailable == true;
        var script = includeScript && conversationScriptTool?.IsAvailable == true;
        if (!metadata && !page && !mcp && !script && output == ModelToolProtocol.MaximumOutputUtf8Bytes) { return null; }
        var tools = ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation).Select(tool => tool.Id);
        if (metadata) { tools = tools.Append(SessionMetadataTool.Id); }
        if (page) { tools = tools.Append(Kora.Core.Network.LocalWebPageTool.Descriptor.Id); }
        if (mcp) { tools = tools.Append(Kora.Core.Mcp.ConversationMcpTool.Id); }
        if (script) { tools = tools.Append(Kora.Core.Scripts.ConversationScriptTool.Id); }
        return new(3, tools.ToImmutableArray(),
            ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
            ModelToolProtocol.MaximumInputUtf8Bytes, output,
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
