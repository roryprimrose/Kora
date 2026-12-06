using Kora.Core.Hosting;

namespace Kora.Core.Storage;

/// <summary>Reports which sessions hold conversation content: messages, replies, drafts, queued work or a file.</summary>
public interface ISessionConversationPresence
{
    ValueTask<IReadOnlySet<Guid>> ReadSessionsWithConversationAsync(
        IReadOnlyCollection<HostId<SessionIdentity>> sessions, CancellationToken cancellationToken);
}
