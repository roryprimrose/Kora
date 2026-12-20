using AwesomeAssertions;

using Kora.Core.Screen;
using Kora.Windows.Screen;

using Microsoft.Extensions.Logging.Abstractions;

using SkiaSharp;

namespace Kora.Windows.IntegrationTests.Screen;

public sealed class WindowsScreenCaptureSourceTests
{
    private readonly WindowsScreenCaptureSource source = new(NullLogger<WindowsScreenCaptureSource>.Instance);

    [Fact(Explicit = true)]
    public async Task EnumeratesNumberedMonitorsWithOnePrimaryAtTheOrigin()
    {
        var monitors = await RequireMonitorsAsync();

        monitors.Should().OnlyContain(monitor => monitor.IsValid);
        monitors.Select(monitor => monitor.Number).Should().OnlyHaveUniqueItems().And.BeInAscendingOrder();
        monitors.Should().OnlyContain(monitor =>
            string.Equals(monitor.DeviceName, @"\\.\DISPLAY" + monitor.Number, StringComparison.OrdinalIgnoreCase));
        var primary = monitors.Should().ContainSingle(monitor => monitor.IsPrimary).Subject;
        primary.Bounds.X.Should().Be(0);
        primary.Bounds.Y.Should().Be(0);
    }

    [Fact(Explicit = true)]
    public async Task CapturesThePrimaryMonitorAsABoundedPngAndExcludesKoraWindowsUntilRestored()
    {
        var primary = (await RequireMonitorsAsync()).Single(monitor => monitor.IsPrimary);
        using var window = await SolidColorTestWindow.ShowAsync(SolidColorTestWindow.PerMonitorAwareV2);
        var bounds = (await FindAsync(window)).Bounds;

        // Parallel UI partitions can briefly cover this window; only a capture taken while it verifiably owns the sampled
        // point proves inclusion. Exhausting the bounded attempts fails rather than skipping the assertion.
        CapturedScreenImage? included = null;
        for (var attempt = 0; attempt < 5 && included is null; attempt++)
        {
            window.RaiseToTop();
            if (!window.OwnsPhysicalPoint(bounds.CenterX, bounds.CenterY)) { continue; }
            var candidate = await source.CaptureMonitorAsync(primary, "Monitor 1", true, TestContext.Current.CancellationToken);
            if (window.OwnsPhysicalPoint(bounds.CenterX, bounds.CenterY)) { included = candidate; }
        }
        included.Should().NotBeNull("the test window must own the sampled point for at least one inclusive capture");
        var excluded = await source.CaptureMonitorAsync(primary, "Monitor 1", false, TestContext.Current.CancellationToken);

        foreach (var image in new[] { included!, excluded })
        {
            image.Label.Should().Be("Monitor 1");
            Math.Max(image.Width, image.Height).Should().BeLessThanOrEqualTo(ScreenImageBounds.MaximumLongEdge);
            image.Png.Length.Should().BeLessThanOrEqualTo(ScreenImageBounds.MaximumPngBytes);
            ((double)image.Width / image.Height).Should().BeApproximately(
                (double)primary.Bounds.Width / primary.Bounds.Height, 0.01);
        }
        IsMagenta(Sample(included!, primary.Bounds, bounds.CenterX, bounds.CenterY)).Should().BeTrue();
        IsMagenta(Sample(excluded, primary.Bounds, bounds.CenterX, bounds.CenterY)).Should().BeFalse();
        window.DisplayAffinity.Should().Be(0u, "the temporary capture exclusion must be restored");
    }

