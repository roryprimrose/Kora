using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Core.Providers;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<Task> pauseProviderCatalogue = static () => Task.CompletedTask;
    private Action resumeProviderCatalogue = static () => { };
    private ProviderCatalogueRefreshService? providerCatalogueRefresh;
    private bool? observedCataloguePreparation;
    private int observedCatalogueDisplay;

    public long ProviderCatalogueGeneration => providerCatalogueRefresh?.Get().Generation ?? 0;
    public bool IsProviderCataloguePreparationAvailable => providerCatalogueRefresh?.IsPreparationAvailable != false;
    internal ProviderCatalogueRefreshState? ModelCatalogueState => providerCatalogueRefresh?.Get();

    internal void RequestMissingModels(ProviderService service)
    {
        if (!CanChangeProviderProfile || !CanRevealPrivatePresentation || !CanObserveChatModelExecution) { return; }
        if (service switch
        {
            ProviderService.Local => LocalModelsEnabled,
            ProviderService.Copilot => HostedModelsEnabled && IsCopilotSignedIn,
            ProviderService.Claude => HostedModelsEnabled && IsClaudeSignedIn,
            _ => false,
        })
        { providerCatalogueRefresh?.RequestMissing(service); }
    }

    public void BindProviderCatalogueLifecycle(ProviderCatalogueRefreshService refresh)
    {
        ArgumentNullException.ThrowIfNull(refresh);
        if (providerCatalogueRefresh is not null) { throw new InvalidOperationException("Model catalogue lifetime is already bound."); }
        providerCatalogueRefresh = refresh;
        pauseProviderCatalogue = refresh.PauseAndJoinAsync;
        resumeProviderCatalogue = refresh.Resume;
        refresh.Changed += OnProviderCatalogueChanged;
    }

    private void OnProviderCatalogueChanged(object? sender, EventArgs args)
    {
        Exception? failure = null;
        if (!disposed && providerCatalogueRefresh?.IsPreparationAvailable == true
            && providerCatalogueRefresh.Get().Observation.Catalogues.Any(item => item.Status == Kora.Core.Providers.ProviderCatalogueStatus.Current)
            && Interlocked.CompareExchange(ref observedCatalogueDisplay, 1, 0) == 0)
        {
            try
            {
                if (providerProfileConfiguration?.ObserveCachedDisplay() != true) { Interlocked.Exchange(ref observedCatalogueDisplay, 0); }
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                failure = exception;
                Interlocked.Exchange(ref observedCatalogueDisplay, 0);
            }
        }
        uiDispatcher.Post(() =>
        {
            if (disposed) { return; }
            if (failure is not null)
            {
                ApplicationLog.Error(logger, failure, "Reading saved model choices for cached display");
                ReportHostInteractionFailure("Saved model choices couldn't be read.",
                    "Check your saved choices in Settings > Models before choosing a model.");
            }
            OnPropertyChanged(nameof(ProviderCatalogueGeneration));
            var available = IsProviderCataloguePreparationAvailable;
            if (observedCataloguePreparation != available)
            {
                observedCataloguePreparation = available;
                OnPropertyChanged(nameof(IsProviderCataloguePreparationAvailable));
            }
            OnPropertyChanged(nameof(ProviderProfileModels));
            OnPropertyChanged(nameof(SelectedProviderProfileModel));
            OnPropertyChanged(nameof(ProviderModelGroups));
            OnPropertyChanged(nameof(ProviderSelectedServiceStatus));
            OnPropertyChanged(nameof(ProviderSelectedServiceStatusFeedback));
            OnPropertyChanged(nameof(ProviderDefaultPolicyStatus));
        });
    }

    internal void UnbindProviderCatalogueLifecycle()
    {
        if (providerCatalogueRefresh is not null) { providerCatalogueRefresh.Changed -= OnProviderCatalogueChanged; }
        providerCatalogueRefresh = null;
    }
}
