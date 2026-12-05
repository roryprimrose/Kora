using Kora.Core;
using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Application.Visuals;

// Aggregates body-free running-conversation observations into the presence's work signal.
// Observations are volatile and may arrive out of order; they never confer control authority.
public sealed class PresenceActivityTracker
{
    private readonly Dictionary<HostId<SessionIdentity>, ConversationExecutionStatus> active = [];

    public PresenceWorkActivity Activity { get; private set; }

    /// <summary>Records one observation and reports whether the aggregate activity changed.</summary>
    /// <param name="isCurrent">Revalidates a Running observation against the live owner; stale ones mean retirement.</param>
    public bool Observe(ConversationExecutionStatus observation, Func<ConversationExecutionStatus, bool> isCurrent)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(isCurrent);
        var session = observation.Target.Request.SessionId;
        var executing = IsExecuting(observation, isCurrent);
        if (active.TryGetValue(session, out var known))
        {
            var sameTurn = known.Target.LeaseId == observation.Target.LeaseId
                && known.Target.Request == observation.Target.Request;
            if (sameTurn && known.Phase > observation.Phase) { return false; }
            if (!sameTurn && !executing && IsExecuting(known, isCurrent)) { return false; }
        }
        if (executing) { active[session] = observation; }
        else { active.Remove(session); }
        var next = active.Values.Any(status => status.CheckIn is not null) ? PresenceWorkActivity.AwaitingCheckIn
            : active.Count > 0 ? PresenceWorkActivity.Executing : PresenceWorkActivity.None;
        var changed = next != Activity;
        Activity = next;
        return changed;
    }

    /// <summary>Settled response states show running work; active input, failures and explicit hiding keep priority.</summary>
    public AssistantState Resolve(AssistantState response) =>
        response is not (AssistantState.Information or AssistantState.Success) ? response : Activity switch
        {
            PresenceWorkActivity.AwaitingCheckIn => AssistantState.Waiting,
            PresenceWorkActivity.Executing => AssistantState.Executing,
            _ => response,
        };

    private static bool IsExecuting(ConversationExecutionStatus status, Func<ConversationExecutionStatus, bool> isCurrent) =>
        status.Phase switch
        {
            ConversationExecutionPhase.Running => isCurrent(status),
            ConversationExecutionPhase.Cancelling or ConversationExecutionPhase.Completing => true,
            _ => false,
        };
}