    [Fact(Explicit = true)]
    public async Task ListsCapturableWindowsInStrictZOrderWithSanitizedIdentity()
    {
        await RequireMonitorsAsync();
        using var window = await SolidColorTestWindow.ShowAsync(SolidColorTestWindow.PerMonitorAwareV2);

        var windows = await source.GetWindowsAsync(TestContext.Current.CancellationToken);

        windows.Select(candidate => candidate.ZOrder).Should().Equal(Enumerable.Range(0, windows.Count));
        windows.Should().OnlyContain(candidate => !candidate.Bounds.IsEmpty && candidate.Title.Length > 0
            && candidate.Title.Length <= 256 && !candidate.Title.Any(char.IsControl)
            && candidate.ProcessName.Length > 0 && candidate.ApplicationName.Length > 0);
        windows.Select(candidate => candidate.Handle).Should().OnlyHaveUniqueItems();
        var own = windows.Should().ContainSingle(candidate => string.Equals(candidate.Title, window.Title, StringComparison.Ordinal)).Subject;
        own.IsKora.Should().BeTrue();
        own.ProcessId.Should().Be(Environment.ProcessId);
        own.Handle.Should().Be(window.Handle);
        own.ZOrder.Should().BeLessThan(windows.Where(candidate => !candidate.IsKora).Select(candidate => candidate.ZOrder)
            .DefaultIfEmpty(int.MaxValue).Min(), "the topmost test window precedes ordinary application windows");
        windows.Where(candidate => candidate.ProcessId != Environment.ProcessId)
            .Should().OnlyContain(candidate => !candidate.IsKora);
    }

    [Theory(Explicit = true)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CapturesAWindowAtItsRenderedSize(bool perMonitorAware)
    {
        await RequireMonitorsAsync();
        using var window = await SolidColorTestWindow.ShowAsync(perMonitorAware
            ? SolidColorTestWindow.PerMonitorAwareV2
            : SolidColorTestWindow.Unaware);
        var target = await FindAsync(window);

        var image = await source.CaptureWindowAsync(target, "Window: test", TestContext.Current.CancellationToken);

        using var decoded = SKBitmap.Decode(image.Png.AsSpan());
        decoded.Width.Should().Be(image.Width);
        decoded.Height.Should().Be(image.Height);
        if (perMonitorAware)
        {
            image.Width.Should().Be(target.Bounds.Width);
            image.Height.Should().Be(target.Bounds.Height);
        }
        else
        {
            ((double)image.Width / image.Height).Should().BeApproximately(480d / 320d, 0.02);
        }
        foreach (var (x, y) in new[] { (0, 0), (image.Width - 1, 0), (0, image.Height - 1),
                     (image.Width - 1, image.Height - 1), (image.Width / 2, image.Height / 2) })
        {
            IsMagenta(decoded.GetPixel(x, y)).Should().BeTrue($"pixel ({x}, {y}) is inside the solid window");
        }
    }

    [Fact(Explicit = true)]
    public async Task RejectsAWindowThatNoLongerExists()
    {
        await RequireMonitorsAsync();
        CapturableWindow target;
        using (var window = await SolidColorTestWindow.ShowAsync(SolidColorTestWindow.PerMonitorAwareV2))
        {
            target = await FindAsync(window);
        }

        var capture = () => source.CaptureWindowAsync(target, "Window: test", TestContext.Current.CancellationToken);

        await capture.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no longer exists*");
    }

    [Fact]
    public async Task HonoursCancellationBeforeNativeWork()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var monitors = () => source.GetMonitorsAsync(cancelled.Token);

        await monitors.Should().ThrowAsync<OperationCanceledException>();
    }

    private async Task<IReadOnlyList<DisplayMonitor>> RequireMonitorsAsync()
    {
        var monitors = await source.GetMonitorsAsync(TestContext.Current.CancellationToken);
        if (monitors.Count == 0)
        {
            Assert.Skip("No interactive display monitors are attached to this session.");
        }
        return monitors;
    }

    private async Task<CapturableWindow> FindAsync(SolidColorTestWindow window) =>
        (await source.GetWindowsAsync(TestContext.Current.CancellationToken)).Single(candidate => string.Equals(candidate.Title, window.Title, StringComparison.Ordinal));

    private static SKColor Sample(CapturedScreenImage image, ScreenRectangle monitor, int x, int y)
    {
        using var decoded = SKBitmap.Decode(image.Png.AsSpan());
        decoded.Width.Should().Be(image.Width);
        decoded.Height.Should().Be(image.Height);
        return decoded.GetPixel((int)((long)(x - monitor.X) * image.Width / monitor.Width),
            (int)((long)(y - monitor.Y) * image.Height / monitor.Height));
    }

    private static bool IsMagenta(SKColor color) => color is { Red: > 220, Green: < 40, Blue: > 220 };
}
