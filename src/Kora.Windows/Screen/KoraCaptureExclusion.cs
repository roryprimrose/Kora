namespace Kora.Windows.Screen;

/// <summary>
/// Temporarily excludes this process's visible top-level windows from screen capture with
/// <c>WDA_EXCLUDEFROMCAPTURE</c>; <see cref="Restore"/> returns each window to its previous affinity.
/// </summary>
internal sealed class KoraCaptureExclusion
{
    private const int CompositionFrames = 2;
    private readonly List<(nint Window, uint Previous)> changed = [];

    private KoraCaptureExclusion() { }

    public int ExcludedWindows => changed.Count;

    public static KoraCaptureExclusion Apply()
    {
        var exclusion = new KoraCaptureExclusion();
        try
        {
            var currentProcess = Environment.ProcessId;
            foreach (var window in DesktopEnumerator.TopLevelWindows())
            {
                ScreenNative.GetWindowThreadProcessId(window, out var processId);
                if (processId != currentProcess || !ScreenNative.IsWindowVisible(window))
                {
                    continue;
                }
                if (!ScreenNative.GetWindowDisplayAffinity(window, out var previous))
                {
                    throw ScreenNative.Failure("Kora window capture-affinity query");
                }
                if (previous == ScreenNative.ExcludeFromCapture)
                {
                    continue;
                }
                if (!ScreenNative.SetWindowDisplayAffinity(window, ScreenNative.ExcludeFromCapture))
                {
                    throw ScreenNative.Failure("Kora window capture exclusion");
                }
                exclusion.changed.Add((window, previous));
            }
            if (exclusion.changed.Count > 0)
            {
                // The affinity applies from the next DWM composition; wait for it before copying the screen.
                for (var frame = 0; frame < CompositionFrames; frame++)
                {
                    var result = ScreenNative.DwmFlush();
                    if (result < 0)
                    {
                        throw ScreenNative.Failure("Desktop composition flush", result);
                    }
                }
            }
            return exclusion;
        }
        catch
        {
            exclusion.Restore();
            throw;
        }
    }

    /// <summary>Restores every changed window that still exists; returns the number of failed restorations.</summary>
    public int Restore()
    {
        var failures = 0;
        foreach (var (window, previous) in changed)
        {
            if (!ScreenNative.SetWindowDisplayAffinity(window, previous) && ScreenNative.IsWindow(window))
            {
                failures++;
            }
        }
        changed.Clear();
        return failures;
    }
}
