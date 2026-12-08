using Kora.Core.Configuration;

namespace Kora.Core.Commands;

public sealed record NoticeVoiceCommand(NoticeVoiceCommand.Operation? Action)
{
    public enum Operation
    {
        ReadExactResult,
        ReviewSelectedEvent,
        DismissSelectedEvent,
        DeferSelectedEvent,
        Quiet,
        ClearQuiet,
        EnableCompletion,
        DisableCompletion,
        Confirm,
        Cancel,
    }

    public static IReadOnlyList<string> FixedPhrases { get; } =
    [
        "read exact result",
        "review selected event",
        "dismiss selected event",
        "defer selected event",
        "quiet routine notices for this run",
        "turn routine quiet off",
        "enable completion voice notices for this run",
        "turn off completion voice notices",
        "confirm notice choice",
        "cancel notice choice",
    ];

    public static NoticeVoiceCommand? Parse(string input, string assistantName)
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
            "read exact result" => new(Operation.ReadExactResult),
            "review selected event" => new(Operation.ReviewSelectedEvent),
            "dismiss selected event" => new(Operation.DismissSelectedEvent),
            "defer selected event" => new(Operation.DeferSelectedEvent),
            "quiet routine notices for this run" => new(Operation.Quiet),
            "turn routine quiet off" => new(Operation.ClearQuiet),
            "enable completion voice notices for this run" => new(Operation.EnableCompletion),
            "turn off completion voice notices" => new(Operation.DisableCompletion),
            "confirm notice choice" => new(Operation.Confirm),
            "cancel notice choice" => new(Operation.Cancel),
            _ => new(Action: null),
        };
    }
}
