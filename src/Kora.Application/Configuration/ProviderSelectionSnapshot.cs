using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>One immutable observation of app preferences and catalogues; read-only, never selection or execution authority.</summary>
public sealed record ProviderSelectionSnapshot(ProviderProfilePreferences App, ProviderCatalogueObservation Observation, DateTimeOffset ObservedAt)
{
    public ProviderSelectionAvailability Explain(ProviderService service) =>
        ProviderProfileRules.Explain(service, App.For(service), Observation, ObservedAt);

    public ProviderCatalogueModel? DefaultModel(ProviderService service) =>
        Explain(service) == ProviderSelectionAvailability.Available
            ? ProviderProfileRules.Resolve(App.For(service), Observation.For(service), ObservedAt) : null;

    /// <summary>Current listable models, or none when the service cannot currently list them.</summary>
    public IReadOnlyList<ProviderCatalogueModel> Models(ProviderService service) =>
        ProviderProfileRules.Explain(service, null, Observation, ObservedAt) == ProviderSelectionAvailability.NoSavedChoice
            ? Observation.For(service).Models : [];
}
