namespace Kora.Core.Screen;

/// <summary>Resolves a selector against the observed monitors; never guesses between equally placed displays.</summary>
public static class MonitorSelection
{
    public static (MonitorResolution Outcome, DisplayMonitor? Monitor) Resolve(
        IReadOnlyList<DisplayMonitor> monitors, MonitorSelector selector)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        ArgumentNullException.ThrowIfNull(selector);
        if (selector.Number is { } number)
        {
            var match = monitors.FirstOrDefault(item => item.Number == number);
            return match is null ? (MonitorResolution.NotFound, null) : (MonitorResolution.Resolved, match);
        }
        if (selector.Primary)
        {
            var primary = monitors.Where(item => item.IsPrimary).ToArray();
            return primary.Length == 1 ? (MonitorResolution.Resolved, primary[0]) : (MonitorResolution.NotFound, null);
        }
        if (monitors.Count == 0) { return (MonitorResolution.NotFound, null); }
        var position = selector.Position!.Value;
        if (position == MonitorPosition.Middle)
        {
            var ordered = monitors.OrderBy(item => item.Bounds.CenterX).ToArray();
            return ordered.Length % 2 == 1 && ordered.Length >= 3
                ? (MonitorResolution.Resolved, ordered[ordered.Length / 2]) : (MonitorResolution.Ambiguous, null);
        }
        Func<DisplayMonitor, int> key = position switch
        {
            MonitorPosition.Left => item => item.Bounds.CenterX,
            MonitorPosition.Right => item => -item.Bounds.CenterX,
            MonitorPosition.Top => item => item.Bounds.CenterY,
            _ => item => -item.Bounds.CenterY,
        };
        var best = monitors.Min(key);
        var candidates = monitors.Where(item => key(item) == best).ToArray();
        return candidates.Length == 1 ? (MonitorResolution.Resolved, candidates[0]) : (MonitorResolution.Ambiguous, null);
    }

    /// <summary>Human label such as "Display 2 (primary, right)".</summary>
    public static string Describe(DisplayMonitor monitor, IReadOnlyList<DisplayMonitor> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(monitors);
        List<string> traits = [];
        if (monitor.IsPrimary) { traits.Add("primary"); }
        foreach (var position in new[] { MonitorPosition.Left, MonitorPosition.Middle, MonitorPosition.Right })
        {
            // Resolve returns a monitor only for a unique (Resolved) position.
            if (monitors.Count > 1 && ReferenceEquals(Resolve(monitors, MonitorSelector.ForPosition(position)).Monitor, monitor))
            { traits.Add(position.ToString().ToLowerInvariant()); }
        }
        return traits.Count == 0 ? $"Display {monitor.Number}" : $"Display {monitor.Number} ({string.Join(", ", traits)})";
    }
}
