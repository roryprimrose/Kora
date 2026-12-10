using System.Globalization;

using Kora.Core.Configuration;

namespace Kora.Core.Commands;

public sealed record WaitingDecisionVoiceCommand(int? Number, bool IsValid)
{
    public static IReadOnlyList<string> FixedPhrases { get; } = ["waiting decisions"];
    public const string SelectionSyntax = "choose waiting decision <number>";

    public static WaitingDecisionVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim().TrimEnd('.', '?', '!').TrimEnd();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        const string prefix = "choose waiting decision";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("waiting decisions", StringComparison.OrdinalIgnoreCase)) { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(null, false); }
        if (string.Equals(text, "waiting decisions", StringComparison.OrdinalIgnoreCase)) { return new(null, true); }
        return text.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(text.AsSpan(prefix.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number > 0 ? new(number, true) : new(null, false);
    }
}
