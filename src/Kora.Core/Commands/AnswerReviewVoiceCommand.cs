using Kora.Core.Artifacts;

namespace Kora.Core.Commands;

public sealed record AnswerReviewVoiceCommand(bool? Reviewed)
{
    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["mark answer reviewed", "unmark answer reviewed"];

    public static AnswerReviewVoiceCommand? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return null; }
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input.Trim(), assistantName);
        if (!FixedPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.OrdinalIgnoreCase)))
        { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(Reviewed: null); }
        return text.ToLowerInvariant() switch
        {
            "mark answer reviewed" => new(true),
            "unmark answer reviewed" => new(false),
            _ => new(Reviewed: null),
        };
    }
}
