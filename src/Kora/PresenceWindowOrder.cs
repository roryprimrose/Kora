using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Platform;
using Avalonia.Threading;

using Kora.Controls;
using Kora.Windows.Presentation;

namespace Kora;

internal sealed class PresenceWindowOrder : IDisposable
{
    private readonly Window host;
    private readonly PresenceControl source;
    private readonly NativePresenceHost? renderer;
    private readonly Func<nint, WindowsPresenceWindowOrder.WindowPair?> capture;
    private readonly Action<Exception> reportFailure;
    private readonly IPlatform platform;
    private readonly Dictionary<Window, Win32Properties.CustomWndProcHookCallback> hooks = [];
    private readonly IDisposable? windowOpens;
    private WindowsPresenceWindowOrder.WindowPair? observed;
    private long generation;
    private bool pending;
    private bool applying;
    private bool repeat;
    private bool failed;
    private bool disposed;
    private int refreshPending;

    internal PresenceWindowOrder(Window host, PresenceControl source, NativePresenceHost? renderer,
        Func<nint, WindowsPresenceWindowOrder.WindowPair?> capture, Action<Exception> reportFailure,
        IPlatform? platform = null, IEnumerable<Window>? existingWindows = null)
    {
        this.host = host;
        this.source = source;
        this.renderer = renderer;
        this.capture = capture;
        this.reportFailure = reportFailure;
        this.platform = platform ?? new NativePlatform();
        if (!this.platform.Supports(host)) { return; }
        try
        {
            source.FrameReady += OnPresentationChanged;
            source.PropertyChanged += OnSourceChanged;
            if (renderer is not null) { renderer.PresentationChanged += OnPresentationChanged; }
            windowOpens = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                Track(window);
                QueueRepair();
            });
            Track(host);
            foreach (var window in existingWindows ?? OpenWindows()) { Track(window); }
            RefreshPresentation();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static Window[] OpenWindows() =>
        Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.Windows.ToArray() : [];

    private void Track(Window window)
    {
        if (disposed || hooks.ContainsKey(window) || !platform.Supports(window)) { return; }
        nint OnMessage(nint hwnd, uint message, nint wparam, nint lparam, ref bool handled)
        {
            if (!disposed && !failed && hooks.ContainsKey(window)
                && !(applying && ReferenceEquals(window, host))
                && WindowsPresenceWindowOrder.IsOrderingMessage(message, wparam, lparam))
            {
                QueueRepair();
            }
            return 0;
        }
        hooks.Add(window, OnMessage);
        platform.AddHook(window, OnMessage);
        window.PropertyChanged += OnWindowChanged;
        window.Activated += OnWindowActivated;
        window.ScalingChanged += OnWindowScalingChanged;
        window.Closed += OnWindowClosed;
    }

    private void Untrack(Window window)
    {
        if (!hooks.Remove(window, out var hook)) { return; }
        window.PropertyChanged -= OnWindowChanged;
        window.Activated -= OnWindowActivated;
        window.ScalingChanged -= OnWindowScalingChanged;
        window.Closed -= OnWindowClosed;
        platform.RemoveHook(window, hook);
    }

    private void OnWindowClosed(object? sender, EventArgs args)
    {
        if (sender is not Window window) { return; }
        if (ReferenceEquals(window, host)) { Dispose(); }
        else { Untrack(window); QueueRepair(); }
    }

    private void OnWindowActivated(object? sender, EventArgs args) => QueueRepair();
    private void OnWindowScalingChanged(object? sender, EventArgs args) => QueueRepair();

    private void OnWindowChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (ReferenceEquals(sender, host))
        {
            if (args.Property == Visual.IsVisibleProperty || args.Property == Visual.OpacityProperty
                || args.Property == Window.WindowStateProperty)
            {
                RefreshPresentation();
            }
        }
        if (args.Property == Window.TopmostProperty || args.Property == Visual.IsVisibleProperty
            || args.Property == Window.WindowStateProperty)
        {
            QueueRepair();
        }
    }

    private void OnPresentationChanged(object? sender, EventArgs args) => RefreshPresentation();

    private void OnSourceChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == PresenceControl.IsPresentationEligibleProperty
            || args.Property == PresenceControl.IsPresenceVisibleProperty
            || args.Property == Visual.IsVisibleProperty || args.Property == Visual.OpacityProperty)
        {
            RefreshPresentation();
        }
    }

    internal void RefreshPresentation()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            if (Interlocked.Exchange(ref refreshPending, 1) == 0)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    Interlocked.Exchange(ref refreshPending, 0);
                    RefreshPresentation();
                }, DispatcherPriority.Background);
            }
            return;
        }
        var previous = generation;
        if (CaptureCurrent() is not null && previous != generation) { QueueRepair(); }
    }

    private WindowsPresenceWindowOrder.WindowPair? CaptureCurrent()
    {
        if (disposed || !hooks.ContainsKey(host)) { return null; }
        var current = capture(platform.GetHandle(host));
        if (current != observed)
        {
            observed = current;
            generation++;
            failed = false;
        }
        return !failed && current is { } pair ? pair with { Generation = generation } : null;
    }

    private void QueueRepair()
    {
        if (disposed || failed || !hooks.ContainsKey(host)) { return; }
        if (applying) { repeat = true; return; }
        if (pending) { return; }
        pending = true;
        Dispatcher.UIThread.Post(Apply, DispatcherPriority.Background);
    }

    private void Apply()
    {
        pending = false;
        if (disposed || failed) { return; }
        applying = true;
        try { platform.Restore(CaptureCurrent); }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            failed = true;
            reportFailure(exception);
        }
        finally
        {
            applying = false;
            if (repeat)
            {
                repeat = false;
                QueueRepair();
            }
        }
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        generation++;
        observed = null;
        windowOpens?.Dispose();
        source.FrameReady -= OnPresentationChanged;
        source.PropertyChanged -= OnSourceChanged;
        if (renderer is not null) { renderer.PresentationChanged -= OnPresentationChanged; }
        foreach (var window in hooks.Keys.ToArray()) { Untrack(window); }
    }

    internal interface IPlatform
    {
        bool Supports(Window window);
        nint GetHandle(Window window);
        void AddHook(Window window, Win32Properties.CustomWndProcHookCallback hook);
        void RemoveHook(Window window, Win32Properties.CustomWndProcHookCallback hook);
        void Restore(Func<WindowsPresenceWindowOrder.WindowPair?> captureCurrent);
    }

    private sealed class NativePlatform : IPlatform
    {
        private readonly WindowsPresenceWindowOrder order = new();
        public bool Supports(Window window) => window.PlatformImpl is IWin32OptionsTopLevelImpl;
        public nint GetHandle(Window window) => window.TryGetPlatformHandle()?.Handle ?? 0;
        public void AddHook(Window window, Win32Properties.CustomWndProcHookCallback hook) =>
            Win32Properties.AddWndProcHookCallback(window, hook);
        public void RemoveHook(Window window, Win32Properties.CustomWndProcHookCallback hook) =>
            Win32Properties.RemoveWndProcHookCallback(window, hook);
        public void Restore(Func<WindowsPresenceWindowOrder.WindowPair?> captureCurrent) => order.Restore(captureCurrent);
    }
}
