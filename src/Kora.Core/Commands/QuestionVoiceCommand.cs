using Kora.Core.Configuration;

namespace Kora.Core.Commands;

public sealed record QuestionVoiceCommand(QuestionVoiceCommand.Operation? Action)
{
    public enum Operation
    {
        Answer,
        HearThenAnswer,
        Cancel,
        SubmitAnswer,
    }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["answer question", "hear then answer", "cancel question", "submit answer"];

    public static QuestionVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim().TrimEnd('.', '?', '!').TrimEnd();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (!FixedPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.OrdinalIgnoreCase)))
        { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(Action: null); }
        return text.ToLowerInvariant() switch
        {
            "answer question" => new(Operation.Answer),
            "hear then answer" => new(Operation.HearThenAnswer),
            "cancel question" => new(Operation.Cancel),
            "submit answer" => new(Operation.SubmitAnswer),
            _ => new(Action: null),
        };
    }
}
