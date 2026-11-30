using Kora.Core.Storage;
using Kora.Core.Hosting;

namespace Kora.Core.Conversation.SessionRouting;

public sealed record SessionRouteDescriptor(SessionWorkspaceEntry Entry, Guid EvidenceId)
{
    public string Name => Entry.Metadata?.Name.Value ?? SessionName.Default;
    public SessionRouteCandidate Candidate => new(Entry.Authority.SessionId, EvidenceId);
}
