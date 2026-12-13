namespace Kora.Core.Conversation;

public sealed record ConversationRetryRetention(ConversationSubmissionReceipt Receipt, bool NewlyCommitted);
