using Kora.Core.Configuration;

namespace Kora.Core.Commands;

public sealed record GrantVoiceCommand(GrantVoiceCommand.Operation? Action)
{
    public enum Operation { Review, Confirm, Cancel, HistoryRead, HistoryNext, BatchReview, BatchConfirm, BatchCancel }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["grant revocation review", "grant revocation confirm", "grant revocation cancel",
            "grant history read", "grant history next",
            "grant batch revocation review", "grant batch revocation confirm", "grant batch revocation cancel"];

    public static GrantVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim().TrimEnd('.', '?', '!').TrimEnd();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (!text.StartsWith("grant revocation", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("grant batch revocation", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("grant history", StringComparison.OrdinalIgnoreCase)) { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(Action: null); }
        return text.ToLowerInvariant() switch
        {
            "grant revocation review" => new(Operation.Review),
            "grant revocation confirm" => new(Operation.Confirm),
            "grant revocation cancel" => new(Operation.Cancel),
            "grant history read" => new(Operation.HistoryRead),
            "grant history next" => new(Operation.HistoryNext),
            "grant batch revocation review" => new(Operation.BatchReview),
            "grant batch revocation confirm" => new(Operation.BatchConfirm),
            "grant batch revocation cancel" => new(Operation.BatchCancel),
            _ => new(Action: null),
        };
    }
}
