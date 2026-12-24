using Kora.Application.Configuration;
using Kora.Application.Interaction;
using Kora.Application.ViewModels;
using Kora.Core.Storage;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kora;

public sealed partial class App
{
    private ExactGrantsWindowController? exactGrants;

    private void BindExactGrants(MainViewModel main) =>
        exactGrants = new(main, Services.GetRequiredService<IExactGrantStore>(),
            Services.GetRequiredService<ExactGrantControlAdmission>(), Services.GetRequiredService<ISessionWorkspaceAccess>(),
            () => OwnershipBridge.IsReady
                && !OwnershipBridge.IsHandoffRecoveryRequired,
            Services.GetRequiredService<ILogger<ExactGrantsViewModel>>(),
            Services.GetRequiredService<PermissionGrantManagementService>(),
            Services.GetRequiredService<FileAccessManagement>(),
            Services.GetRequiredService<McpServerConfigurationService>(),
            Services.GetRequiredService<ArtifactUsePreferences>(),
            Services.GetRequiredService<McpCapabilityPreferences>());
}
