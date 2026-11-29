using Kora.Core.Screen;
using Kora.Core.Tools;

namespace Kora.Tools.Screen;

/// <summary>Describes the active displays by Windows display number; never captures pixels.</summary>
public sealed class ScreenListMonitors(IScreenCaptureSource source)
{
    public async Task<CapabilityReply> ExecuteAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<DisplayMonitor> monitors;
        try { monitors = await ScreenMonitors.ReadAsync(source, cancellationToken).ConfigureAwait(false); }
        catch (InvalidOperationException) { return new(CapabilityOutcome.Unavailable, ScreenMonitors.UnavailableReason); }
        if (monitors.Count == 0) { return new(CapabilityOutcome.Unavailable, ScreenMonitors.NoMonitorsReason); }
        IReadOnlyList<MonitorObservation> observations = [.. monitors.Take(ScreenTools.MaximumMonitors).Select(monitor =>
            new MonitorObservation(monitor.Number, MonitorSelection.Describe(monitor, monitors), monitor.IsPrimary,
                monitor.Bounds.X, monitor.Bounds.Y, monitor.Bounds.Width, monitor.Bounds.Height, monitor.ScalePercent,
                monitor.OrientationDegrees))];
        return new(CapabilityOutcome.Succeeded, ScreenTools.ListReason, Screen: new(Monitors: observations));
    }
}
