using System.Security.Cryptography;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Network;

namespace Kora.Core.Tools;

/// <summary>Host-only fresh-result correlation, not permission or reusable source authority.</summary>
public sealed record ConversationResourceResultUse(ModelTurnProvenance Execution, ConversationResourceLineage.Source Source,
    Mcp.ConversationMcpOperation? McpOperation = null)
{
    public static ConversationResourceResultUse Create(ModelTurnProvenance execution,
        HostId<InvocationIdentity> invocation, CapabilityReply reply)
    {
        string id;
        if (reply.SessionMetadata is { } metadata)
        {
            SessionMetadataTool.RequireMatch(reply, metadata.SessionId);
            id = SessionMetadataTool.Id;
        }
        else if (reply.WebPage is { } page && page.Request == execution.Request
            && LocalWebPageTool.MatchesFresh(reply, page.RequestedAddress))
        { id = LocalWebPageTool.Descriptor.Id; }
        else { throw new InvalidDataException("A fresh resource requires its exact metadata or current-turn page result."); }
        var result = new ConversationResourceResultUse(execution,
            new(id, invocation, Convert.ToHexStringLower(SHA256.HashData(CapabilityReplyWire.Serialize(reply)))));
        new ConversationResourceLineage(1, result.Execution, [result.Source]).Validate();
        return result;
    }

    public static ConversationResourceResultUse CreateMcp(ModelTurnProvenance execution,
        HostId<InvocationIdentity> invocation, Mcp.ConversationMcpOperation operation, CapabilityReply reply)
    {
        Mcp.ConversationMcpTool.RequireMatch(reply, operation);
        var result = new ConversationResourceResultUse(execution,
            new(Mcp.ConversationMcpTool.Id, invocation, Convert.ToHexStringLower(SHA256.HashData(CapabilityReplyWire.Serialize(reply)))),
            operation);
        new ConversationResourceLineage(1, execution, [result.Source]).Validate();
        return result;
    }

    public static ConversationResourceResultUse CreateScript(ModelTurnProvenance execution,
        HostId<InvocationIdentity> invocation, CapabilityReply reply, int turnOutputUtf8Bytes)
    {
        Scripts.ConversationScriptTool.RequireMatch(reply, turnOutputUtf8Bytes);
        var result = new ConversationResourceResultUse(execution, new(Scripts.ConversationScriptTool.Id, invocation,
            Convert.ToHexStringLower(SHA256.HashData(CapabilityReplyWire.Serialize(reply)))));
        new ConversationResourceLineage(1, execution, [result.Source]).Validate();
        return result;
    }

    internal void Validate(ModelToolContext context, string capabilityId, ReadOnlySpan<byte> wire)
    {
        new ConversationResourceLineage(1, Execution, [Source]).Validate();
        var descriptor = string.Equals(capabilityId, SessionMetadataTool.Id, StringComparison.Ordinal)
            ? SessionMetadataTool.ConversationDescriptor : LocalWebPageTool.FindExact(capabilityId)
                ?? Mcp.ConversationMcpTool.FindExact(capabilityId)
                ?? Scripts.ConversationScriptTool.FindExact(capabilityId, ModelToolProtocol.TurnOutputUtf8Bytes(context.Constraints));
        if (descriptor is null || context.Constraints?.Version != 3 || context.ToolMode != ModelToolMode.InteractiveConversation
            || context.Provenance != Execution
            || !string.Equals(Source.CapabilityId, capabilityId, StringComparison.Ordinal)
            || !context.Tools.Any(tool => CapabilityReplyWire.IsExactDescriptor(tool, descriptor))
            || !string.Equals(Source.ResultDigest, Convert.ToHexStringLower(SHA256.HashData(wire)), StringComparison.Ordinal))
        { throw new InvalidDataException("Fresh resources cannot leave their exact selected-provider turn and result binding."); }
    }
}
