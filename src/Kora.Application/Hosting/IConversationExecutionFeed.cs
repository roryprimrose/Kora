using Kora.Core.Conversation;

namespace Kora.Application.Hosting;

/// <summary>Volatile running-conversation observations, not durable receipts or control authority.</summary>
public interface IConversationExecutionFeed
{
    event Action<ConversationExecutionStatus>? RunningConversationChanged;

    bool IsExecutionProgressCurrent(ConversationExecutionStatus observation);
}
