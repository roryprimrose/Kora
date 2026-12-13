namespace Kora.Core.Conversation;

/// <summary>Volatile context-preparation counts, not disclosure authority or a stored receipt.</summary>
public sealed record ConversationHistoryUsage(int Included, int Omitted, int Ineligible);
