using System.Collections.Immutable;

using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Network;
using Kora.Core.Tools;

namespace Kora.Core.Conversation;

/// <summary>Content-free host derivation metadata; retained answers do not renew current-turn resource use.</summary>
public sealed record ConversationResourceLineage(int Version, ModelTurnProvenance Provenance,
    ImmutableArray<ConversationResourceLineage.Source> Sources)
{
    public const int MaximumSources = 2;

    public sealed record Source(string CapabilityId, HostId<InvocationIdentity> Invocation, string ResultDigest);

    public void Validate()
    {
        if (Version != 1 || Provenance?.Request is not { InvocationId: null } original
            || original.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice or RequestOrigin.Scheduled)
            || Sources.IsDefaultOrEmpty || Sources.Length > MaximumSources
            || Sources.Any(source => source is null
                || !string.Equals(source.CapabilityId, LocalWebPageTool.Descriptor.Id, StringComparison.Ordinal)
                    && !string.Equals(source.CapabilityId, SessionMetadataTool.Id, StringComparison.Ordinal)
                    && !string.Equals(source.CapabilityId, Mcp.ConversationMcpTool.Id, StringComparison.Ordinal)
                    && !string.Equals(source.CapabilityId, Scripts.ConversationScriptTool.Id, StringComparison.Ordinal)
                || source.ResultDigest is not { Length: 64 }
                || source.ResultDigest.Any(character => !char.IsAsciiHexDigit(character) || char.IsAsciiLetterUpper(character)))
            || Sources.Select(source => source.CapabilityId).Distinct(StringComparer.Ordinal).Count() != Sources.Length
            || Sources.Select(source => source.Invocation).Distinct().Count() != Sources.Length)
        { throw new InvalidDataException("Resource derivation requires distinct bounded host-recorded page/metadata/MCP/script references."); }
        ModelToolProtocol.ValidateProvenance(Provenance);
        foreach (var source in Sources) { source.Invocation.Validate(); }
    }

    public bool Equals(ConversationResourceLineage? other) => other is not null
        && Version == other.Version && Provenance == other.Provenance
        && Sources.AsSpan().SequenceEqual(other.Sources.AsSpan());

    public override int GetHashCode() => HashCode.Combine(Version, Provenance);
}
