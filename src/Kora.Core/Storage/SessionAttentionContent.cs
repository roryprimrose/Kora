using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Core.Storage;

public sealed record SessionAttentionContent(HostRequest Request, string Text, ConversationMessage? Blocked = null);
