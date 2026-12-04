using System.Collections.Immutable;
using System.Collections.ObjectModel;

using Kora.Core.Tools;

namespace Kora.Core.Dependencies;

/// <summary>Versioned host constraints for one serial local turn; content cannot widen them.</summary>
public sealed class ModelTurnConstraints
{
    // Version 2 restricts any host tool set, including the conversation's screen tools in the Kora catalogue.
    private static readonly ImmutableHashSet<string> Version2ToolIds =
        Mcp.KoraMcpCatalog.ToolIds.ToImmutableHashSet(StringComparer.Ordinal);
    private static readonly int MaximumVersion2Tools = Version2ToolIds.Count - 1;
    private static readonly ReadOnlyCollection<CapabilityDescriptor> ConversationResourceTools =
        Array.AsReadOnly(ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation)
            .Concat(Network.LocalWebPageTool.Descriptors).Append(SessionMetadataTool.ConversationDescriptor)
            .Append(Mcp.ConversationMcpTool.Descriptor).Append(Scripts.ConversationScriptTool.Descriptor).ToArray());

    public ModelTurnConstraints(int version, ImmutableArray<string> toolIds, int maximumCalls, int maximumRounds,
        int inputUtf8Bytes, int outputUtf8Bytes, int deadlineMilliseconds)
    {
        if (version is not (1 or 2 or 3) || toolIds.IsDefault
            || toolIds.Length > (version == 1 ? ReadOnlyCapabilityCatalog.Descriptors.Count
                : version == 2 ? MaximumVersion2Tools : ConversationResourceTools.Count)
            || toolIds.Distinct(StringComparer.Ordinal).Count() != toolIds.Length
            || toolIds.Any(id => version == 1 ? ReadOnlyCapabilityCatalog.FindExact(id) is null
                : version == 2 ? !Version2ToolIds.Contains(id)
                    || string.Equals(id, ModelToolProtocol.AskUserToolName, StringComparison.Ordinal)
                : !ConversationResourceTools.Any(tool => string.Equals(tool.Id, id, StringComparison.Ordinal)))
            || maximumCalls < 0 || maximumCalls > ModelToolProtocol.MaximumCalls
            || (version == 1 ? toolIds.IsEmpty != (maximumCalls == 0) : !toolIds.IsEmpty && maximumCalls == 0)
            || maximumRounds < 1 || maximumRounds > maximumCalls + 1
            || inputUtf8Bytes < 1 || inputUtf8Bytes > ModelToolProtocol.MaximumInputUtf8Bytes
            || outputUtf8Bytes < 1 || outputUtf8Bytes > (version == 1 ? ModelToolProtocol.MaximumOutputUtf8Bytes
                : ModelReplySizes.MaximumOutputUtf8Bytes)
            || deadlineMilliseconds < 1 || deadlineMilliseconds > ModelToolProtocol.Deadline.TotalMilliseconds)
        { throw new InvalidDataException("The complete turn constraints exceed the supported host contract."); }
        Version = version;
        ToolIds = toolIds;
        MaximumCalls = maximumCalls;
        MaximumRounds = maximumRounds;
        InputUtf8Bytes = inputUtf8Bytes;
        OutputUtf8Bytes = outputUtf8Bytes;
        DeadlineMilliseconds = deadlineMilliseconds;
    }

    public int Version { get; }
    public ImmutableArray<string> ToolIds { get; }
    public int MaximumCalls { get; }
    public int MaximumRounds { get; }
    public int InputUtf8Bytes { get; }
    public int OutputUtf8Bytes { get; }
    public int DeadlineMilliseconds { get; }

    public IReadOnlyList<CapabilityDescriptor> GetTools(ModelToolMode mode)
    {
        if (Version == 1 && mode != (ToolIds.IsEmpty ? ModelToolMode.None : ModelToolMode.ReadOnly)
            || Version == 2 && mode is ModelToolMode.LocalWebPage or ModelToolMode.McpReadOnly or ModelToolMode.HostedClarification
            || Version == 3 && mode != ModelToolMode.InteractiveConversation)
        { throw new InvalidDataException("Bounded constraints do not admit this tool mode."); }
        var available = Version == 3 ? ConversationResourceTools : ModelToolProtocol.GetTools(mode);
        if (ToolIds.Any(id => !available.Any(tool => string.Equals(tool.Id, id, StringComparison.Ordinal)))
            || mode == ModelToolMode.None && MaximumCalls != 0)
        { throw new InvalidDataException("Bounded local constraints do not admit this tool mode."); }
        // A conversation's script limits follow the reply size it captured when the turn started.
        return ToolIds.Select(id => string.Equals(id, Scripts.ConversationScriptTool.Id, StringComparison.Ordinal)
                ? Scripts.ConversationScriptTool.DescriptorFor(ModelToolProtocol.TurnOutputUtf8Bytes(this))
                : available.Single(tool => string.Equals(tool.Id, id, StringComparison.Ordinal)))
            .ToImmutableArray();
    }
}
