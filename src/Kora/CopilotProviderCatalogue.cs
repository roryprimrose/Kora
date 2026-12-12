using Kora.Core.Providers;
using Kora.Windows.Dependencies;

namespace Kora;

internal sealed class CopilotProviderCatalogue(WindowsOllamaRuntimeResolver local, CopilotAccountBroker copilot, TimeProvider time)
    : IProviderCapabilityCatalogue, IProviderCapabilityRefresh
{
    public async Task<ProviderCatalogueObservation> RefreshAsync(ProviderService service, Func<bool> admitted, CancellationToken token)
    {
        if (!Enum.IsDefined(service)) { throw new ArgumentOutOfRangeException(nameof(service)); }
        token.ThrowIfCancellationRequested();
        if (!admitted()) { throw new InvalidOperationException("Provider refresh requires current private host admission."); }
        if (service == ProviderService.Local) { return await local.ObserveAsync(token).ConfigureAwait(false); }
        if (service == ProviderService.Copilot) { await copilot.RefreshCatalogueFromOwnedHostAsync(admitted, token).ConfigureAwait(false); }
        var now = time.GetUtcNow();
        var current = service == ProviderService.Copilot ? await copilot.ObserveAsync(token).ConfigureAwait(false)
            : new ProviderCapabilityCatalogue(service, ProviderCatalogueStatus.Unavailable, null, new(1), now, now.AddMinutes(1), []);
        return new(LocalProviderInstallation.Unknown, new[] { ProviderService.Local, ProviderService.Copilot, ProviderService.Claude, ProviderService.Codex }
            .Select(item => item == service ? current : new ProviderCapabilityCatalogue(item, ProviderCatalogueStatus.Unavailable,
                null, new(1), now, now.AddMinutes(1), [])).ToArray());
    }

    public async Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken cancellationToken)
    {
        var baseline = await local.ObserveAsync(cancellationToken).ConfigureAwait(false);
        var hosted = await copilot.ObserveAsync(cancellationToken).ConfigureAwait(false);
        return new(baseline.Installation, baseline.Catalogues.Select(item =>
            item.Service == ProviderService.Copilot ? hosted : item).ToArray());
    }
}
