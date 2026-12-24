using System.Globalization;

using Avalonia.Data.Converters;

using Kora.Application.Configuration.RegisteredSettings;
using Kora.Application.Presentation;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora;

internal sealed class ChatMessageActionConverter : IValueConverter
{
    public static IValueConverter Status { get; } = new FuncValueConverter<ConversationMessage, string>(
        message => message is null ? string.Empty : ConversationMessageStatus.Describe(message));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is ConversationMessage message && parameter switch
        {
            "failed" => message.Request.Origin == RequestOrigin.LocalUi && message.Execution is not null
                && message.Outcome is ModelTurnOutcome.Unavailable
                or ModelTurnOutcome.AuthenticationRequired or ModelTurnOutcome.QuotaExceeded
                or ModelTurnOutcome.DeniedEgress or ModelTurnOutcome.Denied,
            "expired" => IsExpired(message),
            "branch" => message.Outcome is not null && !IsExpired(message),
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
