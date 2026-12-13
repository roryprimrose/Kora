using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

public sealed record ConversationPathHead(HostId<SessionIdentity> Session, HostRevision Generation,
    long Ceiling, long MessageRevision, long RetryRevision, long KoraCeiling);
