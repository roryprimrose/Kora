using Kora.Core.Screen;

namespace Kora.Tools.Screen;

/// <summary>Reads the native monitor inventory, failing closed on malformed or duplicate displays.</summary>
internal static class ScreenMonitors
{
    internal const string UnavailableReason = "screen-capture-unavailable";
    internal const string NoMonitorsReason = "no-monitors";

    internal static async Task<IReadOnlyList<DisplayMonitor>> ReadAsync(IScreenCaptureSource source,
        CancellationToken cancellationToken)
    {
        var monitors = await source.GetMonitorsAsync(cancellationToken).ConfigureAwait(false);
        if (monitors.Any(monitor => monitor is null || !monitor.IsValid)
            || monitors.DistinctBy(monitor => monitor.Number).Count() != monitors.Count)
        { throw new InvalidOperationException("The native monitor inventory is malformed."); }
        return [.. monitors.OrderBy(monitor => monitor.Number)];
    }
}
