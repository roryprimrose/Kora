namespace Kora.Windows.Dependencies;

/// <summary>Finds the PowerShell 7 that passes the same check Settings &gt; Readiness reports.</summary>
public interface IPowerShellRuntimeLocator
{
    /// <summary>The full path of a ready pwsh.exe, or null when none is ready.</summary>
    ValueTask<string?> FindReadyExecutableAsync(CancellationToken cancellationToken);
}
