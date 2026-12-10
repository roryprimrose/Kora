using System.Text;
using System.Text.Json;

namespace Kora.Core.Actions;

/// <summary>Untrusted interpretation data, never an action, answer or approval.</summary>
public sealed record NaturalLanguageActionProposal(
    NaturalLanguageActionProposal.MatchKind Match, string? ActionId, string? Alias, double Confidence)
{
    public enum MatchKind { None, Ambiguous, Clear }
    private static readonly string[] Fields = ["action", "alias", "confidence", "match"];

    public static NaturalLanguageActionProposal Parse(string text)
    {
        if (Encoding.UTF8.GetByteCount(text) > 4096)
        { throw new InvalidDataException("The interpretation exceeded its output bound."); }
        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 2 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)
                    .SequenceEqual(Fields, StringComparer.Ordinal))
            { throw new InvalidDataException("Interpretation requires exact unique fields."); }
            var match = root.GetProperty("match");
            var action = root.GetProperty("action");
            var alias = root.GetProperty("alias");
            var confidence = root.GetProperty("confidence");
            if (match.ValueKind != JsonValueKind.String
                || confidence.ValueKind != JsonValueKind.Number || !confidence.TryGetDouble(out var score)
                || !double.IsFinite(score) || score is < 0 or > 1)
            { throw new InvalidDataException("Invalid interpretation field types or confidence."); }
            var kind = match.GetString() switch
            {
                "none" => MatchKind.None,
                "ambiguous" => MatchKind.Ambiguous,
                "clear" => MatchKind.Clear,
                _ => throw new InvalidDataException("Unknown interpretation match."),
            };
            if (kind == MatchKind.Clear)
            {
                if (action.ValueKind != JsonValueKind.String || alias.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(action.GetString()) || string.IsNullOrWhiteSpace(alias.GetString())
                    || action.GetString()!.Any(char.IsControl) || alias.GetString()!.Any(char.IsControl))
                { throw new InvalidDataException("A clear interpretation requires one inert action and alias."); }
                return new(kind, action.GetString(), alias.GetString(), score);
            }
            if (action.ValueKind != JsonValueKind.Null || alias.ValueKind != JsonValueKind.Null)
            { throw new InvalidDataException("An unclear interpretation cannot carry an action."); }
            return new(kind, null, null, score);
        }
        catch (JsonException exception)
        { throw new InvalidDataException("Invalid interpretation JSON; no action was selected.", exception); }
    }
}
