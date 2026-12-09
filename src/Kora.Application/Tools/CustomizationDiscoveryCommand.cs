using Kora.Core.Artifacts;
using System.Collections.Immutable;
using System.Globalization;

namespace Kora.Application.Tools;

public sealed record CustomizationDiscoveryCommand(string Request)
{
    public const string Phrase = "discover customizations";
    private const string DiscoveryPrefix = "discovery ";
    private static readonly (string Phrase, string Action)[] Actions =
    [
        ("refresh sources", "Sources"), ("skill mode", "SkillMode"), ("agent mode", "AgentMode"),
        ("targets", "Targets"), ("next targets", "NextTargets"), ("review", "Review"),
        ("confirm", "Confirm"), ("read skill", "ReadSkillByVoice"), ("enable skill", "EnableSkill"),
        ("review invocation", "PrepareSkill"), ("confirm invocation", "InvokeSkill"), ("close", "Close"),
    ];

    public static IReadOnlyList<string> FixedPhrases { get; } =
        Array.AsReadOnly(new[] { Phrase }.Concat(Actions.Select(action => DiscoveryPrefix + action.Phrase)).ToArray());

    public string Action { get; init; } = "Open";
    public ImmutableArray<int> Choices { get; init; } = [];

    public static CustomizationDiscoveryCommand? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return null; }
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input, assistantName);
        if (string.Equals(text, Phrase, StringComparison.OrdinalIgnoreCase)) { return new(string.Empty); }
        if (text.StartsWith(DiscoveryPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var action = text[DiscoveryPrefix.Length..];
            var normalized = action.ToLowerInvariant();
            var fixedAction = Actions.FirstOrDefault(item => string.Equals(item.Phrase, normalized, StringComparison.Ordinal)).Action;
            if (fixedAction is not null) { return new(string.Empty) { Action = fixedAction }; }
            var choose = action.StartsWith("choose ", StringComparison.OrdinalIgnoreCase);
            var target = action.StartsWith("target ", StringComparison.OrdinalIgnoreCase);
            if (choose || target)
            {
                var numbers = action[(choose ? "choose ".Length : "target ".Length)..].Split(',');
                if (numbers.Length is >= 1 and <= 6 && (!target || numbers.Length == 1))
                {
                    var parsed = ImmutableArray.CreateBuilder<int>();
                    foreach (var number in numbers)
                    {
                        if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                            || value < 1 || parsed.Contains(value))
                        { return new(string.Empty) { Action = "Invalid" }; }
                        parsed.Add(value);
                    }
                    return new(string.Empty) { Action = choose ? "Choose" : "Target", Choices = parsed.ToImmutable() };
                }
            }
            return new(string.Empty) { Action = "Invalid" };
        }
        return text.StartsWith(Phrase + " ", StringComparison.OrdinalIgnoreCase)
            ? new(text[(Phrase.Length + 1)..]) : null;
    }
}
