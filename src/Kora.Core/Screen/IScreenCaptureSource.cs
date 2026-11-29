namespace Kora.Core.Screen;

/// <summary>Native display and window capture. Implementations encode and bound PNGs before returning.</summary>
public interface IScreenCaptureSource
{
    Task<IReadOnlyList<DisplayMonitor>> GetMonitorsAsync(CancellationToken cancellationToken);

    /// <summary>Visible, non-minimized, non-cloaked top-level windows in Z-order (0 = topmost).</summary>
    Task<IReadOnlyList<CapturableWindow>> GetWindowsAsync(CancellationToken cancellationToken);

    /// <summary>Captures one monitor; Kora's own windows are hidden from the capture unless included.</summary>
    Task<CapturedScreenImage> CaptureMonitorAsync(DisplayMonitor monitor, string label, bool includeKoraWindows,
        CancellationToken cancellationToken);

    Task<CapturedScreenImage> CaptureWindowAsync(CapturableWindow window, string label, CancellationToken cancellationToken);
}
