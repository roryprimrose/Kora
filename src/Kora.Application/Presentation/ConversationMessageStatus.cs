using Kora.Core.Conversation;
using Kora.Core.Dependencies;

namespace Kora.Application.Presentation;

internal static class ConversationMessageStatus
{
    private const string CheckWork = "Open Activity and choose Check work before sending another request.";
    private const string ReadActivity = "Open Activity and choose Read activity to check what happened.";

    internal static string Describe(ConversationMessage message) => message.Outcome switch
    {
        null => "No reply recorded yet. Open Activity and choose Check work to see what's still running.",
        ModelTurnOutcome.Succeeded => "Answer received.",
        ModelTurnOutcome.TimedOut => "The request timed out. Work may still be running. " + CheckWork,
        ModelTurnOutcome.Cancelled when message.Execution is not null =>
            "The request was cancelled, but some work may still be running. " + CheckWork,
        ModelTurnOutcome.Cancelled => "The request was cancelled.",
        ModelTurnOutcome.AuthenticationRequired => "Sign-in required. Choose the provider in Settings > Models to sign in.",
        ModelTurnOutcome.QuotaExceeded => "The AI service reached its usage limit. Check your allowance with the service.",
        ModelTurnOutcome.Unknown when message.Reason == ModelTurnReason.HostInterrupted =>
            "The request was interrupted. Its outcome is unknown. " + CheckWork,
        ModelTurnOutcome.Unknown when message.Reason == ModelTurnReason.InvalidProviderResponse =>
            "The reply couldn't be verified. The outcome is unknown. " + CheckWork,
        ModelTurnOutcome.Unknown when message.Reason == ModelTurnReason.ToolResultRejected =>
            "The tool result couldn't be used. The outcome is unknown. " + CheckWork,
        ModelTurnOutcome.DeniedEgress => "Sending the requested data was blocked. " + ReadActivity,
        ModelTurnOutcome.Denied or ModelTurnOutcome.Unavailable => DescribeRefusal(message),
        _ => "The outcome of this request is unknown. " + CheckWork,
    };

    private static string DescribeRefusal(ConversationMessage message) => message.Reason switch
    {
        ModelTurnReason.UnregisteredModel or ModelTurnReason.QualificationPending or ModelTurnReason.GenerationNotEnabled =>
            "The selected model wasn't available. Check the available models in Settings > Models.",
        ModelTurnReason.ProviderBusy => "The AI service was busy. Open Activity and choose Check work to see what's running.",
        ModelTurnReason.ContextExpired when message is { OrdinaryText: true, Execution: null, Outcome: ModelTurnOutcome.Denied } =>
            "This request expired before it was sent. Review the original text before sending a new request.",
        ModelTurnReason.ContextExpired => "The information needed for this request expired. " + ReadActivity,
        ModelTurnReason.ContextMissing or ModelTurnReason.ContextMismatch =>
            "The information needed for this request was missing or had changed. " + ReadActivity,
        ModelTurnReason.EnvelopeLimitExceeded => "The request was too large. Review the message and reduce the included content.",
        ModelTurnReason.PolicyChanged or ModelTurnReason.InvalidPolicy =>
            "The request was blocked because its rules changed or couldn't be verified. " + ReadActivity,
        ModelTurnReason.EgressNotAdmitted or ModelTurnReason.LocalEvidenceNotDisclosable =>
            "The request was blocked to prevent sharing restricted information. " + ReadActivity,
        ModelTurnReason.ToolUseNotPermitted => "This request couldn't use the tool. " + ReadActivity,
        ModelTurnReason.ToolLoopBudgetExceeded => "The request reached its tool use limit. " + ReadActivity,
        ModelTurnReason.ToolResultRejected => "The tool result couldn't be used. " + ReadActivity,
        ModelTurnReason.InvalidProviderResponse => "The reply couldn't be verified. " + ReadActivity,
        _ when message.Outcome == ModelTurnOutcome.Denied => "This request was blocked. " + ReadActivity,
        _ => "No answer was available. " + ReadActivity,
    };
}
