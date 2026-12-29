using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging;

namespace Kora.Application.Hosting;

/// <summary>
/// Runs one-off retention and evidence preparation after the desktop is shown.
/// Durable recovery and recovery holds stay before execution starts.
/// </summary>
public sealed partial class DeferredStartupRetention : IAsyncDisposable
{
    private readonly IReadOnlyList<(DeferredStartupRetentionStep Step, Func<CancellationToken, Task> Run)> steps;
    private readonly ILogger<DeferredStartupRetention> logger;
    private readonly CancellationTokenSource stopping = new();
    private readonly Lock gate = new();
    private Task? run;
    private Task? disposal;

    public DeferredStartupRetention(
        IReadOnlyList<(DeferredStartupRetentionStep Step, Func<CancellationToken, Task> Run)> steps,
        ILogger<DeferredStartupRetention> logger)
    {
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(logger);
        this.steps = [.. steps];
        this.logger = logger;
    }

    /// <summary>The owned background pass; completed when it has not been started.</summary>
    public Task Completion
    {
        get { lock (gate) { return run ?? Task.CompletedTask; } }
    }

    public void Start()
    {
        lock (gate)
        {
            // A shutdown that wins the race with the posted start leaves retention for the next launch.
            if (disposal is not null || run is not null) { return; }
            run = Task.Run(RunAsync, CancellationToken.None);
        }
    }

    private async Task RunAsync()
    {
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Retention);
        var failed = false;
        foreach (var (step, execute) in steps)
        {
            try
            {
                stopping.Token.ThrowIfCancellationRequested();
                await execute(stopping.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                Cancelled(logger, step);
                root.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            // The background boundary reports each failed pass and still attempts the independent passes after it.
            catch (Exception exception)
            {
                failed = true;
                if (step == DeferredStartupRetentionStep.EvidencePreparation)
                {
                    PreparationFailed(logger, exception.GetType().Name);
                }
                else { StepFailed(logger, exception, step); }
            }
        }
        root.Complete(failed ? HostOperationOutcome.Failed : HostOperationOutcome.Completed);
    }

    public ValueTask DisposeAsync()
    {
        lock (gate) { return new(disposal ??= CloseAsync(run)); }
    }

    private async Task CloseAsync(Task? pending)
    {
        await stopping.CancelAsync().ConfigureAwait(false);
#pragma warning disable VSTHRD003 // Join the owned background pass; it never captures a UI synchronization context.
        if (pending is not null) { await pending.ConfigureAwait(false); }
#pragma warning restore VSTHRD003
        stopping.Dispose();
    }
}
