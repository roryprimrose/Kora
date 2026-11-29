using Kora.Core.Screen;

namespace Kora.Tools.UnitTests.SystemInventory;

internal sealed class FakeSystemInventorySource : ISystemInventorySource
{
    public IReadOnlyList<ApplicationWindowRecord> Applications { get; set; } = [];
    public IReadOnlyList<ProcessRecord> Processes { get; set; } = [];
    public IReadOnlyList<ServiceRecord> Services { get; set; } = [];
    public Exception? Failure { get; set; }
    public int Reads { get; private set; }

    public Task<IReadOnlyList<ApplicationWindowRecord>> GetApplicationsAsync(CancellationToken cancellationToken) =>
        Read(Applications, cancellationToken);

    public Task<IReadOnlyList<ProcessRecord>> GetProcessesAsync(CancellationToken cancellationToken) =>
        Read(Processes, cancellationToken);

    public Task<IReadOnlyList<ServiceRecord>> GetServicesAsync(CancellationToken cancellationToken) =>
        Read(Services, cancellationToken);

    private Task<IReadOnlyList<T>> Read<T>(IReadOnlyList<T> records, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Reads++;
        return Failure is { } failure ? Task.FromException<IReadOnlyList<T>>(failure) : Task.FromResult(records);
    }
}
