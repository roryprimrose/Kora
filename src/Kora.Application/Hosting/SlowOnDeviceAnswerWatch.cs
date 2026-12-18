using Kora.Core.Dependencies;

namespace Kora.Application.Hosting;

/// <summary>
/// Flags one running on-device turn once its active time, excluding host waits, passes <see cref="Threshold"/>.
/// It only informs presentation; it never changes the model, cancels the turn or sends anything elsewhere.
/// </summary>
internal sealed class SlowOnDeviceAnswerWatch : IDisposable
{
    internal static readonly TimeSpan Threshold = TimeSpan.FromSeconds(30);

    private readonly Lock gate = new();
    private readonly ModelTurnLifetime lifetime;
    private readonly TimeProvider time;
    private readonly Action present;
    private readonly ITimer timer;
    private readonly long startedAt;
    private readonly TimeSpan startPaused;
    private bool done;

    internal SlowOnDeviceAnswerWatch(ModelTurnLifetime lifetime, TimeProvider time, Action present)
    {
        this.lifetime = lifetime;
        this.time = time;
        this.present = present;
        startedAt = time.GetTimestamp();
        startPaused = lifetime.PausedDuration;
        timer = time.CreateTimer(_ => OnDue(), null, Threshold, Timeout.InfiniteTimeSpan);
    }

    private void OnDue()
    {
        lock (gate)
        {
            if (done) { return; }
            var active = time.GetElapsedTime(startedAt) - (lifetime.PausedDuration - startPaused);
            if (lifetime.IsWaitingForHost || active < Threshold)
            {
                var remaining = Threshold - active;
                timer.Change(remaining > TimeSpan.FromSeconds(1) ? remaining : TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
                return;
            }
            done = true;
        }
        present();
    }

    public void Dispose()
    {
        lock (gate) { done = true; }
        timer.Dispose();
    }
}
