using System.Globalization;
using System.Text;
using Kora.Core.Commands;
using Kora.Core.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>Only explicitly app-scoped directives are admitted here; exact-session review uses its independent parser.</summary>
public sealed record ProviderProfileCommand(AppearanceCommandOperation Operation, ProviderService? Service = null,
    string? Model = null, string? Reasoning = null, string? Context = null, string? Account = null, long CatalogueRevision = 0,
    bool TupleOnly = false, bool SignIn = false, string? Error = null, ProviderProfileField? Field = null,
    ProviderChoiceId? FieldValue = null, Guid? Confirmation = null, bool Cancel = false, bool Refresh = false,
    bool ReviewSuggestion = false, bool DiscardSuggestion = false)
{
    public const string ServiceOption = "settings.providers.default-service";
    public const string ProfileOption = "settings.providers.profile";
    public const string Syntax = "list app provider settings | get/status settings.providers.profile | "
        + "set settings.providers.default-service to Unset|Local|Copilot|Claude|Codex | reset settings.providers.default-service | "
        + "set settings.providers.profile to <model-id> <reasoning-id> <context-id> for <account-id> at <catalogue-revision> | "
        + "set settings.providers.<model|reasoning|context> to <exact-id> for <account-id> at <catalogue-revision> | "
        + "confirm/cancel settings.providers.profile <host-issued-confirmation-id> | "
        + "reset settings.providers.profile | list settings.providers.models [for <service>] | refresh settings.providers.profile [for <service>] | "
        + "review/cancel settings.providers.suggestion | sign in settings.providers.default-service (opens the native sign-in window)";
    public static IReadOnlyList<string> FixedPhrases { get; } = ["list app provider settings", "get " + ProfileOption,
        "status " + ProfileOption, "get settings.providers.model", "get settings.providers.reasoning", "get settings.providers.context",
        "status settings.providers.model", "status settings.providers.reasoning", "status settings.providers.context",
        "get " + ServiceOption, "list settings.providers.models", "reset " + ServiceOption, "reset " + ProfileOption, "refresh " + ProfileOption,
        "list settings.providers.models for Local", "list settings.providers.models for Copilot",
        "list settings.providers.models for Claude", "list settings.providers.models for Codex",
        "refresh " + ProfileOption + " for Local", "refresh " + ProfileOption + " for Copilot",
        "refresh " + ProfileOption + " for Claude", "refresh " + ProfileOption + " for Codex",
        "review settings.providers.suggestion", "cancel settings.providers.suggestion", "sign in settings.providers.default-service",
        "set " + ServiceOption + " to Unset", "set " + ServiceOption + " to Local",
        "set " + ServiceOption + " to Ollama", "set " + ServiceOption + " to Copilot", "set " + ServiceOption + " to Claude", "set " + ServiceOption + " to Codex"];

    public static ProviderProfileCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ',', '\t'); }
        if (!text.StartsWith("list app provider", StringComparison.OrdinalIgnoreCase)
            && (!text.Contains("settings.providers.", StringComparison.OrdinalIgnoreCase)
                || text.Contains(ProviderModeCommand.OptionId, StringComparison.OrdinalIgnoreCase))) { return null; }
        if (Encoding.UTF8.GetByteCount(input) > SessionCommand.MaximumInputBytes || input.Any(char.IsControl))
        { return new(AppearanceCommandOperation.Clarify, Error: "App provider input exceeds 1024 UTF-8 bytes or contains controls. " + Syntax); }
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 3 && (words[0].Equals("confirm", StringComparison.OrdinalIgnoreCase) || words[0].Equals("cancel", StringComparison.OrdinalIgnoreCase))
            && words[1].Equals(ProfileOption, StringComparison.OrdinalIgnoreCase)
            && Guid.TryParseExact(words[2], "D", out var confirmation) && confirmation != Guid.Empty
            && string.Equals(words[2], confirmation.ToString("D"), StringComparison.Ordinal))
        { return new(AppearanceCommandOperation.Set, Confirmation: confirmation, Cancel: words[0].Equals("cancel", StringComparison.OrdinalIgnoreCase)); }
        foreach (var field in Enum.GetValues<ProviderProfileField>())
        {
            var option = "settings.providers." + field.ToString().ToLowerInvariant();
            if (text.Equals("get " + option, StringComparison.OrdinalIgnoreCase) || text.Equals("status " + option, StringComparison.OrdinalIgnoreCase))
            { return new(AppearanceCommandOperation.Get, Field: field); }
            var fieldPrefix = "set " + option + " to ";
            if (!text.StartsWith(fieldPrefix, StringComparison.OrdinalIgnoreCase)) { continue; }
            var parts = text[fieldPrefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 5 && string.Equals(parts[1], "for", StringComparison.Ordinal)
                && string.Equals(parts[3], "at", StringComparison.Ordinal) && ExactRevision(parts[4]) is { } revision)
            {
                try
                {
                    ProviderProfileRules.ValidateId(parts[2]);
                    return new(AppearanceCommandOperation.Set, Account: parts[2], CatalogueRevision: revision, Field: field, FieldValue: new(parts[0]));
                }
                catch (InvalidDataException) { }
            }
            return new(AppearanceCommandOperation.Clarify, Error: Syntax);
        }
        if (text.Equals("list app provider settings", StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.List); }
        if (text.Equals("list settings.providers.models", StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.Get); }
        foreach (var service in Enum.GetValues<ProviderService>().Where(service => service != ProviderService.Unset))
        {
            if (text.Equals("list settings.providers.models for " + service, StringComparison.OrdinalIgnoreCase))
            { return new(AppearanceCommandOperation.Get, Service: service); }
            if (text.Equals("refresh " + ProfileOption + " for " + service, StringComparison.OrdinalIgnoreCase))
            { return new(AppearanceCommandOperation.Get, Service: service, Refresh: true); }
        }
        if (text.Equals("refresh " + ProfileOption, StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Get, Refresh: true); }
        if (text.Equals("review settings.providers.suggestion", StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Get, ReviewSuggestion: true); }
        if (text.Equals("cancel settings.providers.suggestion", StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Get, DiscardSuggestion: true); }
        if (text.Equals("get " + ProfileOption, StringComparison.OrdinalIgnoreCase)
            || text.Equals("status " + ProfileOption, StringComparison.OrdinalIgnoreCase)
            || text.Equals("get " + ServiceOption, StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Get); }
        if (text.Equals("sign in settings.providers.default-service", StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Get, SignIn: true); }
        if (text.Equals("reset " + ServiceOption, StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.Reset); }
        if (text.Equals("reset " + ProfileOption, StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Reset, TupleOnly: true); }
        var prefix = "set " + ServiceOption + " to ";
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            if (text[prefix.Length..].Equals("Ollama", StringComparison.OrdinalIgnoreCase))
            { return new(AppearanceCommandOperation.Set, ProviderService.Local); }
            foreach (var service in Enum.GetValues<ProviderService>())
            {
                if (text[prefix.Length..].Equals(service.ToString(), StringComparison.OrdinalIgnoreCase))
                { return new(AppearanceCommandOperation.Set, service); }
            }
        }
        prefix = "set " + ProfileOption + " to ";
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var parts = text[prefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 7 && string.Equals(parts[3], "for", StringComparison.Ordinal) && string.Equals(parts[5], "at", StringComparison.Ordinal)
                && ExactRevision(parts[6]) is { } revision)
            {
                try
                {
                    foreach (var id in new[] { parts[0], parts[1], parts[2], parts[4] }) { ProviderProfileRules.ValidateId(id); }
                    return new(AppearanceCommandOperation.Set, Model: parts[0], Reasoning: parts[1], Context: parts[2],
                        Account: parts[4], CatalogueRevision: revision);
                }
                catch (InvalidDataException) { }
            }
        }
        return new(AppearanceCommandOperation.Clarify, Error: Syntax);
    }

    private static long? ExactRevision(string value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var revision)
        && revision > 0 && string.Equals(value, revision.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) ? revision : null;
}
