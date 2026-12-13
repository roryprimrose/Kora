using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

public sealed record ConversationRetryLink(HostRequest Attempt, HostRevision Generation, long Sequence,
    ConversationMessageReference Source, ConversationMessageReference? PrefixTail, ConversationPathHead Before);
