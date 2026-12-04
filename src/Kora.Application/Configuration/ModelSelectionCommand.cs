using Kora.Core.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>Deterministic read-only model phrases. They need no model, so they keep working when a model is broken.</summary>
public sealed record ModelSelectionCommand(ModelSelectionQuery Query, ProviderService? Service = null)
{
    private static readonly (string Spoken, ProviderService Service)[] ServiceNames =
    [
        ("on-device", ProviderService.Local), ("on device", ProviderService.Local), ("local", ProviderService.Local),
        ("ollama", ProviderService.Local), ("copilot", ProviderService.Copilot), ("github copilot", ProviderService.Copilot),
        ("claude", ProviderService.Claude), ("codex", ProviderService.Codex),
    ];

    private static readonly string[] ServicesPhrases = ["what ai services can i use"];
    private static readonly string[] ChatPhrases = ["which model is this chat using", "what model is this chat using"];
    private static readonly string[] ModelTemplates =
    [
        "what {0} models are available", "which {0} models are available", "which models can i use with {0}", "what models can i use with {0}",
    ];
    private const string MoreTemplate = "more {0} models";
    private const string DefaultTemplate = "what is my default {0} model";

    public static IReadOnlyList<string> FixedPhrases { get; } = Array.AsReadOnly(ServicesPhrases.Concat(ChatPhrases)
        .Concat(ServiceNames.SelectMany(name => ModelTemplates.Append(MoreTemplate).Append(DefaultTemplate)
            .Select(template => string.Format(System.Globalization.CultureInfo.InvariantCulture, template, name.Spoken))))
        .ToArray());

    public static ModelSelectionCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..]; }
        text = Normalize(text);
        if (ServicesPhrases.Contains(text, StringComparer.Ordinal)) { return new(ModelSelectionQuery.Services); }
        if (ChatPhrases.Contains(text, StringComparer.Ordinal)) { return new(ModelSelectionQuery.ChatModel); }
        foreach (var (spoken, service) in ServiceNames)
        {
            string Format(string template) => string.Format(System.Globalization.CultureInfo.InvariantCulture, template, spoken);
            if (ModelTemplates.Any(template => string.Equals(text, Format(template), StringComparison.Ordinal)))
            { return new(ModelSelectionQuery.Models, service); }
            if (string.Equals(text, Format(MoreTemplate), StringComparison.Ordinal)) { return new(ModelSelectionQuery.MoreModels, service); }
            if (string.Equals(text, Format(DefaultTemplate), StringComparison.Ordinal)) { return new(ModelSelectionQuery.DefaultModel, service); }
        }
        return null;
    }

    private static string Normalize(string text)
    {
        var words = text.Trim().TrimStart(',').TrimEnd('?', '.', '!').ToLowerInvariant()
            .Replace("what's", "what is", StringComparison.Ordinal)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words);
    }
}
