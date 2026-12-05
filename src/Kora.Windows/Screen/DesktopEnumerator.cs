using System.Globalization;
using System.Runtime.InteropServices;

using Kora.Core.Screen;

namespace Kora.Windows.Screen;

/// <summary>Enumerates displays and top-level windows in physical pixels. Callers run inside <see cref="RunPerMonitorAware{T}"/>.</summary>
internal static unsafe class DesktopEnumerator
{
    private const string DevicePrefix = @"\\.\DISPLAY";
    private const int TitleBufferLength = 512;

    public static T RunPerMonitorAware<T>(Func<T> work) => RunInDpiContext(ScreenNative.PerMonitorAwareV2, work);

    /// <summary>Runs <paramref name="work"/> with the calling thread temporarily in <paramref name="context"/>.</summary>
    public static T RunInDpiContext<T>(nint context, Func<T> work)
    {
        var previous = ScreenNative.SetThreadDpiAwarenessContext(context);
        if (previous == 0)
        {
            throw new InvalidOperationException("The DPI awareness context could not be applied to the screen thread.");
        }
        try
        {
            return work();
        }
        finally
        {
            ScreenNative.SetThreadDpiAwarenessContext(previous);
        }
    }

    public static IReadOnlyList<NativeMonitor> Monitors()
    {
        var handles = new List<nint>();
        var state = GCHandle.Alloc(handles);
        try
        {
            if (!ScreenNative.EnumDisplayMonitors(0, 0, &CollectMonitor, GCHandle.ToIntPtr(state)))
            {
                throw ScreenNative.Failure("Display monitor enumeration");
            }
        }
        finally
        {
            state.Free();
        }
        var monitors = new SortedDictionary<int, NativeMonitor>();
        foreach (var handle in handles)
        {
            var monitor = Describe(handle);
            if (monitor is not null)
            {
                monitors.TryAdd(monitor.Monitor.Number, monitor);
            }
        }
        return [.. monitors.Values];
    }

    public static IReadOnlyList<nint> TopLevelWindows()
    {
        var handles = new List<nint>();
        var state = GCHandle.Alloc(handles);
        try
        {
            if (!ScreenNative.EnumWindows(&CollectWindow, GCHandle.ToIntPtr(state)))
            {
                throw ScreenNative.Failure("Top-level window enumeration");
            }
        }
        finally
        {
            state.Free();
        }
        return handles;
    }

    /// <summary>Visible, uncloaked, titled application windows in Z-order (0 = topmost).</summary>
    public static IReadOnlyList<NativeWindow> Windows(bool includeMinimized, ProcessIdentityCache identities,
        CancellationToken cancellationToken)
    {
        var windows = new List<NativeWindow>();
        var currentProcess = Environment.ProcessId;
        foreach (var handle in TopLevelWindows())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ScreenNative.IsWindowVisible(handle)
                || (ScreenNative.GetWindowLong(handle, ScreenNative.ExtendedStyleIndex) & ScreenNative.ToolWindowStyle) != 0
                || IsCloaked(handle))
            {
                continue;
            }
            var minimized = ScreenNative.IsIconic(handle);
            if (minimized && !includeMinimized)
            {
                continue;
            }
            var title = TitleOf(handle);
            var bounds = BoundsOf(handle);
            ScreenNative.GetWindowThreadProcessId(handle, out var processId);
            if (title.Length == 0 || bounds is not { IsEmpty: false } || processId == 0)
            {
                continue;
            }
            var id = (int)processId;
            windows.Add(new(handle, minimized, new CapturableWindow(handle, title, identities.ApplicationNameOf(id),
                identities.NameOf(id), id, bounds.Value, id == currentProcess, windows.Count)));
        }
        return windows;
    }

    public static ScreenRectangle? BoundsOf(nint window)
    {
        ScreenNative.NativeRect rect;
        if (ScreenNative.DwmGetWindowAttribute(window, ScreenNative.ExtendedFrameBoundsAttribute, &rect,
                (uint)sizeof(ScreenNative.NativeRect)) < 0
            && !ScreenNative.GetWindowRect(window, out rect))
        {
            return null;
        }
        return ToRectangle(rect);
    }

    public static ScreenRectangle ToRectangle(ScreenNative.NativeRect rect) =>
        new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);

    public static int? ProcessOf(nint window)
    {
        if (!ScreenNative.IsWindow(window))
        {
            return null;
        }
        ScreenNative.GetWindowThreadProcessId(window, out var processId);
        return processId == 0 ? null : (int)processId;
    }

    private static NativeMonitor? Describe(nint handle)
    {
        var info = new ScreenNative.MonitorInfo { Size = (uint)sizeof(ScreenNative.MonitorInfo) };
        if (!ScreenNative.GetMonitorInfo(handle, ref info))
        {
            throw ScreenNative.Failure("Display monitor query");
        }
        var device = new string(info.Device);
        if (!device.StartsWith(DevicePrefix, StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(device.AsSpan(DevicePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || number is < 1 or > DisplayMonitor.MaximumNumber)
        {
            return null;
        }
        var monitor = new DisplayMonitor(number, device, ToRectangle(info.Monitor),
            (info.Flags & ScreenNative.MonitorInfoPrimary) != 0, ScaleOf(handle), OrientationOf(device));
        return monitor.IsValid ? new(handle, monitor) : null;
    }

    private static int ScaleOf(nint monitor)
    {
        var result = ScreenNative.GetDpiForMonitor(monitor, ScreenNative.EffectiveDpi, out var dpi, out _);
        if (result < 0 || dpi == 0)
        {
            throw ScreenNative.Failure("Display scale query", result);
        }
        return (int)Math.Clamp(Math.Round(dpi * 100d / 96d), 100, 500);
    }

    private static int OrientationOf(string device)
    {
        var mode = new ScreenNative.DisplayMode { Size = (ushort)sizeof(ScreenNative.DisplayMode) };
        if (!ScreenNative.EnumDisplaySettingsEx(device, ScreenNative.EnumCurrentSettings, ref mode, 0))
        {
            return 0;
        }
        return mode.DisplayOrientation switch
        {
            1 => 90,
            2 => 180,
            3 => 270,
            _ => 0,
        };
    }

    private static bool IsCloaked(nint window)
    {
        uint cloaked = 0;
        return ScreenNative.DwmGetWindowAttribute(window, ScreenNative.CloakedAttribute, &cloaked, sizeof(uint)) >= 0
            && cloaked != 0;
    }

    private static string TitleOf(nint window)
    {
        var buffer = stackalloc char[TitleBufferLength];
        var length = ScreenNative.InternalGetWindowText(window, buffer, TitleBufferLength);
        return length <= 0 ? string.Empty : DisplayText.Clean(new string(buffer, 0, length), DisplayText.MaximumTitleLength);
    }

    [UnmanagedCallersOnly]
    private static int CollectMonitor(nint monitor, nint dc, nint clip, nint state)
    {
        ((List<nint>)GCHandle.FromIntPtr(state).Target!).Add(monitor);
        return 1;
    }

    [UnmanagedCallersOnly]
    private static int CollectWindow(nint window, nint state)
    {
        ((List<nint>)GCHandle.FromIntPtr(state).Target!).Add(window);
        return 1;
    }

    public sealed record NativeMonitor(nint Handle, DisplayMonitor Monitor);

    public sealed record NativeWindow(nint Handle, bool IsMinimized, CapturableWindow Window);
}
