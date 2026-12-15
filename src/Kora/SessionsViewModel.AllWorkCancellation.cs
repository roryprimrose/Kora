using Kora.Application.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private Func<Func<bool>, CancellationToken, Task<AllWorkStopResult>>? stopAll;
    private bool stopAllBusy;
    private bool stopAllSurfaceOpen;
    private long stopAllPresentationRevision;
    private string stopAllStatus = string.Empty;

    public bool CanStopAll => !closed && stopAllSurfaceOpen && !stopAllBusy
        && access.CanInspect && access.CanControl && stopAll is not null;
    public string StopAllStatus => !closed && stopAllSurfaceOpen && access.CanInspect ? stopAllStatus : string.Empty;
    internal Task StopAllOperation { get; private set; } = Task.CompletedTask;
    internal AllWorkStopResult? StopAllResult { get; private set; }

    internal void BindStopAll(Func<Func<bool>, CancellationToken, Task<AllWorkStopResult>> stop)
    {
        stopAll = stop;
        NotifyStopAll();
    }

    internal void SetStopAllSurfaceOpen(bool open)
    {
        if (stopAllSurfaceOpen == open) { return; }
        stopAllSurfaceOpen = open;
        stopAllPresentationRevision++;
        StopAllResult = null;
        stopAllStatus = string.Empty;
        NotifyStopAll();
    }

    public Task StopAllAsync()
    {
        if (!CanStopAll) { return Task.CompletedTask; }
        return StopAllOperation = RunStopAllAsync();
    }

    private async Task RunStopAllAsync()
    {
        stopAllBusy = true;
        var revision = access.ControlRevision;
        var presentation = stopAllPresentationRevision;
        var stop = stopAll!;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        bool Current() => !closed && stopAllSurfaceOpen && access.CanInspect && access.CanControl
            && presentation == stopAllPresentationRevision && revision == access.ControlRevision
            && ReferenceEquals(stopAll, stop);
        stopAllStatus = $"Review all submitted requests, then confirm separately using the same input method. Waiting for resource joining keeps {AssistantNameDisplay.Current.Name} open.";
        NotifyStopAll();
        try
        {
            var result = await stop(Current, cancellation.Token);
            if (Current())
            {
                StopAllResult = result;
                stopAllStatus = result.Summary;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            if (Current())
            {
                stopAllStatus = new AllWorkStopResult(AllWorkStopResult.OutcomeKind.PartialUnconfirmed).Summary;
            }
        }
        finally
        {
            stopAllBusy = false;
            NotifyStopAll();
        }
    }

    private void NotifyStopAll()
    {
        if (closed || !access.CanInspect)
        {
            StopAllResult = null;
            stopAllStatus = string.Empty;
        }
        OnPropertyChanged(nameof(CanStopAll));
        OnPropertyChanged(nameof(StopAllStatus));
    }
}
