using Kora.Core.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>Shared normalization and service words for deterministic model phrases.</summary>
internal static class ModelPhraseText
{
    internal const int MaximumInputLength = 256;

    internal static readonly (string Spoken, ProviderService Service)[] ServiceNames =
    [
        ("on-device", ProviderService.Local), ("on device", ProviderService.Local), ("local", ProviderService.Local),
        ("ollama", ProviderService.Local), ("copilot", ProviderService.Copilot), ("github copilot", ProviderService.Copilot),
        ("claude", ProviderService.Claude), ("codex", ProviderService.Codex),
    ];

    /// <summary>Removes the activation name, surrounding punctuation, case and repeated spaces; null when the input is not a phrase.</summary>
    internal static string? Normalize(string input, string assistantName)
    {
        if (input.Length > MaximumInputLength || input.Any(char.IsControl)) { return null; }
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..]; }
        var words = text.Trim().TrimStart(',').TrimEnd('?', '.', '!').ToLowerInvariant()
            .Replace("what's", "what is", StringComparison.Ordinal)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words);
    }

    internal static ProviderService? Service(string spoken) =>
        ServiceNames.Where(item => string.Equals(item.Spoken, spoken, StringComparison.Ordinal))
            .Select(item => (ProviderService?)item.Service).FirstOrDefault();
}
