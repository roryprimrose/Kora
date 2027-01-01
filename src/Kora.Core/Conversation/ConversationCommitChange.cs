using System.Runtime.InteropServices;

namespace Kora.Core.Conversation;

[StructLayout(LayoutKind.Auto)]
public readonly record struct ConversationCommitChange(ConversationCommitChangeKind Kind, Guid Id, long Revision);