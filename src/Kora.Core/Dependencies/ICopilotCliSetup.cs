namespace Kora.Core.Dependencies;

/// <summary>Readiness and user-approved installation or update of the GitHub Copilot CLI that runs Copilot requests.</summary>
public interface ICopilotCliSetup : ISetupDependencyProbe
{
    Task InstallAsync(CancellationToken cancellationToken);
}
