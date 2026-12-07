using Kora.Core.Dependencies;

namespace Kora.Windows.Dependencies;

/// <summary>
/// Reports the GitHub Copilot CLI as a readiness item and, after the user confirms, installs it with Windows Package Manager
/// or updates an older verified 1.x CLI with its own <c>update stable</c> command. The locator re-verifies the publisher and
/// version afterwards; nothing is reported ready from the installer's exit code alone.
/// </summary>
public sealed class CopilotCliSetupService : ICopilotCliSetup
{
    private readonly Func<CopilotRuntimeStatus> observe;
    private readonly ICopilotCliProcessRunner processes;

#if DEBUG
    public CopilotCliSetupService(CopilotRuntimeLocator locator, Kora.Windows.Coordination.IDebugRecoveryWorkTracker? recovery)
        : this((locator ?? throw new ArgumentNullException(nameof(locator))).Observe, new CopilotCliProcessRunner(recovery))
    {
    }
#else
    public CopilotCliSetupService(CopilotRuntimeLocator locator)
        : this((locator ?? throw new ArgumentNullException(nameof(locator))).Observe, new CopilotCliProcessRunner())
    {
    }
#endif

    internal CopilotCliSetupService(Func<CopilotRuntimeStatus> observe, ICopilotCliProcessRunner processes)
    {
        this.observe = observe ?? throw new ArgumentNullException(nameof(observe));
        this.processes = processes ?? throw new ArgumentNullException(nameof(processes));
    }

    public const string Id = "copilot.cli";

    public string TaskId => Id;

    public string TaskName => "GitHub Copilot CLI";

    public ValueTask<DependencyStatus> ProbeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Describe(observe()));
    }

    /// <summary>Maps a content-free runtime observation to its readiness item.</summary>
    public static DependencyStatus Describe(CopilotRuntimeStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        return new(Id, "GitHub Copilot CLI", status.State switch
        {
            CopilotRuntimeState.Ready => DependencyReadiness.Ready,
            CopilotRuntimeState.NotInstalled => DependencyReadiness.Missing,
            CopilotRuntimeState.Unsupported => DependencyReadiness.Incompatible,
            CopilotRuntimeState.Untrusted => DependencyReadiness.Failed,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        }, status.Message);
    }

    public async Task InstallAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var current = observe();
        switch (current.State)
        {
            case CopilotRuntimeState.Ready:
                return;
            case CopilotRuntimeState.NotInstalled:
                Require(await processes.InstallAsync(cancellationToken), "winget GitHub Copilot CLI installation");
                break;
            case CopilotRuntimeState.Unsupported when current.UpdatablePath is { } executable:
                Require(await processes.UpdateAsync(executable, cancellationToken), "GitHub Copilot CLI update");
                break;
            default:
                throw new InvalidOperationException(current.Message);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var verified = observe();
        if (verified.State != CopilotRuntimeState.Ready)
        {
            throw new InvalidOperationException("GitHub Copilot CLI setup didn't pass verification: " + verified.Message);
        }
    }

    private static void Require(int exitCode, string operation)
    {
        if (exitCode != 0)
        {
            throw new InvalidOperationException(operation + " failed with exit code " + exitCode + ".");
        }
    }
}
