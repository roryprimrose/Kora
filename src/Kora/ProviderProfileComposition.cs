using Kora.Application.Configuration;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Windows.Credentials;
using Kora.Windows.Dependencies;
using Kora.Windows.Storage;
using Kora.Application.Dependencies;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kora;

internal static class ProviderProfileComposition
{
    internal static void Configure(IServiceCollection services)
    {
        services.TryAddSingleton<IProviderProfilePreferences>(provider =>
            new LocalProviderProfilePreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton(provider => new ProviderProfileConfigurationService(provider.GetRequiredService<IProviderProfilePreferences>(),
            provider.GetRequiredService<IProviderCapabilityCatalogue>(), provider.GetRequiredService<Kora.Application.Voice.AudioControlAdmission>(),
            provider.GetRequiredService<Kora.Core.Auditing.ISecurityAuditLog>(), provider.GetRequiredService<TimeProvider>(),
            (previous, catalogue) => provider.GetRequiredService<WindowsOllamaModelSource>().UpgradeLegacyThinking(previous, catalogue)));
        services.AddSingleton<SessionProviderProfileConfigurationService>();
        services.AddSingleton<ISessionProviderProfileStore>(provider => provider.GetRequiredService<WindowsSqliteHostInteractionStore>());
        services.AddSingleton<IProviderCredentialStore, WindowsCredentialManagerStore>();
        services.AddSingleton<IWindowsOllamaRuntimeObservation, WindowsOllamaRuntimeObservation>();
        services.AddSingleton<WindowsOllamaModelSource>();
        services.AddSingleton<IWindowsOllamaModelSource>(provider => provider.GetRequiredService<WindowsOllamaModelSource>());
        services.AddSingleton<Kora.Core.KnowledgeSources.ILocalMarkdownEmbeddings, WindowsMarkdownEmbeddings>();
        services.AddSingleton<WindowsOllamaRuntimeResolver>();
        services.AddSingleton<CopilotRuntimeLocator>();
        services.AddSingleton<ICopilotDeploymentApprovalSource>(provider => provider.GetRequiredService<CopilotRuntimeLocator>());
        services.AddSingleton(provider => new CopilotAccountBroker(provider.GetRequiredService<ICopilotDeploymentApprovalSource>(),
            provider.GetRequiredService<IProviderCredentialStore>(), GitHubAppRegistration.ClientId,
            provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<Kora.Core.Auditing.ISecurityAuditLog>(),
            provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<CopilotAccountBroker>>()));
        services.AddSingleton<ICopilotExecutionAccountSource>(provider => provider.GetRequiredService<CopilotAccountBroker>());
        services.AddSingleton<ICopilotSignedInCatalogueSource>(provider => provider.GetRequiredService<CopilotAccountBroker>());
        services.AddSingleton<Kora.Core.Dependencies.ICopilotConversationToolAdmission, SignedInCopilotConversationToolAdmission>();
        services.AddSingleton<CopilotSdkTurnRuntime>();
        services.AddSingleton<Kora.Application.Dependencies.HostedTransmissionReviewService>();
        services.AddSingleton<ClaudeAccountBroker>();
        services.AddSingleton<ClaudeMessagesRuntime>();
        services.AddSingleton<ClaudeModelProviderFactory>();
        services.AddSingleton<HostedModelProviderFactory>();
        services.AddSingleton<CopilotProviderCatalogue>();
        services.AddSingleton<HostedProviderCatalogue>();
        services.AddSingleton(provider => new ProviderCatalogueRefreshService(provider.GetRequiredService<HostedProviderCatalogue>(),
            provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ProviderCatalogueRefreshService>>())
        { Discovery = new(provider.GetRequiredService<IPreferenceStore>()) });
        services.AddSingleton<IProviderCapabilityCatalogue>(provider => provider.GetRequiredService<ProviderCatalogueRefreshService>());
        services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(provider => provider.GetRequiredService<ProviderCatalogueRefreshService>());
        services.AddSingleton<CopilotModelProviderFactory>();
        services.AddSingleton<OllamaModelProviderFactory>();
        services.AddSingleton<ILocalProviderInstallationObservation, WindowsOllamaInstallationObservation>();
        services.AddSingleton<IPinnedModelPreferences>(provider =>
            new LocalPinnedModelPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<PinnedModelService>();
    }
}
