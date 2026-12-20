using Kora.Core.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.Configuration;

public sealed record ProviderCatalogueAdmission(bool PrivateHostAvailable, ModelExecutionSettings? Execution)
{
    public bool Allows(ProviderService service) => ProviderProfileRules.ActiveServices.Contains(service)
        && PrivateHostAvailable && Execution is { } current
        && (service == ProviderService.Local ? current.LocalModelsEnabled : current.HostedModelsEnabled);
}
