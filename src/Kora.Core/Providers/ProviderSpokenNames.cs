using System.Text;

namespace Kora.Core.Providers;

/// <summary>
/// Deterministic spoken-name matching over advertised labels and IDs. Exact token matches win over prefix matches;
/// there is no similarity scoring, so an unclear name yields several matches or none, never a guess.
/// </summary>
public static class ProviderSpokenNames
{
    private static readonly string[] NumberWords =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "twenty",
    ];

    private static readonly HashSet<string> VendorWords = new(StringComparer.Ordinal)
    { "claude", "anthropic", "github", "copilot", "ollama", "openai", "codex" };

    public static IReadOnlyList<ProviderCatalogueModel> MatchModels(string spoken, IEnumerable<ProviderCatalogueModel> models) =>
        Match(spoken, models, model => [model.Label, model.Id.Value]);

    public static IReadOnlyList<ProviderProfileOption> MatchOptions(string spoken, IEnumerable<ProviderProfileOption> options) =>
        Match(spoken, options, option => [option.Label, option.Id.Value]);

    public static string[] Tokens(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text.ToLowerInvariant())
        { builder.Append(char.IsLetterOrDigit(character) ? character : ' '); }
        var words = builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => Array.IndexOf(NumberWords, word) is var number and >= 0 ? number.ToString(System.Globalization.CultureInfo.InvariantCulture) : word)
            .ToList();
        // "five point five" and "5.5" both become "5 5".
        for (var index = words.Count - 2; index > 0; index--)
        {
            if (words[index] is "point" or "dot" && char.IsDigit(words[index - 1][^1]) && char.IsDigit(words[index + 1][0]))
            { words.RemoveAt(index); }
        }
        return [.. words];
    }

    /// <summary>Matches spoken text against each item's display names and exact IDs with the same rules as models.</summary>
    public static IReadOnlyList<T> Match<T>(string spoken, IEnumerable<T> items, Func<T, string[]> names)
    {
        var query = Tokens(spoken);
        if (query.Length == 0) { return []; }
        var candidates = items.Select(item => (Item: item, Forms: names(item).Select(Tokens).SelectMany(Forms).ToArray())).ToArray();
        var exact = candidates.Where(candidate => candidate.Forms.Any(form => form.SequenceEqual(query, StringComparer.Ordinal)))
            .Select(candidate => candidate.Item).ToArray();
        return exact.Length != 0 ? exact
            : [.. candidates.Where(candidate => candidate.Forms.Any(form => form.Length > query.Length
                && form.Take(query.Length).SequenceEqual(query, StringComparer.Ordinal))).Select(candidate => candidate.Item)];
    }

    private static IEnumerable<string[]> Forms(string[] tokens)
    {
        yield return tokens;
        var skip = tokens.TakeWhile(VendorWords.Contains).Count();
        if (skip != 0 && skip < tokens.Length) { yield return tokens[skip..]; }
    }
}
