using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kora.Core.Providers;

/// <summary>
/// Device-local display preference: an ordered list of exact model IDs for each service. Pins are not bound to an
/// account and confer no selection, resolution or authority; a pinned ID missing from a catalogue is shown as unavailable.
/// </summary>
public sealed class PinnedModels
{
    public const int MaximumPerService = 16;
    public const int MaximumUtf8Bytes = 16384;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };
    private readonly IReadOnlyDictionary<ProviderService, IReadOnlyList<ProviderChoiceId>> pins;

    private PinnedModels(IReadOnlyDictionary<ProviderService, IReadOnlyList<ProviderChoiceId>> pins) => this.pins = pins;

    public static PinnedModels Empty { get; } = new(new Dictionary<ProviderService, IReadOnlyList<ProviderChoiceId>>());

    /// <summary>Pinned IDs for one service in the order they were pinned.</summary>
    public IReadOnlyList<ProviderChoiceId> For(ProviderService service) => pins.GetValueOrDefault(service) ?? [];

    public bool Contains(ProviderService service, ProviderChoiceId model) => For(service).Contains(model);

    /// <summary>Appends one pin; the caller checks <see cref="Contains"/> and the per-service bound first.</summary>
    public PinnedModels Pin(ProviderService service, ProviderChoiceId model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (Contains(service, model) || For(service).Count >= MaximumPerService)
        { throw new InvalidOperationException("The model is already pinned or the service's pinned list is full."); }
        return With(service, [.. For(service), model]);
    }

    public PinnedModels Unpin(ProviderService service, ProviderChoiceId model) =>
        With(service, [.. For(service).Where(item => item != model)]);

    public string Serialize() => JsonSerializer.Serialize(new Format(1, [.. pins.OrderBy(item => item.Key)
        .Select(item => new ServiceFormat(item.Key, [.. item.Value.Select(id => id.Value)]))]), JsonOptions);

    public static PinnedModels Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            if (Encoding.UTF8.GetByteCount(text) > MaximumUtf8Bytes) { throw new InvalidDataException("Pinned models exceed the byte limit."); }
            var value = JsonSerializer.Deserialize<Format>(text, JsonOptions);
            if (value is null || value.Schema != 1 || value.Services is null || value.Services.Any(item => item is null || item.Models is null))
            { throw new InvalidDataException("Unknown pinned model format."); }
            var parsed = new Dictionary<ProviderService, IReadOnlyList<ProviderChoiceId>>();
            foreach (var entry in value.Services)
            {
                var models = entry.Models.Select(id => new ProviderChoiceId(id)).ToArray();
                if (!IsService(entry.Service) || models.Length is 0 or > MaximumPerService || models.Distinct().Count() != models.Length
                    || !parsed.TryAdd(entry.Service, Array.AsReadOnly(models)))
                { throw new InvalidDataException("Invalid pinned models."); }
            }
            var pinned = new PinnedModels(parsed);
            if (!string.Equals(pinned.Serialize(), text, StringComparison.Ordinal))
            { throw new InvalidDataException("Pinned models are not canonical schema-1 data."); }
            return pinned;
        }
        catch (JsonException exception) { throw new InvalidDataException("Malformed pinned models.", exception); }
    }

    private PinnedModels With(ProviderService service, ProviderChoiceId[] models)
    {
        if (!IsService(service)) { throw new ArgumentOutOfRangeException(nameof(service)); }
        var next = pins.Where(item => item.Key != service).ToDictionary(item => item.Key, item => item.Value);
        if (models.Length != 0) { next[service] = Array.AsReadOnly(models); }
        return new(next);
    }

    private static bool IsService(ProviderService service) =>
        service is ProviderService.Local or ProviderService.Copilot or ProviderService.Claude or ProviderService.Codex;

    private sealed record Format([property: JsonRequired] int Schema, [property: JsonRequired] ServiceFormat[] Services);

    private sealed record ServiceFormat([property: JsonRequired] ProviderService Service, [property: JsonRequired] string[] Models);
}
