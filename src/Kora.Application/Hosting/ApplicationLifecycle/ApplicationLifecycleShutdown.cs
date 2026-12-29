namespace Kora.Application.Hosting;

/// <summary>One private voluntary operation; no cancellation or application effect is implied by preparation.</summary>
public sealed class ApplicationLifecycleShutdown(Func<bool> current, Func<Task> stopAndJoin, Action release,
    Func<bool>? stopAccepted = null) : IDisposable
{
    public bool IsCurrent => current();

    /// <summary>Whether a stop may already be cancelling work; unknown acceptance counts as accepted so it is always joined.</summary>
    public bool StopAccepted => stopAccepted?.Invoke() ?? true;

    public Task StopAndJoinAsync() => stopAndJoin();
    public void Dispose() => release();
}
