using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;

namespace Kora.Core.Storage;

/// <summary>The initial state observed in the fresh session's creation transaction, not authority for a later send.</summary>
public sealed record NewChatReceipt(SessionWorkspaceEntry Session, ConversationPage Page, SessionPermissionPolicy Permission);
