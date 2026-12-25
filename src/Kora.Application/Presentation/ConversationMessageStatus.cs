using Kora.Core.Conversation;
using Kora.Core.Dependencies;

namespace Kora.Application.Presentation;

internal static class ConversationMessageStatus
{
    private const string CheckWork = "Check work before sending another request.";
    private const string ReadActivity = "Read activity to check what happened.";

    // Host labels that conversation status writers put before a recovery sentence; anything else follows it.
    private static readonly string[] StatusLabels = ["", "Retry: ", "Your reply: "];

    /// <summary>
    /// Replaces the host-written recovery sentence <paramref name="shown"/> with <paramref name="routed"/> only where the host
    /// wrote it: at the start, or straight after a host label. The status is otherwise unchanged, including any later text
    /// that repeats the sentence.
    /// </summary>
    internal static string ForRoute(string status, string? shown, string? routed)
    {
        if (shown is null || routed is null || string.Equals(shown, routed, StringComparison.Ordinal)) { return status; }
        foreach (var label in StatusLabels)
        {
            if (status.Length >= label.Length + shown.Length && status.StartsWith(label, StringComparison.Ordinal)
                && string.CompareOrdinal(status, label.Length, shown, 0, shown.Length) == 0)
            {
                return string.Concat(label, routed, status.AsSpan(label.Length + shown.Length));
            }
        }
        return status;
    }

    private static string Activity(ConversationActivityRoute route, string action) => route == ConversationActivityRoute.ThroughWorkbench
        ? "Open the workbench, then open Activity and choose " + action
        : "Open Activity and choose " + action;

    internal static string Describe(ConversationMessage message,
        ConversationActivityRoute route = ConversationActivityRoute.Shown) => message.Outcome switch
    {
        null => "No reply recorded yet. " + Activity(route, "Check work to see what's still running."),
        ModelTurnOutcome.Succeeded => "Answer received.",
        ModelTurnOutcome.TimedOut => "The request timed out. Work may still be running. " + Activity(route, CheckWork),
        ModelTurnOutcome.Cancelled when message.Execution is not null =>
            "The request was cancelled, but some work may still be running. " + Activity(route, CheckWork),
        ModelTurnOutcome.Cancelled => "The request was cancelled.",
        ModelTurnOutcome.AuthenticationRequired => "Sign-in required. Choose the provider in Settings > Models to sign in.",
        ModelTurnOutcome.QuotaExceeded => "The AI service reached its usage limit. Check your allowance with the service.",
        ModelTurnOutcome.Unknown when message.Reason == ModelTurnReason.HostInterrupted =>
            "The request was interrupted. Its outcome is unknown. " + Activity(route, CheckWork),
        ModelTurnOutcome.Unknown when message.Reason == ModelTurnReason.InvalidProviderResponse =>
            "The reply couldn't be verified. The outcome is unknown. " + Activity(route, CheckWork),
        ModelTurnOutcome.Unknown when message.Reason == ModelTurnReason.ToolResultRejected =>
            "The tool result couldn't be used. The outcome is unknown. " + Activity(route, CheckWork),
        ModelTurnOutcome.DeniedEgress => "Sending the requested data was blocked. " + Activity(route, ReadActivity),
        ModelTurnOutcome.Denied or ModelTurnOutcome.Unavailable => DescribeRefusal(message, route),
        _ => "The outcome of this request is unknown. " + Activity(route, CheckWork),
    };

    private static string DescribeRefusal(ConversationMessage message, ConversationActivityRoute route) => message.Reason switch
    {
        ModelTurnReason.UnregisteredModel or ModelTurnReason.QualificationPending or ModelTurnReason.GenerationNotEnabled =>
            "The selected model wasn't available. Check the available models in Settings > Models.",
        ModelTurnReason.ProviderBusy => "The AI service was busy. " + Activity(route, "Check work to see what's running."),
        ModelTurnReason.ContextExpired when message is { OrdinaryText: true, Execution: null, Outcome: ModelTurnOutcome.Denied } =>
            "This request expired before it was sent. Review the original text before sending a new request.",
        ModelTurnReason.ContextExpired => "The information needed for this request expired. " + Activity(route, ReadActivity),
        ModelTurnReason.ContextMissing or ModelTurnReason.ContextMismatch =>
            "The information needed for this request was missing or had changed. " + Activity(route, ReadActivity),
        ModelTurnReason.EnvelopeLimitExceeded => "The request was too large. Review the message and reduce the included content.",
        ModelTurnReason.PolicyChanged or ModelTurnReason.InvalidPolicy =>
            "The request was blocked because its rules changed or couldn't be verified. " + Activity(route, ReadActivity),
        ModelTurnReason.EgressNotAdmitted or ModelTurnReason.LocalEvidenceNotDisclosable =>
            "The request was blocked to prevent sharing restricted information. " + Activity(route, ReadActivity),
        ModelTurnReason.ToolUseNotPermitted => "This request couldn't use the tool. " + Activity(route, ReadActivity),
        ModelTurnReason.ToolLoopBudgetExceeded => "The request reached its tool use limit. " + Activity(route, ReadActivity),
        ModelTurnReason.ToolResultRejected => "The tool result couldn't be used. " + Activity(route, ReadActivity),
        ModelTurnReason.InvalidProviderResponse => "The reply couldn't be verified. " + Activity(route, ReadActivity),
        _ when message.Outcome == ModelTurnOutcome.Denied => "This request was blocked. " + Activity(route, ReadActivity),
        _ => "No answer was available. " + Activity(route, ReadActivity),
    };
}
