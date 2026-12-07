using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    public bool CanReviewOriginalMessageReuse => CanReadConversation && access.CanControl
        && !conversationSourceHeld && reviewOriginalMessageReuse is not null;

    public Task ReviewOriginalMessageReuseAsync(ConversationMessage message)
    {
        if (!CanReviewOriginalMessageReuse) { return Task.CompletedTask; }
        return RunConversationAsync(async (target, live) =>
        {
            var page = conversationPage;
            var completed = completedConversationMessage;
            var search = conversationSearchPage;
            var searchEpoch = conversationSearchEpoch;
            var fromPage = ObservedConversationMessages.Any(row => ReferenceEquals(row, message));
            var fromSearch = ConversationSearchMessages.Any(row => ReferenceEquals(row, message));
            if (!fromPage && !fromSearch)
            { throw new InvalidOperationException("Choose one of your messages shown in the conversation."); }
            bool Current() => live() && access.CanControl && !conversationSourceHeld
                && (fromPage ? ReferenceEquals(page, conversationPage) && ReferenceEquals(completed, completedConversationMessage)
                        && ObservedConversationMessages.Any(row => ReferenceEquals(row, message))
                    : ReferenceEquals(search, conversationSearchPage) && searchEpoch == conversationSearchEpoch);
            var result = await (reviewOriginalMessageReuse
                ?? throw new InvalidOperationException($"{AssistantNameDisplay.Current.Name} can't copy your message into a new request right now."))(
                    target, message, Current, lifetime.Token);
            if (!Current()) { throw new OperationCanceledException($"The conversation changed before {AssistantNameDisplay.Current.Name} could copy your message."); }
            conversationStatus = result;
        });
    }
}
