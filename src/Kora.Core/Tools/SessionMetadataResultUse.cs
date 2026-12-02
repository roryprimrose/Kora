using System.Security.Cryptography;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.Tools;

/// <summary>Host-only fresh-result correlation, not permission or reusable source authority.</summary>
public sealed record SessionMetadataResultUse(ModelTurnProvenance Execution, ConversationResourceLineage.Source Source)
{
    public static SessionMetadataResultUse Create(ModelTurnProvenance execution,
        HostId<InvocationIdentity> invocation, CapabilityReply reply)
    {
        if (reply.SessionMetadata is not { } metadata)
        { throw new InvalidDataException("A fresh metadata result requires its exact content-free snapshot."); }
        SessionMetadataTool.RequireMatch(reply, metadata.SessionId);
        var result = new SessionMetadataResultUse(execution,
            new(SessionMetadataTool.Id, invocation, Convert.ToHexStringLower(SHA256.HashData(CapabilityReplyWire.Serialize(reply)))));
        new ConversationResourceLineage(1, result.Execution, [result.Source]).Validate();
        return result;
    }

    internal void Validate(ModelToolContext context, string capabilityId, ReadOnlySpan<byte> wire)
    {
        new ConversationResourceLineage(1, Execution, [Source]).Validate();
        if (context.Constraints?.Version != 3 || context.ToolMode != ModelToolMode.InteractiveConversation
            || context.Provenance != Execution
            || !string.Equals(capabilityId, SessionMetadataTool.Id, StringComparison.Ordinal)
            || !string.Equals(Source.CapabilityId, capabilityId, StringComparison.Ordinal)
            || !context.Tools.Any(tool => CapabilityReplyWire.IsExactDescriptor(tool, SessionMetadataTool.ConversationDescriptor))
            || !string.Equals(Source.ResultDigest, Convert.ToHexStringLower(SHA256.HashData(wire)), StringComparison.Ordinal))
        { throw new InvalidDataException("Fresh metadata cannot leave its exact selected-provider turn and result binding."); }
    }
}
