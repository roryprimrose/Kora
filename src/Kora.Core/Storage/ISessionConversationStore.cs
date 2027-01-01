using Kora.Core.Conversation;
using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Providers;
using System.Collections.Immutable;

namespace Kora.Core.Storage;

/// <summary>One private consolidated authority; no caller-supplied append, replay or provider choice.</summary>
public interface ISessionConversationStore
{
    bool SupportsConversationRetry => false;
    bool SupportsQueuedTimeoutRetry => false;
    /// <summary>Replaces only a settled timeout, preserving the exact paused tail. Does not resume it.</summary>
    ValueTask<ConversationRetryRetention> RetainQueuedTimeoutRetryAsync(HostRequest request, SessionWorkspaceEntry target,
        ConversationPathHead expected, ConversationMessageReference source, ImmutableArray<ConversationMessageReference> preservedTail,
        Func<bool> admitted, CancellationToken token) =>
        throw new InvalidOperationException("This store cannot retry a timeout ahead of waiting messages.");
    ValueTask<ConversationPathSnapshot> ReadConversationPathAsync(HostId<SessionIdentity> session, CancellationToken token) =>
        throw new InvalidOperationException("This store does not support native history retry.");
    ValueTask<ConversationAttemptSettlement?> ReadAttemptSettlementAsync(HostId<SessionIdentity> session,
        HostId<RequestIdentity> request, CancellationToken token) =>
        throw new InvalidOperationException("This store does not support attempt settlement.");
    ValueTask<ConversationRetryRetention> RetainConversationRetryAsync(HostRequest request, SessionWorkspaceEntry target,
        ConversationPathHead expected, ConversationMessageReference source, Func<bool> admitted, CancellationToken token,
        string? editedBody = null) =>
        throw new InvalidOperationException("This store does not support atomic native retry.");
    ValueTask<ConversationSubmissionReceipt> CompleteSettledConversationExecutionAsync(HostRequest request,
        ModelTurnResult result, ConversationAttemptJoinProof proof, Func<bool> admitted, CancellationToken token) =>
        throw new InvalidOperationException("This store does not support settled completion.");
    /// <summary>The readback-bound policy changed; no automatic original-text retention committed.</summary>
    sealed class PermissionChangedException()
        : InvalidOperationException("The destination permission changed. Review the original request before submitting.");
    /// <summary>Observes the complete ordered historical source metadata, without source-body access.</summary>
    ValueTask<System.Collections.Immutable.ImmutableArray<SubmittedHistoryAvailability>> ReadSubmittedContextAvailabilityAsync(
        ConversationMessage answer, CancellationToken token) =>
        answer.SubmittedContext is { MemorySources.IsDefaultOrEmpty: true, ProfileMemorySources.IsDefaultOrEmpty: true }
            ? ReadSubmittedHistoryAvailabilityAsync(answer, token)
            : throw new InvalidOperationException("The conversation store does not support submitted memory metadata observation.");
    /// <summary>Observes source-row metadata only, without hydrating source bodies or renewing activity.</summary>
    ValueTask<System.Collections.Immutable.ImmutableArray<SubmittedHistoryAvailability>> ReadSubmittedHistoryAvailabilityAsync(
        ConversationMessage answer, CancellationToken token) =>
        throw new InvalidOperationException("The conversation store does not support historical source metadata observation.");
    ValueTask<HostQuestionRecord> CreateVerifiedLocalHandoffAsync(LocalUnavailableObservation observation,
        ModelContextEnvelope context, ProviderProfileTuple profile, ModelProviderSelection destination,
        SessionProviderProfile providerState, Func<bool> admitted, CancellationToken token) =>
        throw new InvalidOperationException("The conversation store does not support verified local handoff review.");
    ValueTask<ConversationHandoffCommit> CommitVerifiedLocalHandoffAsync(LocalUnavailableObservation observation,
        HostQuestionRecord review, ModelContextEnvelope context, ModelContextEnvelope successor,
        ProviderProfileTuple profile, ModelProviderSelection destination, SessionProviderProfile providerState,
        Func<bool> admitted, CancellationToken token) =>
        throw new InvalidOperationException("The conversation store does not support atomic verified local handoff.");
    ValueTask<HostTaskRecord> RecordConversationCredentialRejectionAsync(HostRequest request,
        HostRevision generation, Func<bool> admitted, CancellationToken token);
    ValueTask<ConversationDraftSnapshot> ReadConversationDraftAsync(HostId<SessionIdentity> session, CancellationToken token);
    ValueTask<ConversationDraftSnapshot> CommitConversationDraftAsync(HostRequest control,
        ConversationDraftSnapshot expected, string? body, Func<bool> admitted, CancellationToken token);
    ValueTask<ConversationSubmissionReceipt> RetainConversationMessageAsync(HostRequest request,
        HostRevision generation, long expectedMetadataRevision, string body, Func<bool> admitted, CancellationToken token);
    /// <summary>Atomically checks the readback-bound policy and audits automatic approval with original-text retention.</summary>
    ValueTask<ConversationSubmissionReceipt> RetainPermissionBoundConversationAsync(HostRequest request,
        HostRevision generation, long expectedMetadataRevision, string body, IReadOnlyList<HostRequest> predecessors,
        SessionPermissionPolicy expected, AutomaticApprovalAudit approval, Func<bool> admitted, CancellationToken token) =>
        throw new InvalidOperationException("The conversation store cannot atomically admit a permission-bound original request.");
    ValueTask<ConversationSubmissionReceipt> RetainPendingConversationMessageAsync(HostRequest request,
        HostRevision generation, long expectedMetadataRevision, string body, IReadOnlyList<HostRequest> predecessors,
        Func<bool> admitted, CancellationToken token) =>
        predecessors.Count == 0
            ? RetainConversationMessageAsync(request, generation, expectedMetadataRevision, body, admitted, token)
            : throw new InvalidOperationException("The conversation store does not support pending original requests.");
    ValueTask<ConversationSubmissionReceipt> CompleteConversationSubmissionAsync(HostRequest request,
        ModelTurnOutcome outcome, ModelTurnReason reason, Func<bool> admitted, CancellationToken token);
    /// <summary>Retains host-classified bare ordinary text and optional historical attribution in the normal FIFO transaction.</summary>
    ValueTask<ConversationSubmissionReceipt> RetainOrdinaryPendingConversationAsync(HostRequest request,
        HostRevision generation, long expectedMetadataRevision, string body, IReadOnlyList<HostRequest> predecessors,
        ExpiredOrdinaryRequestSource? original, Func<bool> admitted, CancellationToken token) =>
        original is null
            ? RetainPendingConversationMessageAsync(request, generation, expectedMetadataRevision, body, predecessors, admitted, token)
            : throw new InvalidOperationException("The conversation store cannot attest ordinary original-text provenance.");
    /// <summary>Cancels a never-dispatched original under an exact canonical session/metadata commit guard.</summary>
    ValueTask<ConversationSubmissionReceipt> CancelPendingConversationSubmissionAsync(HostRequest request,
        SessionWorkspaceEntry expected, Func<bool> admitted, CancellationToken token) =>
        throw new InvalidOperationException("The conversation store does not support exact pending-only cancellation.");
    ValueTask<ConversationSubmissionReceipt> BeginConversationExecutionAsync(HostRequest request,
        ModelTurnProvenance provenance, long metadataRevision, Func<bool> admitted, CancellationToken token) =>
        throw new InvalidOperationException("The conversation store does not support admitted execution.");
    ValueTask<ConversationSubmissionReceipt> CompleteConversationExecutionAsync(HostRequest request,
        ModelTurnResult result, Func<bool> admitted, CancellationToken token) =>
        throw new InvalidOperationException("The conversation store does not support admitted assistant completion.");
    ValueTask<ConversationPage> ReadConversationPageAsync(HostId<SessionIdentity> session,
        ConversationCursor? cursor, int limit, CancellationToken token);
    /// <summary>Reads one actually retained original record from the exact session, without lifecycle or activity changes.</summary>
    ValueTask<ConversationMessage> ReadConversationMessageAsync(HostId<SessionIdentity> session,
        HostId<RequestIdentity> request, CancellationToken token);
    /// <summary>Checks a bounded set of exact history sources, including any advisory source, without publishing bodies.
    /// The synchronous guard must check current admission without opening the store.</summary>
    async ValueTask<bool> MatchesConversationSourcesAsync(SessionWorkspaceEntry target,
        System.Collections.Immutable.ImmutableArray<ConversationMessage> sources, Action requireCurrent, CancellationToken token)
    {
        ConversationHistoryContext.ValidateSourceSet(sources);
        foreach (var source in sources)
        {
            requireCurrent();
            var actual = await ReadConversationMessageAsync(target.Authority.SessionId, source.Request.RequestId, token)
                .ConfigureAwait(false);
            requireCurrent();
            if (actual != source) { return false; }
        }
        return true;
    }
    /// <summary>Whether this store keeps Kora chat entries; a store without them has none to read.</summary>
    bool SupportsKoraEntries => false;
    /// <summary>Admits a chat command before it runs: exact Active target, current generation/metadata and free entry capacity.</summary>
    ValueTask<KoraEntryAdmission> AdmitKoraEntryAsync(HostRequest request, SessionWorkspaceEntry target, string command,
        CancellationToken token) =>
        throw new InvalidOperationException("The conversation store does not support Kora chat entries.");
    /// <summary>Retains Kora's reply to an admitted chat command in that exact session; it never retargets.</summary>
    ValueTask<KoraConversationEntry> RetainKoraEntryAsync(KoraEntryAdmission admission, KoraEntryRetention retention,
        KoraEntryOutcome outcome, string title, string body, Func<bool> admitted, CancellationToken token,
        IReadOnlyList<SettingsLink>? settingsLinks = null) =>
        throw new InvalidOperationException("The conversation store does not support Kora chat entries.");
    /// <summary>Reads every retained Kora chat entry of the exact session in timeline order, without renewing activity.</summary>
    ValueTask<System.Collections.Immutable.ImmutableArray<KoraConversationEntry>> ReadKoraEntriesAsync(
        HostId<SessionIdentity> session, CancellationToken token) =>
        throw new InvalidOperationException("The conversation store does not support Kora chat entries.");
}
