using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>Only the last successful list per service is remembered. A returning model is a new discovery.</summary>
internal sealed class LocalModelDiscovery(IPreferenceStore store)
{
    private static readonly JsonSerializerOptions Options = new() { AllowDuplicateProperties = false };

    internal Dictionary<ProviderCatalogueModel, DateTimeOffset> Observe(ProviderCapabilityCatalogue catalogue,
        DateTimeOffset checkedAt, Func<bool> admitted)
    {
        var file = catalogue.Service == ProviderService.Local ? "ollama-first-seen.v1.json" : "copilot-first-seen.v1.json";
        var previous = Read(file);
        var current = new Dictionary<string, long>(StringComparer.Ordinal);
        var dates = new Dictionary<ProviderCatalogueModel, DateTimeOffset>();
        foreach (var model in catalogue.Models)
        {
            // Exact provider IDs cannot contain newlines. Do not save account IDs, model names or labels.
            var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
                catalogue.Service + "\n" + catalogue.Account!.Value + "\n" + model.Id.Value)));
            var ticks = previous.GetValueOrDefault(key, checkedAt.UtcTicks);
            current.Add(key, ticks);
            dates.Add(model, new(ticks, TimeSpan.Zero));
        }
        if ((current.Count != previous.Count || !current.Keys.All(previous.ContainsKey)) && admitted())
        { store.WriteText(file, JsonSerializer.Serialize(current, Options)); }
        return dates;
    }

    private Dictionary<string, long> Read(string file)
    {
        if (store.ReadText(file, 8192) is not { } text) { return new(StringComparer.Ordinal); }
        try
        {
            var saved = JsonSerializer.Deserialize<Dictionary<string, long>>(text, Options);
            if (saved is null || saved.Count > 64 || saved.Any(item => item.Key.Length != 64
                || !item.Key.All(char.IsAsciiHexDigitLower) || item.Value <= 0 || item.Value > DateTimeOffset.MaxValue.UtcTicks))
            { throw new InvalidDataException("Invalid model discovery metadata."); }
            return saved;
        }
        catch (JsonException exception) { throw new InvalidDataException("Malformed model discovery metadata.", exception); }
    }
}
