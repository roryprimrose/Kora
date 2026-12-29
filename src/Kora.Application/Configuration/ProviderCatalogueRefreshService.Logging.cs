using Microsoft.Extensions.Logging;

namespace Kora.Application.Configuration;

public sealed partial class ProviderCatalogueRefreshService
{
    [LoggerMessage(1, LogLevel.Error, "Model catalogue refresh failed for {Service}; failure kind {FailureKind}.")]
    private static partial void RefreshFailed(ILogger logger, string failureKind, Kora.Core.Providers.ProviderService service);

    [LoggerMessage(2, LogLevel.Warning, "Model discovery dates unavailable for {Service}; failure kind {FailureKind}.")]
    private static partial void DiscoveryUnavailable(ILogger logger, string failureKind, Kora.Core.Providers.ProviderService service);
}
