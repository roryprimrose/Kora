using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Core.Storage;

/// <summary>Private display progress only. Showing an output is not a review or a task decision.</summary>
public interface ISessionOutputVisibilityStore
{
    /// <summary>Read the newest unseen assistant output per session, without message bodies.</summary>
    ValueTask<IReadOnlyDictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>> ReadUnseenOutputsAsync(
        CancellationToken token);

    /// <summary>Advance only if this exact visible answer is still the newest active output.</summary>
    /// <returns>The sequence of the single authority audit committed atomically with this answer's display
    /// marker, or null if nothing was written. A failed or uncertain commit must throw.</returns>
    ValueTask<long?> MarkOutputVisibleAsync(SessionWorkspaceEntry target, ConversationMessage answer,
        Func<bool> visible, CancellationToken token);
}
