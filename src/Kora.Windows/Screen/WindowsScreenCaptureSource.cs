using System.Diagnostics;

using Kora.Core.Screen;

using Microsoft.Extensions.Logging;

using SkiaSharp;

namespace Kora.Windows.Screen;

/// <summary>
/// GDI/DWM display and window capture in physical pixels. Native work runs on a pool thread inside a
/// per-monitor-aware (v2) DPI context; every failure surfaces as <see cref="InvalidOperationException"/>.
/// </summary>
public sealed partial class WindowsScreenCaptureSource : IScreenCaptureSource
{
    private static readonly ActivitySource ActivitySource =
        new("Kora.Windows", typeof(WindowsScreenCaptureSource).Assembly.GetName().Version!.ToString());
    private readonly ILogger<WindowsScreenCaptureSource> logger;

    public WindowsScreenCaptureSource(ILogger<WindowsScreenCaptureSource> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        this.logger = logger;
    }

    public Task<IReadOnlyList<DisplayMonitor>> GetMonitorsAsync(CancellationToken cancellationToken) =>
        RunAsync<IReadOnlyList<DisplayMonitor>>("screen.monitors.list",
            _ => [.. DesktopEnumerator.Monitors().Select(monitor => monitor.Monitor)], cancellationToken);

    public Task<IReadOnlyList<CapturableWindow>> GetWindowsAsync(CancellationToken cancellationToken) =>
        RunAsync<IReadOnlyList<CapturableWindow>>("screen.windows.list",
            token => [.. DesktopEnumerator.Windows(false, new ProcessIdentityCache(), token).Select(window => window.Window)],
            cancellationToken);

    public Task<CapturedScreenImage> CaptureMonitorAsync(DisplayMonitor monitor, string label, bool includeKoraWindows,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(label);
        return RunAsync("screen.capture.monitor", token => CaptureMonitor(monitor, label, includeKoraWindows, token),
            cancellationToken);
    }

    public Task<CapturedScreenImage> CaptureWindowAsync(CapturableWindow window, string label,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(label);
        return RunAsync("screen.capture.window", token => CaptureWindow(window, label, token), cancellationToken);
    }

