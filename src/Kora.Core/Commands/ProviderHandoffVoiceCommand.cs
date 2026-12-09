using System.Globalization;
using Kora.Core.Artifacts;

namespace Kora.Core.Commands;

public sealed record ProviderHandoffVoiceCommand(
    ProviderHandoffVoiceCommand.OperationKind Operation, IReadOnlyList<int> Evidence, bool IsActivated)
{
    /// <summary>An exact original-user operation on the current provider handoff review.</summary>
    public enum OperationKind
    {
        /// <summary>Malformed reserved input.</summary>
        Invalid,
        /// <summary>Inspect the exact pending handoff.</summary>
        Review,
        /// <summary>Remove numbered evidence and invalidate the previous review.</summary>
        Remove,
        /// <summary>Confirm the separately reviewed handoff.</summary>
        Confirm,
        /// <summary>Decline the handoff.</summary>
        Decline,
    }

    public const string RemovalPrefix = "remove handoff evidence";
    public const string RemovalSyntax = "remove handoff evidence <n>[,<n>...]";
    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["review provider handoff", "confirm provider handoff", "decline provider handoff", RemovalPrefix];

    public override string ToString() => nameof(ProviderHandoffVoiceCommand);

    public static ProviderHandoffVoiceCommand? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return null; }
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input, assistantName);
        if (!FixedPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.OrdinalIgnoreCase))) { return null; }
        var activated = !string.Equals(text, input, StringComparison.Ordinal);
        var operation = text.ToLowerInvariant() switch
        {
            "review provider handoff" => OperationKind.Review,
            "confirm provider handoff" => OperationKind.Confirm,
            "decline provider handoff" => OperationKind.Decline,
            _ => OperationKind.Invalid,
        };
        List<int> evidence = [];
        if (text.StartsWith(RemovalPrefix + " ", StringComparison.OrdinalIgnoreCase))
        {
            var parts = text[(RemovalPrefix.Length + 1)..].Split(',');
            if (parts.Length <= Kora.Core.Dependencies.ModelContextEnvelope.MaximumEvidenceItems
                && parts.All(part => int.TryParse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                    && number > 0 && number <= Kora.Core.Dependencies.ModelContextEnvelope.MaximumEvidenceItems
                    && !evidence.Contains(number) && Add(number)))
            { operation = OperationKind.Remove; }
        }
        return new(input.Any(char.IsControl) ? OperationKind.Invalid : operation, evidence.AsReadOnly(), activated);

        bool Add(int number) { evidence.Add(number); return true; }
    }
}
