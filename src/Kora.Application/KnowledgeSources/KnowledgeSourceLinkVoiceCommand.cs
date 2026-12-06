using Kora.Core.Configuration;

namespace Kora.Application.KnowledgeSources;

public sealed record KnowledgeSourceLinkVoiceCommand(KnowledgeSourceLinkVoiceCommand.Operation? Action, string? SourceName = null)
{
    public enum Operation { ReviewLink, ConfirmLink, ReviewUnlink, ConfirmUnlink, Cancel }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["review source link", "confirm source link", "review source unlink", "confirm source unlink", "cancel source link"];

    public static KnowledgeSourceLinkVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim().TrimEnd('.', '?', '!').TrimEnd();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (!FixedPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.OrdinalIgnoreCase))) { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(Action: null); }
        if (text.StartsWith("review source link ", StringComparison.OrdinalIgnoreCase))
        {
            var source = text["review source link ".Length..].Trim();
            return new(Operation.ReviewLink, source);
        }
        return text.ToLowerInvariant() switch
        {
            "confirm source link" => new(Operation.ConfirmLink),
            "review source unlink" => new(Operation.ReviewUnlink),
            "confirm source unlink" => new(Operation.ConfirmUnlink),
            "cancel source link" => new(Operation.Cancel),
            _ => new(Action: null),
        };
    }
}
