using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore
{
    // Full authority validation decodes every persisted record kind on open. Preparing their serializer contracts
    // off the startup path removes that one-time per-process cost without changing what validation checks.
    internal static void PrepareStartupSerialization() => HostInteractionCodec.PrepareMetadata(
    [
        typeof(AuthorityAudit), typeof(AuthorityChange[]), typeof(Observation), typeof(HostInteractionCodec.QuestionData),
        typeof(OperationGrant), typeof(SessionHistoryEvent), typeof(SessionHistoryPersistence.Source),
        typeof(SessionQueueEntry), typeof(SessionQueueOrder), typeof(MemoryData), typeof(AttachmentData),
        typeof(SavedConversationDraft), typeof(ConversationMessage), typeof(ConversationRetryLink),
        typeof(ConversationAttemptSettlement), typeof(RecoveryBinding), typeof(SessionPermissionAdmission), typeof(AnswerReview),
        typeof(SessionModelUsage), typeof(SessionKnowledgeSourceBinding), typeof(KoraConversationEntry),
        typeof(FileAccessRule), typeof(HostRequest),
    ]);
}
