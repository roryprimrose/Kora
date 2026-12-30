using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Core.Storage;

public interface IConversationContinuationStore
{
    ValueTask<ConversationContinuation?> InspectContinuationAsync(ConversationDispatchControl control, CancellationToken token);

    ValueTask<ConversationSubmissionReceipt> RetainIndependentMessageAsync(HostRequest request, ConversationContinuation observed,
        string body, bool ordinaryText, Func<bool> admitted, CancellationToken token);
}
