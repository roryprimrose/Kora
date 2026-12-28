using Kora.Core.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.Configuration;

public sealed record ProviderCatalogueAdmission(bool PrivateHostAvailable, ModelExecutionSettings? Execution)
{
    public bool Allows(ProviderService service) => PrivateHostAvailable && ExecutionEnabled(service);

    internal bool ExecutionEnabled(ProviderService service) => ProviderProfileRules.ActiveServices.Contains(service)
        && Execution is { } current
        && (service == ProviderService.Local ? current.LocalModelsEnabled : current.HostedModelsEnabled);
}
