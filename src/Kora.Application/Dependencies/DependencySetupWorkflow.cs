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
            "Local model inference (Ollama)",
            "Preparing approved Ollama and model installation.");
        try
        {
            await localModelSetup.InstallAsync(progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            const string verifying = "Validating local inference readiness.";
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
                throw new InvalidOperationException(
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
                exception.Message);
            throw;
        }
    }

    public Task<DependencyStatus> InstallPowerShellAsync(
        IProgress<string> progress,
        CancellationToken cancellationToken) =>
        InstallAsync(powerShellSetup, powerShellSetup.InstallAsync, progress, new(
            "Checking the approved PowerShell 7 installation.",
            "Installing or reusing PowerShell 7 for this Windows user.",
            "Verifying PowerShell 7 without a user profile.",
            "PowerShell setup did not pass readiness verification",
            "PowerShell installation was cancelled."), cancellationToken);

    public Task<DependencyStatus> InstallCopilotCliAsync(
        IProgress<string> progress,
        CancellationToken cancellationToken) =>
        InstallAsync(copilotCliSetup, copilotCliSetup.InstallAsync, progress, new(
            "Checking the GitHub Copilot CLI.",
            "Installing or updating the GitHub Copilot CLI for this Windows user.",
            "Verifying the GitHub Copilot CLI publisher and version.",
            "GitHub Copilot CLI setup did not pass readiness verification",
            "GitHub Copilot CLI setup was cancelled."), cancellationToken);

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
            progress.Report(exception.Message);
            tasks.Update(setup.TaskId, SetupTaskState.Failed, exception.Message);
            throw;
        }
    }

    private sealed record SetupText(string Checking, string Installing, string Verifying, string NotReady, string Cancelled);
}