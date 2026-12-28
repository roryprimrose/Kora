using System.ComponentModel;
using Kora.Application.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Platform;
using Kora.Core.Configuration;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Windows.Dependencies;
using Microsoft.Extensions.DependencyInjection;

namespace Kora;

public sealed partial class App
{
    private ProviderCatalogueRefreshService? modelCatalogue;
    private MainViewModel? catalogueHost;
    private IWindowsPrivacyObservationService? cataloguePrivacy;
    private CopilotAccountBroker? catalogueCopilot;
    private ClaudeAccountBroker? catalogueClaude;
    private WindowsOllamaModelSource? catalogueLocal;

    private void StartProviderCatalogue(MainViewModel host)
    {
        modelCatalogue = Services.GetRequiredService<ProviderCatalogueRefreshService>();
        catalogueHost = host;
        cataloguePrivacy = Services.GetRequiredService<IWindowsPrivacyObservationService>();
        catalogueCopilot = Services.GetRequiredService<CopilotAccountBroker>();
        catalogueClaude = Services.GetRequiredService<ClaudeAccountBroker>();
        catalogueLocal = Services.GetRequiredService<WindowsOllamaModelSource>();
        var access = Services.GetRequiredService<ISessionWorkspaceAccess>();
        ModelExecutionSettings? ReadExecution()
        {
            if (!host.CanObserveChatModelExecution) { return null; }
            var current = new ModelExecutionSettings(host.LocalModelsEnabled, host.HostedModelsEnabled);
            return host.CanObserveChatModelExecution ? current : null;
        }
        ProviderCapabilityCatalogue? ReadSource(ProviderService service) => service switch
        {
            ProviderService.Copilot => catalogueCopilot.ReadCurrent(),
            ProviderService.Claude => catalogueClaude.ReadCurrent(),
            ProviderService.Local => catalogueLocal.ReadCurrent()?.Catalogue,
            _ => null,
        };
        modelCatalogue.BindAdmission(() => new(access.CanInspect, ReadExecution()), current => current.Service switch
            {
                ProviderService.Copilot or ProviderService.Claude => ReadSource(current.Service) is { } live && live.Account == current.Account,
                ProviderService.Local => ReadSource(current.Service) is { } live
                    ? ReferenceEquals(live, current) : current.Status != ProviderCatalogueStatus.Current,
                _ => true,
            }, ReadSource);
        host.BindProviderCatalogueLifecycle(modelCatalogue);
        host.PropertyChanged += OnCatalogueHostChanged;
        host.PrivacyClosureRequested += OnCatalogueAdmissionChanged;
        OwnershipBridge.AdmissionChanged += OnCatalogueAdmissionChanged;
        cataloguePrivacy.Changed += OnCataloguePrivacyChanged;
        catalogueCopilot.StatusChanged += OnCatalogueCopilotChanged;
        catalogueClaude.StatusChanged += OnCatalogueClaudeChanged;
        catalogueLocal.Changed += OnCatalogueLocalChanged;
        // StartAsync owns scheduling only; it never waits for model discovery.
        modelCatalogue.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    private void OnCatalogueHostChanged(object? sender, PropertyChangedEventArgs args)
    {
        modelCatalogue?.RevalidateAdmission();
    }

    private void OnCatalogueAdmissionChanged(object? sender, EventArgs args) => modelCatalogue?.RevalidateAdmission();
    private void OnCataloguePrivacyChanged(object? sender, WindowsPrivacyChangedEventArgs args) => modelCatalogue?.RevalidateAdmission();
    private void OnCatalogueCopilotChanged(object? sender, EventArgs args) =>
        RevalidateCatalogueAccount(ProviderService.Copilot, catalogueCopilot?.ReadCurrent());
    private void OnCatalogueClaudeChanged(object? sender, EventArgs args) =>
        RevalidateCatalogueAccount(ProviderService.Claude, catalogueClaude?.ReadCurrent());
    private void OnCatalogueLocalChanged(object? sender, EventArgs args)
    {
        if (modelCatalogue is not { } refresh) { return; }
        var state = refresh.Get().For(ProviderService.Local);
        if (ReferenceEquals(state.LastSuccessful, catalogueLocal?.ReadCurrent()?.Catalogue)) { return; }
        if (state.Phase == ProviderCatalogueRefreshPhase.Refreshing) { refresh.RecheckAfterCurrent(ProviderService.Local); }
        else { refresh.Invalidate(ProviderService.Local); }
    }

    private void RevalidateCatalogueAccount(ProviderService service, ProviderCapabilityCatalogue? live)
    {
        if (modelCatalogue is not { } refresh) { return; }
        RevalidateCatalogueAccount(refresh, service, live);
    }

    internal static void RevalidateCatalogueAccount(ProviderCatalogueRefreshService refresh, ProviderService service,
        ProviderCapabilityCatalogue? live)
    {
        var state = refresh.Get();
        var cached = state.For(service).LastSuccessful;
        if (cached?.Account == live?.Account
            || cached is null && live is not null && state.For(service).Phase == ProviderCatalogueRefreshPhase.Refreshing)
        { return; }
        refresh.Invalidate(service);
    }

    private void UnbindProviderCatalogue()
    {
        if (catalogueHost is not null)
        {
            catalogueHost.UnbindProviderCatalogueLifecycle();
            catalogueHost.PropertyChanged -= OnCatalogueHostChanged;
            catalogueHost.PrivacyClosureRequested -= OnCatalogueAdmissionChanged;
        }
        OwnershipBridge.AdmissionChanged -= OnCatalogueAdmissionChanged;
        if (cataloguePrivacy is not null) { cataloguePrivacy.Changed -= OnCataloguePrivacyChanged; }
        if (catalogueCopilot is not null) { catalogueCopilot.StatusChanged -= OnCatalogueCopilotChanged; }
        if (catalogueClaude is not null) { catalogueClaude.StatusChanged -= OnCatalogueClaudeChanged; }
        if (catalogueLocal is not null) { catalogueLocal.Changed -= OnCatalogueLocalChanged; }
        catalogueHost = null;
    }
}
