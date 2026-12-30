namespace Kora.Core.Providers;

public sealed class ProviderCatalogueObservation
{
    private readonly IReadOnlyDictionary<ProviderCatalogueModel, DateTimeOffset>? firstSeen;

    public ProviderCatalogueObservation(LocalProviderInstallation installation, IReadOnlyList<ProviderCapabilityCatalogue> catalogues,
        IReadOnlyDictionary<ProviderCatalogueModel, DateTimeOffset>? firstSeen = null)
    {
        if (!Enum.IsDefined(installation) || catalogues.Count != 4
            || catalogues.Select(item => item.Service).Distinct().Count() != 4)
        { throw new InvalidDataException("Provider observation must describe each service exactly once."); }
        Installation = installation;
        Catalogues = Array.AsReadOnly(catalogues.ToArray());
        if (firstSeen is { Count: > 0 })
        {
            this.firstSeen = Catalogues.SelectMany(item => item.Models).Where(firstSeen.ContainsKey)
                .ToDictionary(model => model, model => firstSeen[model]);
        }
    }

    public LocalProviderInstallation Installation { get; }
    public IReadOnlyList<ProviderCapabilityCatalogue> Catalogues { get; }
    public ProviderCapabilityCatalogue For(ProviderService service) => Catalogues.Single(item => item.Service == service);

    /// <summary>Local discovery time for this exact visible model, never release or selection evidence.</summary>
    public DateTimeOffset FirstSeen(ProviderCatalogueModel model) => firstSeen?.GetValueOrDefault(model) ?? DateTimeOffset.MinValue;
}
