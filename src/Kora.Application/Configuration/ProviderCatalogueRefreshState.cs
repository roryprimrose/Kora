using Kora.Core.Providers;

namespace Kora.Application.Configuration;

public sealed record ProviderCatalogueRefreshState(long Generation, ProviderCatalogueObservation Observation,
    IReadOnlyList<ProviderCatalogueServiceState> Services)
{
    public ProviderCatalogueServiceState For(ProviderService service) => Services.Single(item => item.Service == service);
}
