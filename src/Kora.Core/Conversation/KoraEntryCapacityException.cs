namespace Kora.Core.Conversation;

public sealed class KoraEntryCapacityException()
    : InvalidOperationException("This chat has reached its limit of 200 Kora replies; nothing was run or evicted. Start a new chat.");
