using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Core.Automations;
using Kora.Core.Providers;
using Kora.Windows.Storage;

using Microsoft.Extensions.DependencyInjection;

namespace Kora;

internal static class AutomationSchedulingComposition
{
    internal static IServiceCollection AddAutomationScheduling(this IServiceCollection services)
    {
        services.AddAutomationDispatch();
        services.AddSingleton<IAutomationStore>(provider => provider.GetRequiredService<WindowsSqliteHostInteractionStore>());
        services.AddSingleton<IAutomationAdmission, DesktopAutomationAdmission>();
        services.AddSingleton<Func<ProviderService, ProviderCapabilityCatalogue>>(provider =>
        {
            var catalogue = provider.GetRequiredService<ProviderCatalogueRefreshService>();
            return service => catalogue.Get().Observation.For(service);
        });
        services.AddSingleton<AutomationLedger>();
        services.AddSingleton<AutomationScheduler>();
        services.AddSingleton<IAutomationService>(provider => provider.GetRequiredService<AutomationScheduler>());
        services.AddSingleton(provider => AutomationConversationService.ResolveFrom(
            provider.GetRequiredService<SessionProviderProfileConfigurationService>(),
            provider.GetRequiredService<ProviderProfileConfigurationService>(), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<AutomationConversationService>();
        return services;
    }
}
