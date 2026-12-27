using Kora.Core.Configuration;

namespace Kora.Core.Commands;

/// <summary>Reserves the old private draft command so it cannot fall through to a send.</summary>
public static class RetiredNewRequestCommand
{
    private const string Phrase = "open new request";

    public static bool Matches(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return false; }
        var normalized = BuiltInCommandRouter.Normalize(input.Trim());
        return normalized.StartsWith(Phrase, StringComparison.Ordinal)
            || BuiltInCommandRouter.TryRemoveNormalizedActivationName(normalized, assistantName, out var remainder)
                && remainder.StartsWith(Phrase, StringComparison.Ordinal);
    }
}
