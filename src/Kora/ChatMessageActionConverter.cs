using System.Globalization;

using Avalonia.Data.Converters;

using Kora.Application.Configuration.RegisteredSettings;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora;

internal sealed class ChatMessageActionConverter : IValueConverter
{
    /// <summary>Describes a message's outcome for its presenter: the message, then whether that view hides Activity.</summary>
    public static IMultiValueConverter Status { get; } = new FuncMultiValueConverter<object?, string>(values =>
    {
        var bound = values.ToArray();
        if (bound is [ConversationMessage { HasAssistantResponse: true }, ..]
            || bound is [ConversationMessage pending, _, SessionsViewModel model, ..] && model.HasMessageProgress(pending))
        { return string.Empty; }
        if (bound is [ConversationMessage { Outcome: ModelTurnOutcome.Unknown, Reason: ModelTurnReason.ProviderOutcome,
                Execution.Selection.Provider: ModelProviderIdentity.Copilot }, bool, SessionsViewModel session, ..])
        {
            return (ConversationMessageStatus.CopilotReplyUnconfirmed + " " + session.UnconfirmedReplyGuidance).TrimEnd();
        }
        return bound is [ConversationMessage message, ..]
            ? AutomationDispatcher.DescribeIssue(message) ?? ConversationMessageStatus.Describe(message, Route(bound))
            : string.Empty;
    });

    /// <summary>Routes the conversation status for its presenter: the status, whether that view hides Activity, then the sessions model.</summary>
    public static IMultiValueConverter StatusRoute { get; } = new FuncMultiValueConverter<object?, string>(values =>
    {
        var bound = values.ToArray();
        return bound switch
        {
            [string status, _, SessionsViewModel model] => model.RouteConversationStatus(status, Route(bound)),
            [string status, ..] => status,
            _ => string.Empty,
        };
    });

    private static ConversationActivityRoute Route(object?[] bound) =>
        bound is [_, true or CompactSessionWindow, ..] ? ConversationActivityRoute.ThroughWorkbench : ConversationActivityRoute.Shown;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is ConversationMessage message && parameter switch
        {
            "failed" => message.Request.Origin == RequestOrigin.LocalUi && message.Execution is not null
                && message.Outcome is ModelTurnOutcome.Unavailable
                or ModelTurnOutcome.AuthenticationRequired or ModelTurnOutcome.QuotaExceeded
                or ModelTurnOutcome.DeniedEgress or ModelTurnOutcome.Denied,
            "expired" => IsExpired(message),
            "branch" => message.Request.Origin != RequestOrigin.Scheduled && message.Execution is not null
                && message.Outcome is not (null or ModelTurnOutcome.Unknown),
            "history" => message.AssistantResponse is { } answer && ModelHistoryContextProposal.IsAdvisory(answer.Body),
            "setting" => message.AssistantResponse is { } suggestion && IsSettingSuggestion(suggestion.Body),
            _ => throw new ArgumentException("Unknown conversation action.", nameof(parameter)),
        };

    private static bool IsExpired(ConversationMessage message) => message is { OrdinaryText: true, Version: 1, Revision: 2,
        Outcome: ModelTurnOutcome.Denied, Reason: ModelTurnReason.ContextExpired };

    private static bool IsSettingSuggestion(string body)
    {
        if (!body.StartsWith("set ", StringComparison.OrdinalIgnoreCase)
            && !body.StartsWith("reset ", StringComparison.OrdinalIgnoreCase)) { return false; }
        try { return RegisteredSettingSuggestionCollection.Parse(body).Count > 0; }
        catch (InvalidDataException) { return false; }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
