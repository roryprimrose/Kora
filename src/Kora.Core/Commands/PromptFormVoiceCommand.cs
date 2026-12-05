using Kora.Core.Artifacts;
using Kora.Core.Storage;

namespace Kora.Core.Commands;

public sealed record PromptFormVoiceCommand(PromptFormVoiceCommand.Operation? Action, string? TargetName = null)
{
    public enum Operation
    {
        Preview,
        Target,
        Review,
        Confirm,
        Cancel,
    }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["prompt form preview", "prompt form target", "prompt form review", "prompt form confirm", "prompt form cancel"];

    public static PromptFormVoiceCommand? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return null; }
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input.Trim(), assistantName);
        if (!text.StartsWith("prompt form", StringComparison.OrdinalIgnoreCase)) { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(Action: null); }
        const string target = "prompt form target ";
        if (text.StartsWith(target, StringComparison.OrdinalIgnoreCase))
        {
            var name = text[target.Length..];
            return SessionListSearch.IsValid(SessionListSearchKind.ExactName, SessionListFilter.Active, name)
                ? new(Operation.Target, name) : new(Action: null);
        }
        return text.TrimEnd('.', '?', '!').ToLowerInvariant() switch
        {
            "prompt form preview" => new(Operation.Preview),
            "prompt form review" => new(Operation.Review),
            "prompt form confirm" => new(Operation.Confirm),
            "prompt form cancel" => new(Operation.Cancel),
            _ => new(Action: null),
        };
    }
}
