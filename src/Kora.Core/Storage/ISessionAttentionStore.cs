using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Core.Storage;

/// <summary>Session-owned presentation metadata, not a queue or a source of task authority.</summary>
public interface ISessionAttentionStore
{
    /// <summary>Project current waits and retained items without renewing activity.</summary>
    ValueTask<IReadOnlyList<SessionAttentionItem>> ReadAttentionAsync(CancellationToken token);
    /// <summary>Resolve a non-question against its original session and revision.</summary>
    ValueTask<SessionAttentionContent> ReadAttentionContentAsync(SessionAttentionItem item, CancellationToken token);
    /// <summary>Record the first notice from this live model execution.</summary>
    ValueTask<bool> RecordNoticeAsync(Dependencies.ModelTurnProvenance execution, HostRevision generation,
        string message, Func<bool> admitted, CancellationToken token);
    /// <summary>Record automatic output separately from task completion.</summary>
    ValueTask RecordDeliveryAsync(ConversationMessage message, ReplyDelivery delivery, CancellationToken token);
    /// <summary>Change only presentation of a current notice or blocked run.</summary>
    ValueTask<bool> ChangeAttentionAsync(HostRequest control, SessionAttentionItem item, SessionAttentionAction action,
        Func<bool> admitted, CancellationToken token);
}
