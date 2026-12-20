using Kora.Core.Providers;

namespace Kora.Application.Configuration;

public sealed record ProviderCatalogueServiceState(ProviderService Service, ProviderCatalogueRefreshPhase Phase,
    ProviderCapabilityCatalogue? LastSuccessful, string? Failure)
{
    public DateTimeOffset? CheckedAt { get; init; }
}
