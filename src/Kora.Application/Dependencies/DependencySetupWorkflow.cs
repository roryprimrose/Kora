using System.ComponentModel;
using System.Text.Json;

using Kora.Core.Dependencies;

namespace Kora.Application.Dependencies;

public sealed class DependencySetupWorkflow(
    DependencyBootstrapper bootstrapper,
    ILocalModelSetup localModelSetup,
    IPowerShellSetup powerShellSetup,
    ICopilotCliSetup copilotCliSetup)
{
    public const string LocalModelTaskId = "local.inference";

    public string PowerShellTaskId => powerShellSetup.TaskId;

    public string CopilotCliTaskId => copilotCliSetup.TaskId;

    public async Task<LocalModelSetupResult> InstallLocalModelAsync(
        IProgress<LocalModelSetupProgress> progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var tasks = bootstrapper.Tasks;
        tasks.Start(
            LocalModelTaskId,
            "On-device AI model (Ollama)",
            "Preparing the approved Ollama and model installation.");
        try
        {
            await localModelSetup.InstallAsync(progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            const string verifying = "Checking that the on-device AI model is ready.";
            progress.Report(new(verifying));
            tasks.Update(
                LocalModelTaskId,
                SetupTaskState.Running,
                verifying);
            var setupTask = tasks.Tasks.Single(task =>
                string.Equals(task.Id, LocalModelTaskId, StringComparison.Ordinal));
            var statuses = await bootstrapper.ProbeWithinSetupAsync(setupTask, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var inference = statuses.Single(status =>
                string.Equals(status.Id, LocalModelTaskId, StringComparison.Ordinal));
            if (inference.Readiness != DependencyReadiness.Ready)
            {
                throw new DependencyReadinessException(inference,
                    $"Local inference did not pass the readiness check: {inference.Detail}");
            }

            tasks.Update(
                LocalModelTaskId,
                SetupTaskState.Completed,
                inference.Detail,
                100);
            return new LocalModelSetupResult(statuses, inference);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            tasks.Update(
                LocalModelTaskId,
                SetupTaskState.Cancelled,
                "Local model setup was cancelled.");
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or HttpRequestException or JsonException or Win32Exception)
        {
            tasks.Update(
                LocalModelTaskId,
                SetupTaskState.Failed,
                "On-device AI setup failed. Its final state could not be confirmed. Use Refresh in Settings, Readiness to inspect the current state before another installation.");
            throw;
        }
    }

    public Task<DependencyStatus> InstallPowerShellAsync(
        IProgress<string> progress,
        CancellationToken cancellationToken) =>
        InstallAsync(powerShellSetup, powerShellSetup.InstallAsync, progress, new(
            "Checking the approved PowerShell 7 installation.",
            "Installing or reusing PowerShell 7 for this Windows user.",
            "Checking PowerShell 7 without loading your PowerShell profile.",
            "PowerShell setup did not pass readiness verification",
            "PowerShell installation was cancelled.",
            "PowerShell 7 setup failed. Its final state could not be confirmed. Use Refresh in Settings, Readiness to inspect the current state before another installation."), cancellationToken);

    public Task<DependencyStatus> InstallCopilotCliAsync(
        IProgress<string> progress,
        CancellationToken cancellationToken) =>
        InstallAsync(copilotCliSetup, copilotCliSetup.InstallAsync, progress, new(
            "Checking the GitHub Copilot CLI.",
            "Installing or updating the GitHub Copilot CLI for this Windows user.",
            "Verifying the GitHub Copilot CLI publisher and version.",
            "GitHub Copilot CLI setup did not pass readiness verification",
            "GitHub Copilot CLI setup was cancelled.",
            "GitHub Copilot CLI setup failed. Its final state could not be confirmed. Use Refresh in Settings, Readiness to inspect the current state before another installation."), cancellationToken);

    private async Task<DependencyStatus> InstallAsync(
        ISetupDependencyProbe setup,
        Func<CancellationToken, Task> install,
        IProgress<string> progress,
        SetupText text,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var tasks = bootstrapper.Tasks;
        tasks.Start(setup.TaskId, setup.TaskName, text.Checking);
        try
        {
            progress.Report(text.Installing);
            tasks.Update(setup.TaskId, SetupTaskState.Running, text.Installing);
            await install(cancellationToken);

            progress.Report(text.Verifying);
            tasks.Update(setup.TaskId, SetupTaskState.Running, text.Verifying);
            var status = await setup.ProbeAsync(cancellationToken);
            if (status.Readiness != DependencyReadiness.Ready)
            {
                throw new InvalidOperationException($"{text.NotReady}: {status.Detail}");
            }

            progress.Report(status.Detail);
            tasks.Update(setup.TaskId, SetupTaskState.Completed, status.Detail);
            return status;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            progress.Report(text.Cancelled);
            tasks.Update(setup.TaskId, SetupTaskState.Cancelled, text.Cancelled);
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or TimeoutException or Win32Exception)
        {
            progress.Report(text.Failed);
            tasks.Update(setup.TaskId, SetupTaskState.Failed, text.Failed);
            throw;
        }
    }

    private sealed record SetupText(string Checking, string Installing, string Verifying, string NotReady, string Cancelled, string Failed);
}