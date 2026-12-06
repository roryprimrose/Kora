using Kora.Core.Configuration;

namespace Kora.Application.KnowledgeSources;

public sealed record KnowledgeSourceQuestionVoiceCommand(KnowledgeSourceQuestionVoiceCommand.Operation? Action, string? Question = null)
{
    public enum Operation { Open, Find, Answer, Cancel }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["open linked source", "find source excerpts", "get source answer", "cancel source question"];

    public static KnowledgeSourceQuestionVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (!FixedPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.OrdinalIgnoreCase))) { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(Action: null); }
        if (text.StartsWith("find source excerpts:", StringComparison.OrdinalIgnoreCase))
        {
            var question = text["find source excerpts:".Length..].Trim();
            return question.Length == 0 ? new(Action: null) : new(Operation.Find, question);
        }
        return text.TrimEnd('.', '?', '!').TrimEnd().ToLowerInvariant() switch
        {
            "open linked source" => new(Operation.Open),
            "get source answer" => new(Operation.Answer),
            "cancel source question" => new(Operation.Cancel),
            _ => new(Action: null),
        };
    }
}
