using Kora.Application.Diagnostics;
using Kora.Core.Dependencies;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly CancellationTokenSource dependencyCheckCancellation = new();
    private Task dependencyProbeWork = Task.CompletedTask;
    private bool isDependencyCheckActive;

    /// <summary>
    /// Startup checks optional components (PowerShell, Ollama and its model) after the window is shown.
    /// The result only updates Readiness text and setup offers; requests resolve their runtime when sent.
    /// </summary>
    public Task DependencyStartupCheck { get; private set; } = Task.CompletedTask;

    public bool IsDependencyCheckActive
    {
        get => isDependencyCheckActive;
        private set
        {
            // Start and finish alternate strictly, so every assignment is a change.
            isDependencyCheckActive = value;
            OnPropertyChanged();
            NotifySetupAvailability();
        }
    }

    private void StartDependencyStartupCheck()
    {
        if (disposed || IsDependencyCheckActive) { return; }
        IsDependencyCheckActive = true;
        var token = dependencyCheckCancellation.Token;
        var probe = Task.Run(() => dependencyBootstrapper.ProbeAsync(token), CancellationToken.None);
        dependencyProbeWork = probe.ContinueWith(static _ => { }, CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        DependencyStartupCheck = ApplyDependencyStartupCheckAsync(probe);
    }

    private async Task ApplyDependencyStartupCheckAsync(Task<IReadOnlyList<DependencyStatus>> probe)
    {
        try
        {
#pragma warning disable VSTHRD003 // Joins the thread-pool probe this view model started and owns.
            var statuses = await probe;
#pragma warning restore VSTHRD003
            if (disposed || lifecycleAdmissionClosed) { return; }
            ApplyDependencyStatuses(statuses);
            dependencyBootstrapper.Tasks.Remove("environment.check");
            OnPropertyChanged(nameof(SetupTasks));
        }
        catch (OperationCanceledException) when (disposed)
        {
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or InvalidOperationException)
        {
            ApplicationLog.Error(logger, exception, "Checking optional components at startup");
            if (disposed || lifecycleAdmissionClosed) { return; }
            RecordSetupCheckFailure();
        }
        finally
        {
            if (!disposed) { IsDependencyCheckActive = false; }
        }
    }

    private async Task JoinDependencyStartupCheckAsync()
    {
        // Dispose() has already cancelled the probe; this joins it. The source has no timer, so it needs no disposal.
#pragma warning disable VSTHRD003 // The owned probe runs entirely on the thread pool and never faults.
        await dependencyProbeWork.ConfigureAwait(false);
#pragma warning restore VSTHRD003
    }
}
