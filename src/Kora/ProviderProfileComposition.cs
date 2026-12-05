using Kora.Application.Configuration;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Windows.Credentials;
using Kora.Windows.Dependencies;
using Kora.Windows.Storage;
using Kora.Definitions.Qualifications;
using Kora.Application.Dependencies;

using Microsoft.Extensions.DependencyInjection;

namespace Kora;

internal static class ProviderProfileComposition
{
    internal static void Configure(IServiceCollection services)
    {
        services.AddSingleton<ProviderProfileConfigurationService>();
        services.AddSingleton<SessionProviderProfileConfigurationService>();
        services.AddSingleton<ISessionProviderProfileStore>(provider => provider.GetRequiredService<WindowsSqliteHostInteractionStore>());
        services.AddSingleton<ILocalModelQualificationAuthority, BundledLocalModelQualificationAuthority>();
        services.AddSingleton<WindowsOllamaAdmissionObservation>();
        services.AddSingleton<IWindowsOllamaAdmissionObservation>(provider => provider.GetRequiredService<WindowsOllamaAdmissionObservation>());
        services.AddSingleton<IWindowsOllamaEvaluationObservation>(provider => provider.GetRequiredService<WindowsOllamaAdmissionObservation>());
        services.AddSingleton<WindowsOllamaEvaluationSource>();
        services.AddSingleton<WindowsOllamaAdmissionBroker>();
        services.AddSingleton<DevelopmentPreviewAdmission>(provider => new(DevelopmentPreviewBuild.Enabled,
            provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<Kora.Core.Auditing.ISecurityAuditLog>()));
        services.AddSingleton<DevelopmentOllamaAdmissionSource>();
        services.AddSingleton<IProviderCredentialStore, WindowsCredentialManagerStore>();
        services.AddSingleton<ILocalModelAdmissionBroker>(provider => provider.GetRequiredService<WindowsOllamaAdmissionBroker>());
        services.AddSingleton<LocalModelAdmissionPreferences>();
        services.AddSingleton<OllamaAdmissionWorkflow>();
        services.AddSingleton<IWindowsOllamaQualificationSource>(provider => new LocalAdmissionSource(
            provider.GetRequiredService<WindowsOllamaEvaluationSource>(), DevelopmentPreviewBuild.Enabled
                ? provider.GetRequiredService<DevelopmentOllamaAdmissionSource>()
                : provider.GetRequiredService<WindowsOllamaAdmissionBroker>()));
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
        services.AddSingleton<IProviderCapabilityCatalogue, HostedProviderCatalogue>();
        services.AddSingleton<CopilotModelProviderFactory>();
        services.AddSingleton<OllamaModelProviderFactory>();
        services.AddSingleton<ILocalProviderInstallationObservation, WindowsOllamaInstallationObservation>();
        services.AddSingleton<IProviderProfilePreferences>(provider =>
            new LocalProviderProfilePreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<IPinnedModelPreferences>(provider =>
            new LocalPinnedModelPreferences(provider.GetRequiredService<IPreferenceStore>()));
        services.AddSingleton<PinnedModelService>();
    }

    private sealed class LocalAdmissionSource(WindowsOllamaEvaluationSource evaluation,
        IWindowsOllamaQualificationSource fallback) : IWindowsOllamaQualificationSource
    {
        public Task<WindowsOllamaQualification?> ReadAsync(CancellationToken cancellationToken) =>
            evaluation.HasAdmission ? evaluation.ReadAsync(cancellationToken) : fallback.ReadAsync(cancellationToken);
    }
}