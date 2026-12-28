using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Core.Storage;

/// <summary>Creates a fresh automation session with only its reviewed model and first message, atomically.</summary>
public interface IScheduledConversationStore
{
    /// <summary>Checks a retained terminal issue without exposing session content or renewing authority.</summary>
    ValueTask<bool> MatchesScheduledIssueAsync(HostId<SessionIdentity> session, ProviderProfileTuple model,
        ModelTurnReason reason, CancellationToken token);

    /// <summary>Commits the scheduled intent only while its host admission remains current.</summary>
    ValueTask<ConversationSubmissionReceipt> RetainScheduledConversationAsync(HostRequest request,
        ProviderProfileTuple model, string body, Func<bool> admitted, CancellationToken token);
}
