namespace Kora.Windows.Dependencies;

internal interface ICopilotCliProcessRunner
{
    Task<int> InstallAsync(CancellationToken cancellationToken);

    Task<int> UpdateAsync(string executable, CancellationToken cancellationToken);
}
