using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal void PresentOriginalRequestSubmission(ConversationSubmissionReceipt receipt)
    {
        if (!CanCompose || selected?.Authority.SessionId != receipt.Message.Request.SessionId
            || selected.Authority.Generation != receipt.Message.Generation) { return; }
        if (!PublishConversationCompletion(receipt.Message)) { return; }
        conversationStatus = receipt.Message.AssistantResponse is null
            ? $"{AssistantNameDisplay.Current.Name} didn't answer this message (" + receipt.Message.Outcome + ", " + receipt.Message.Reason + ")."
            : string.Empty;
        NotifyConversation();
    }
}
