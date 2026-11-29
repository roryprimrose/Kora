namespace Kora.Core.Screen;

/// <summary>Native OS inventory. Implementations return complete snapshots; callers page and filter.</summary>
public interface ISystemInventorySource
{
    Task<IReadOnlyList<ApplicationWindowRecord>> GetApplicationsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ProcessRecord>> GetProcessesAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ServiceRecord>> GetServicesAsync(CancellationToken cancellationToken);
}
