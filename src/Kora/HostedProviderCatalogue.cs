using Kora.Core.Providers;
using Kora.Windows.Dependencies;

namespace Kora;

internal sealed class HostedProviderCatalogue(CopilotProviderCatalogue existing, ClaudeAccountBroker claude)
    : IProviderCapabilityCatalogue, IProviderCapabilityRefresh
{
    public async Task<ProviderCatalogueObservation> RefreshAsync(ProviderService service, Func<bool> admitted, CancellationToken token)
    {
        if (!Enum.IsDefined(service)) { throw new ArgumentOutOfRangeException(nameof(service)); }
        if (!admitted()) { throw new InvalidOperationException("Provider refresh requires current private host admission."); }
        if (service == ProviderService.Claude)
        {
            await claude.RefreshCatalogueFromOwnedHostAsync(admitted, token).ConfigureAwait(false);
            var current = await claude.ObserveAsync(token).ConfigureAwait(false);
            var now = current.ObservedAt;
            return new(LocalProviderInstallation.Unknown, new[] { ProviderService.Local, ProviderService.Copilot, ProviderService.Claude, ProviderService.Codex }
                .Select(item => item == service ? current : new ProviderCapabilityCatalogue(item, ProviderCatalogueStatus.Unavailable,
                    null, new(1), now, now.AddMinutes(1), [])).ToArray());
        }
        return await existing.RefreshAsync(service, admitted, token).ConfigureAwait(false);
    }

    public async Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken cancellationToken)
    {
        var baseline = await existing.ObserveAsync(cancellationToken).ConfigureAwait(false);
        var snapshot = await claude.ObserveAsync(cancellationToken).ConfigureAwait(false);
        return new(baseline.Installation, baseline.Catalogues.Select(item =>
            item.Service == ProviderService.Claude ? snapshot : item).ToArray());
    }
}
