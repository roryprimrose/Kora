using Kora.Core.Configuration;

namespace Kora.Core.Commands;

public sealed record SessionMetadataSearchVoiceCommand(SessionMetadataSearchVoiceCommand.Operation? Action)
{
    public enum Operation { Search, Next, Cancel, Clear }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["search all work metadata", "next all work metadata search", "cancel all work metadata search", "clear all work metadata search"];

    public static SessionMetadataSearchVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.TrimStart();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (!FixedPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.OrdinalIgnoreCase))) { return null; }
        if (input.Any(char.IsControl)) { return new(Action: null); }
        return new(text.TrimEnd().ToLowerInvariant() switch
        {
            "search all work metadata" => Operation.Search,
            "next all work metadata search" => Operation.Next,
            "cancel all work metadata search" => Operation.Cancel,
            "clear all work metadata search" => Operation.Clear,
            _ => null,
        });
    }
}
