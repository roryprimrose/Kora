using Kora.Application.Dependencies;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Windows.Dependencies;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed class OllamaModelProviderFactory(
    WindowsOllamaRuntimeResolver resolver, TimeProvider time, ILoggerFactory logging,
    Func<WindowsOllamaToolEndpointBinding, IModelToolTransport>? createTransport = null,
    Kora.Core.Artifacts.IArtifactUsePolicy? usePolicy = null) : IModelProviderRegistrationSource
{
    public async Task<ModelProviderRegistration?> ResolveAsync(ModelProviderSelection selection, ProviderProfileTuple profile,
        CancellationToken cancellationToken)
    {
        var receipt = await resolver.ResolveAsync(selection, profile, cancellationToken).ConfigureAwait(false);
        if (receipt is null || !receipt.IsCurrent(time.GetUtcNow())) { return null; }
        return new(selection,
            ModelQualificationGate.LocalCandidateSelection | ModelQualificationGate.IntegratedHost,
            receipt.Catalogue.ValidUntil, new OllamaModelTurnAdapter(resolver, receipt, time, logging, createTransport, usePolicy),
            () => receipt.IsCurrent(time.GetUtcNow()));
    }
}
