using System.Diagnostics;

namespace Kora.Windows.Dependencies;

internal sealed class CopilotCliProcessRunner : ICopilotCliProcessRunner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);
#if DEBUG
    private readonly Kora.Windows.Coordination.IDebugRecoveryWorkTracker? recovery;

    internal CopilotCliProcessRunner(Kora.Windows.Coordination.IDebugRecoveryWorkTracker? recovery = null)
    {
        this.recovery = recovery;
    }
#endif

    public Task<int> InstallAsync(CancellationToken cancellationToken)
    {
        var start = CreateInstallationStartInfo();
        if (!File.Exists(start.FileName))
        {
            throw new FileNotFoundException("Windows Package Manager (winget) is required to install the GitHub Copilot CLI.",
                start.FileName);
        }
        return RunAsync(start, "winget", cancellationToken);
    }

    public Task<int> UpdateAsync(string executable, CancellationToken cancellationToken) =>
        RunAsync(CreateUpdateStartInfo(executable), "The GitHub Copilot CLI", cancellationToken);

    private async Task<int> RunAsync(ProcessStartInfo start, string name, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
#if DEBUG
        using var work = (recovery
            ?? throw new InvalidOperationException("Debug installation requires host recovery tracking.")).BeginWork();
#endif
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException(name + " could not be started.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
#if DEBUG
            work.Complete();
#endif
            return process.ExitCode;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(name + " didn't finish within " + Timeout.TotalMinutes + " minutes.", exception);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    internal static ProcessStartInfo CreateInstallationStartInfo() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", "winget.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            ArgumentList =
            {
                "install", "--id", "GitHub.Copilot", "--exact",
                "--scope", "user", "--source", "winget",
                "--accept-package-agreements", "--accept-source-agreements",
                "--disable-interactivity",
            },
        };

    internal static ProcessStartInfo CreateUpdateStartInfo(string executable) =>
        new(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            ArgumentList = { "update", "stable" },
        };
}
