using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

public sealed record ConversationSubmissionReceipt(ConversationMessage Message, HostTaskRecord Task)
{
    public ConversationHistoryUsage? HistoryUsage { get; init; }
    // Only the live turn can suppress its acknowledgement. Never stored on the conversation message.
    public bool VisibilityRequested { get; init; }
    public System.Collections.Immutable.ImmutableArray<Kora.Core.Interaction.HostQuestionKey> Clarifications { get; init; } = [];
}
