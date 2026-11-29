using System.Collections.Immutable;
using Kora.Core.Screen;
using Kora.Core.Tools;

namespace Kora.Tools.Screen;

/// <summary>Captures every monitor, one selected monitor or the best-matching window as labelled PNG images.</summary>
public sealed class ScreenCapture(IScreenCaptureSource source)
{
    public const string AllMonitorsTarget = "all monitors";
    public const string WindowTarget = "window";
    public const string MonitorNotFoundReason = "monitor-not-found";
    public const string MonitorAmbiguousReason = "monitor-position-ambiguous";
    public const string WindowNotFoundReason = "window-not-found";

    public async Task<CapabilityReply> ExecuteAsync(ScreenCaptureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            return request.Scope == ScreenCaptureScope.Window
                ? await CaptureWindowAsync(request, cancellationToken).ConfigureAwait(false)
                : await CaptureMonitorsAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException) { return new(CapabilityOutcome.Unavailable, ScreenMonitors.UnavailableReason); }
    }

    private async Task<CapabilityReply> CaptureMonitorsAsync(ScreenCaptureRequest request, CancellationToken cancellationToken)
    {
        var monitors = await ScreenMonitors.ReadAsync(source, cancellationToken).ConfigureAwait(false);
        if (monitors.Count == 0) { return new(CapabilityOutcome.Unavailable, ScreenMonitors.NoMonitorsReason); }
        if (request.Scope == ScreenCaptureScope.AllMonitors)
        {
            var images = ImmutableArray.CreateBuilder<CapturedScreenImage>();
            foreach (var monitor in monitors.Take(ScreenImageBounds.MaximumImagesPerCapture))
            {
                images.Add(await source.CaptureMonitorAsync(monitor, MonitorSelection.Describe(monitor, monitors),
                    request.IncludeKoraWindows, cancellationToken).ConfigureAwait(false));
            }
            return Captured(AllMonitorsTarget, images.ToImmutable());
        }
        var (outcome, selected) = MonitorSelection.Resolve(monitors,
            request.Monitor ?? throw new ArgumentException("A monitor capture requires a selector.", nameof(request)));
        if (outcome == MonitorResolution.Ambiguous) { return new(CapabilityOutcome.Unavailable, MonitorAmbiguousReason); }
        if (selected is null) { return new(CapabilityOutcome.Unavailable, MonitorNotFoundReason); }
        var label = MonitorSelection.Describe(selected, monitors);
        var image = await source.CaptureMonitorAsync(selected, label, request.IncludeKoraWindows, cancellationToken)
            .ConfigureAwait(false);
        return Captured(label, [image]);
    }

    private async Task<CapabilityReply> CaptureWindowAsync(ScreenCaptureRequest request, CancellationToken cancellationToken)
    {
        var windows = await source.GetWindowsAsync(cancellationToken).ConfigureAwait(false);
        var window = WindowMatcher.Find(windows,
            request.Window ?? throw new ArgumentException("A window capture requires a query.", nameof(request)),
            request.IncludeKoraWindows);
        if (window is null) { return new(CapabilityOutcome.Unavailable, WindowNotFoundReason); }
        var label = ScreenText.Bound($"Window: {window.ApplicationName} - {window.Title}", CapturedScreenImage.MaximumLabelLength);
        var image = await source.CaptureWindowAsync(window, label, cancellationToken).ConfigureAwait(false);
        return Captured(WindowTarget, [image]);
    }

    private static CapabilityReply Captured(string target, ImmutableArray<CapturedScreenImage> images) =>
        new(CapabilityOutcome.Succeeded, ScreenTools.CaptureReason, Screen: new(Capture: new(target,
            [.. images.Select((image, index) => new ScreenCaptureItem(index, image.Label, image.Width, image.Height, image.Digest))])))
        { Images = images };
}
