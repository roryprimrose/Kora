using System.Collections.Immutable;

using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

public sealed record ConversationPathSnapshot(ConversationPathHead Head,
    ImmutableArray<ConversationMessageReference> Messages, ImmutableArray<ConversationRetryLink> Links)
{
    public ImmutableArray<ConversationMessageReference> Active => ConversationPath.Resolve(this);
    public bool IsActive(ConversationMessage message) => Active.Contains(ConversationMessageReference.From(message));
    public bool Retired(HostRequest request) => ConversationPath.Retired(this).Contains(request);
}
