using System.Collections.Immutable;

using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

/// <summary>
/// One exact operational conversation commit: its request, transition revision, the authority sequence it took and
/// every row it changed. It describes only that transaction; it never renews authority and is never read from audit.
/// </summary>
public sealed record ConversationAuthorityCommit(HostRequest Request, HostRevision Generation, int Revision,
    long Sequence, ImmutableArray<ConversationCommitChange> Changes);