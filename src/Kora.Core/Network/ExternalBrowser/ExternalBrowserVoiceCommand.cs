using Kora.Core.Configuration;

namespace Kora.Core.Network.ExternalBrowser;

public sealed record ExternalBrowserVoiceCommand(ExternalBrowserVoiceCommand.Operation? Action)
{
    public enum Operation { Review, Confirm, Cancel }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["review external browser", "confirm external browser", "cancel external browser"];

    public static ExternalBrowserVoiceCommand? Parse(string input, string assistantName)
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
            "review external browser" => new(Operation.Review),
            "confirm external browser" => new(Operation.Confirm),
            "cancel external browser" => new(Operation.Cancel),
            _ => new(Action: null),
        };
    }
}
