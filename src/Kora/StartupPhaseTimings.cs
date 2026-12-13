using System.Runtime.InteropServices;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed class StartupPhaseTimings
{
    private readonly TimeProvider time;
    private readonly long started;
    private readonly List<Measurement> measurements = [];
    private long previous;

    internal StartupPhaseTimings(long started, TimeProvider? timeProvider = null)
    {
        this.started = previous = started;
        time = timeProvider ?? TimeProvider.System;
    }

    internal void Mark(StartupPhase phase)
    {
        var now = time.GetTimestamp();
        measurements.Add(new(phase, time.GetElapsedTime(previous, now).TotalMilliseconds,
            time.GetElapsedTime(started, now).TotalMilliseconds));
        previous = now;
    }

    internal void WriteTo(ILogger logger)
    {
        foreach (var measurement in measurements)
        {
            DesktopLog.StartupPhaseTiming(logger, measurement.Phase,
                measurement.PhaseMilliseconds, measurement.SinceManagedEntryMilliseconds);
        }
        measurements.Clear();
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Measurement(
        StartupPhase Phase, double PhaseMilliseconds, double SinceManagedEntryMilliseconds);
}
