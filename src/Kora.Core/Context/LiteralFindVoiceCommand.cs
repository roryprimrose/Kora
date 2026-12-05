using Kora.Core.Configuration;

namespace Kora.Core.Context;

public sealed record LiteralFindVoiceCommand(LiteralFindVoiceCommand.Operation? Action, string? Literal = null)
{
    public enum Operation { First, Next, Previous, Clear }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["find text", "find next match", "find previous match", "clear find"];

    public static LiteralFindVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.TrimStart();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (!FixedPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.OrdinalIgnoreCase)))
        { return null; }
        if (text.StartsWith("find text ", StringComparison.OrdinalIgnoreCase))
        {
            var literal = text["find text ".Length..];
            return SnapshotLiteralFind.IsValidQuery(literal) && !input.Any(char.IsControl)
                ? new(Operation.First, literal) : new(Action: null);
        }
        if (input.Any(char.IsControl)) { return new(Action: null); }
        return text.TrimEnd().ToLowerInvariant() switch
        {
            "find next match" => new(Operation.Next),
            "find previous match" => new(Operation.Previous),
            "clear find" => new(Operation.Clear),
            _ => new(Action: null),
        };
    }
}
