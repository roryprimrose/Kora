using Kora.Core.Conversation;
using Kora.Core.Dependencies;

namespace Kora.Core.Automations;

public sealed record AutomationDispatchResult(AutomationRunStatus Status)
{
    public static AutomationRunStatus Classify(ConversationMessage message) => message.Outcome switch
    {
        _ when message.Reason == ModelTurnReason.HostAdmissionClosed || message.Outcome == ModelTurnOutcome.Unknown => message.Execution is null
            ? AutomationRunStatus.NotSubmitted : AutomationRunStatus.Uncertain,
        ModelTurnOutcome.Succeeded => AutomationRunStatus.Completed,
        null => AutomationRunStatus.Uncertain,
        ModelTurnOutcome.Cancelled or ModelTurnOutcome.TimedOut when message.Execution is not null
            => AutomationRunStatus.Uncertain,
        ModelTurnOutcome.Cancelled => AutomationRunStatus.Cancelled,
        _ when message.Execution is null => AutomationRunStatus.Blocked,
        _ => AutomationRunStatus.Failed,
    };
}
