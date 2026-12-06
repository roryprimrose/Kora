namespace Kora.Application.ViewModels;

/// <summary>
/// Owns one exact confirmation reply window's cancellation. Revalidation handlers can still run from an event
/// snapshot taken on another thread after the window unsubscribes, so cancellation after closure is ignored and
/// disposal joins any accepted cancellation callbacks before releasing the linked source.
/// </summary>
internal sealed class ExactReplyCancellation(CancellationToken caller) : IAsyncDisposable
{
    private readonly Lock gate = new();
    private readonly CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(caller);
    private Task signal = Task.CompletedTask;
    private bool closed;

    internal CancellationToken Token => cancellation.Token;
    internal bool IsCancellationRequested => cancellation.IsCancellationRequested;

    internal void Cancel()
    {
        lock (gate)
        {
            if (closed || cancellation.IsCancellationRequested) { return; }
            signal = cancellation.CancelAsync();
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD003",
        Justification = "Joins this window's CancelAsync callbacks off the UI context before disposing their token source.")]
    public async ValueTask DisposeAsync()
    {
        Task pending;
        lock (gate)
        {
            closed = true;
            pending = signal;
        }
        try { await pending.ConfigureAwait(false); }
        finally { cancellation.Dispose(); }
    }
}
