using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Core.Storage;

public interface ISessionWorkspaceStore
{
    ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session,
        HostRevision expectedGeneration, long expectedMetadataRevision, CancellationToken cancellationToken);
    ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview,
        Func<bool> canControl, CancellationToken cancellationToken);
    /// <summary>Requires existing task authority; missing storage must never be initialized as an idle ledger.</summary>
    ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken cancellationToken);
    ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken cancellationToken);
    ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken cancellationToken);
    ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken cancellationToken);
    ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task,
        CancellationToken cancellationToken);
    /// <summary>Reads both inputs to one authority check. A missing or foreign task is never associated with the session.</summary>
    async ValueTask<(SessionWorkspaceEntry Session, HostTaskObservation? Task)> ReadSessionTaskAsync(
        HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken cancellationToken) =>
        (await ReadMetadataAsync(session, cancellationToken).ConfigureAwait(false),
            await ReadTaskAsync(session, task, cancellationToken).ConfigureAwait(false));
    ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest control, HostTaskCancellationTarget target,
        Func<bool> canControl, CancellationToken cancellationToken);
    ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name,
        Func<bool> canControl, CancellationToken cancellationToken);
    ValueTask<NewChatReceipt> CreateAutomaticSessionAsync(HostRequest request,
        Func<bool> canControl, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The session store does not support automatic chat naming.");
    /// <summary>Creates a blank chat only if no Active conversation qualifies for the ordinary list at commit.</summary>
    ValueTask<NewChatReceipt?> CreateAutomaticSessionIfNoActiveAsync(HostRequest request,
        Func<bool> canControl, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The session store cannot check for existing Active conversations at creation.");
    /// <summary>Reads the same rule as <see cref="CreateAutomaticSessionIfNoActiveAsync"/>, which rechecks it at commit.</summary>
    ValueTask<bool> HasListedActiveConversationAsync(CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The session store cannot check for existing Active conversations.");
    ValueTask<SessionWorkspaceEntry> SetAutomaticSessionNameAsync(HostRequest request, SessionWorkspaceEntry expected,
        SessionName name, SessionNameSource source, string? prompt, Conversation.ConversationMessage? answer,
        Func<bool> canControl, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The session store does not support audited automatic names.");
    ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision expectedGeneration,
        long expectedMetadataRevision, SessionName name, Func<bool> canControl, CancellationToken cancellationToken);
    ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken cancellationToken);
    ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken cancellationToken);
    /// <summary>Advisory only. Done, Restore and reviewed deletion must recheck every hold at the guarded write.</summary>
    ValueTask<bool> HasExplicitLifecycleHoldAsync(SessionWorkspaceEntry target, CancellationToken cancellationToken,
        bool forDeletion = false) =>
        throw new InvalidOperationException("This store cannot verify explicit session lifecycle holds.");
    ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision expectedGeneration,
        bool active, Func<bool> canControl, CancellationToken cancellationToken);
}
