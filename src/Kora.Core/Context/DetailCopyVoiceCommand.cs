using Kora.Core.Configuration;

namespace Kora.Core.Context;

public sealed record DetailCopyVoiceCommand(DetailCopyVoiceCommand.Operation? Action)
{
    public enum Operation { All, Source, Selection, Confirm, Cancel }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["copy details all", "copy details source", "copy details selection", "confirm details copy", "cancel details copy"];

    public static DetailCopyVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.TrimStart();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (!text.StartsWith("copy details", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("confirm details copy", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("cancel details copy", StringComparison.OrdinalIgnoreCase))
        { return null; }
        if (input.Any(char.IsControl)) { return new(Action: null); }
        return text.TrimEnd().ToLowerInvariant() switch
        {
            "copy details all" => new(Operation.All),
            "copy details source" => new(Operation.Source),
            "copy details selection" => new(Operation.Selection),
            "confirm details copy" => new(Operation.Confirm),
            "cancel details copy" => new(Operation.Cancel),
            _ => new(Action: null),
        };
    }
}