    private CapturedScreenImage CaptureMonitor(DisplayMonitor requested, string label, bool includeKoraWindows,
        CancellationToken token)
    {
        var current = DesktopEnumerator.Monitors().FirstOrDefault(candidate => candidate.Monitor.Number == requested.Number
            && string.Equals(candidate.Monitor.DeviceName, requested.DeviceName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("The requested monitor is no longer connected.");
        var area = current.Monitor.Bounds;
        ScreenPixelCapture.EnsureCapturable(area);
        token.ThrowIfCancellationRequested();
        SKBitmap pixels;
        var exclusion = includeKoraWindows ? null : KoraCaptureExclusion.Apply();
        try
        {
            if (exclusion is not null)
            {
                KoraWindowsExcluded(logger, exclusion.ExcludedWindows);
            }
            pixels = ScreenPixelCapture.CopyFromScreen(area);
        }
        finally
        {
            var failures = exclusion?.Restore() ?? 0;
            if (failures > 0)
            {
                CaptureAffinityRestoreFailed(logger, failures);
            }
        }
        using (pixels)
        {
            return Encode(pixels, label, token);
        }
    }

    private CapturedScreenImage CaptureWindow(CapturableWindow requested, string label, CancellationToken token)
    {
        var handle = (nint)requested.Handle;
        if (DesktopEnumerator.ProcessOf(handle) != requested.ProcessId)
        {
            throw new InvalidOperationException("The requested window no longer exists.");
        }
        if (!ScreenNative.IsWindowVisible(handle) || ScreenNative.IsIconic(handle))
        {
            throw new InvalidOperationException("The requested window is hidden or minimized.");
        }
        if (!ScreenNative.GetWindowRect(handle, out var rect))
        {
            throw ScreenNative.Failure("Window bounds query");
        }
        var frame = DesktopEnumerator.ToRectangle(rect);
        var visible = Intersect(DesktopEnumerator.BoundsOf(handle) ?? frame, frame);
        ScreenPixelCapture.EnsureCapturable(frame);
        ScreenPixelCapture.EnsureCapturable(visible);
        token.ThrowIfCancellationRequested();
        SKBitmap? pixels = null;
        var error = 0;
        // PrintWindow is a synchronous send to the owning thread; never block on a hung application.
        if (!ScreenNative.IsHungAppWindow(handle))
        {
            pixels = PrintInWindowDpiContext(handle, frame, visible, out error);
        }
        if (pixels is null)
        {
            WindowCaptureFellBack(logger, error);
            pixels = ScreenPixelCapture.CopyFromScreen(visible);
        }
        using (pixels)
        {
            return Encode(pixels, label, token);
        }
    }

    /// <summary>
    /// PrintWindow renders at the window's own DPI, so the bitmap is sized in the window's awareness context and the
    /// physical visible frame is mapped into it. DPI-virtualized windows therefore capture at their logical size.
    /// </summary>
    private static SKBitmap? PrintInWindowDpiContext(nint handle, ScreenRectangle physicalFrame,
        ScreenRectangle physicalVisible, out int error)
    {
        var context = ScreenNative.GetWindowDpiAwarenessContext(handle);
        if (context == 0)
        {
            throw new InvalidOperationException("The requested window no longer exists.");
        }
        var printError = 0;
        var pixels = DesktopEnumerator.RunInDpiContext(context, () =>
        {
            if (!ScreenNative.GetWindowRect(handle, out var rendered))
            {
                throw ScreenNative.Failure("Window bounds query");
            }
            var frame = DesktopEnumerator.ToRectangle(rendered);
            ScreenPixelCapture.EnsureCapturable(frame);
            var scaleX = (double)frame.Width / physicalFrame.Width;
            var scaleY = (double)frame.Height / physicalFrame.Height;
            var visible = new ScreenRectangle(
                frame.X + (int)Math.Round((physicalVisible.X - physicalFrame.X) * scaleX),
                frame.Y + (int)Math.Round((physicalVisible.Y - physicalFrame.Y) * scaleY),
                Math.Max(1, (int)Math.Round(physicalVisible.Width * scaleX)),
                Math.Max(1, (int)Math.Round(physicalVisible.Height * scaleY)));
            return ScreenPixelCapture.PrintWindow(handle, frame, visible, out printError);
        });
        error = printError;
        return pixels;
    }

    private CapturedScreenImage Encode(SKBitmap pixels, string label, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var encoded = ScreenImageEncoder.Encode(pixels, label, token);
        CaptureEncoded(logger, encoded.Image.Width, encoded.Image.Height, encoded.Image.Png.Length, encoded.Attempts);
        return encoded.Image;
    }

    private static ScreenRectangle Intersect(ScreenRectangle first, ScreenRectangle second)
    {
        var left = Math.Max(first.X, second.X);
        var top = Math.Max(first.Y, second.Y);
        var right = Math.Min(first.X + first.Width, second.X + second.Width);
        var bottom = Math.Min(first.Y + first.Height, second.Y + second.Height);
        return new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    private Task<T> RunAsync<T>(string operation, Func<CancellationToken, T> work, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            using var activity = ActivitySource.StartActivity(operation);
            activity?.SetStatus(ActivityStatusCode.Error);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = DesktopEnumerator.RunPerMonitorAware(() => work(cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
                activity?.SetStatus(ActivityStatusCode.Ok);
                return result;
            }
            catch (InvalidOperationException exception)
            {
                ScreenOperationFailed(logger, operation, exception.GetType().Name);
                throw;
            }
            catch (Exception exception) when (exception is not (OperationCanceledException or ArgumentException))
            {
                ScreenOperationFailed(logger, operation, exception.GetType().Name);
                throw new InvalidOperationException(
                    $"Native screen operation '{operation}' failed. Failure type: {exception.GetType().Name}", exception);
            }
        }, cancellationToken);
}
