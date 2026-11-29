using System.Collections.Immutable;
using Kora.Core.Screen;

namespace Kora.Tools.UnitTests.Screen;

internal sealed class FakeScreenCaptureSource : IScreenCaptureSource
{
    public static readonly ImmutableArray<byte> Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01];

    public IReadOnlyList<DisplayMonitor> Monitors { get; set; } = [];
    public IReadOnlyList<CapturableWindow> Windows { get; set; } = [];
    public Exception? MonitorsFailure { get; set; }
    public Exception? WindowsFailure { get; set; }
    public Exception? CaptureFailure { get; set; }
    public List<(DisplayMonitor Monitor, string Label, bool IncludeKoraWindows)> MonitorCaptures { get; } = [];
    public List<(CapturableWindow Window, string Label)> WindowCaptures { get; } = [];

    public Task<IReadOnlyList<DisplayMonitor>> GetMonitorsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return MonitorsFailure is { } failure ? Task.FromException<IReadOnlyList<DisplayMonitor>>(failure) : Task.FromResult(Monitors);
    }

    public Task<IReadOnlyList<CapturableWindow>> GetWindowsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return WindowsFailure is { } failure ? Task.FromException<IReadOnlyList<CapturableWindow>>(failure) : Task.FromResult(Windows);
    }

    public Task<CapturedScreenImage> CaptureMonitorAsync(DisplayMonitor monitor, string label, bool includeKoraWindows,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (CaptureFailure is { } failure) { return Task.FromException<CapturedScreenImage>(failure); }
        MonitorCaptures.Add((monitor, label, includeKoraWindows));
        return Task.FromResult(new CapturedScreenImage(label, 1568, 882, Png.Add((byte)monitor.Number)));
    }

    public Task<CapturedScreenImage> CaptureWindowAsync(CapturableWindow window, string label, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (CaptureFailure is { } failure) { return Task.FromException<CapturedScreenImage>(failure); }
        WindowCaptures.Add((window, label));
        return Task.FromResult(new CapturedScreenImage(label, 800, 600, Png));
    }

    public static DisplayMonitor Monitor(int number, int x, int y = 0, bool primary = false) =>
        new(number, $@"\\.\DISPLAY{number}", new(x, y, 1920, 1080), primary, 150, 0);

    public static CapturableWindow Window(string application, string title, int zOrder, bool isKora = false) =>
        new(zOrder + 1000, title, application, application.ToLowerInvariant() + ".exe", zOrder + 1, new(0, 0, 800, 600), isKora, zOrder);
}
