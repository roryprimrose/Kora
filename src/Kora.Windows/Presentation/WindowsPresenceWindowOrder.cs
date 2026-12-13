using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Kora.Windows.Presentation;

public sealed partial class WindowsPresenceWindowOrder
{
    private const uint NoSize = 0x0001;
    private const uint NoMove = 0x0002;
    private const uint NoZOrder = 0x0004;
    private const uint NoActivate = 0x0010;
    private const uint ShowWindowFlag = 0x0040;
    private const uint NoOwnerZOrder = 0x0200;
    private readonly INative native;

    public WindowsPresenceWindowOrder() : this(new Native()) { }

    internal WindowsPresenceWindowOrder(INative native) => this.native = native;

    [StructLayout(LayoutKind.Auto)]
    public readonly record struct WindowPair(nint Host, nint Drawing, long Generation);

    public void Restore(Func<WindowPair?> captureCurrent)
    {
        ArgumentNullException.ThrowIfNull(captureCurrent);
        if (captureCurrent() is not { Host: not 0, Drawing: not 0 } pair
            || !Validate(pair) || captureCurrent() != pair)
        {
            return;
        }

        Raise(pair.Host);

        // SetWindowPos dispatches messages synchronously: the first call can retire either window.
        if (captureCurrent() != pair || !Validate(pair) || captureCurrent() != pair)
        {
            return;
        }
        Raise(pair.Drawing);
    }

    private void Raise(nint window)
    {
        if (native.Position(window, -1, NoSize | NoMove | NoActivate | NoOwnerZOrder, out var error)) { return; }
        if (error == 0)
        {
            throw new InvalidOperationException("Windows could not confirm the presence window order.");
        }
        throw new Win32Exception(error, "Restoring the presence window order");
    }

    public static bool IsOrderingMessage(uint message, nint wparam, nint lparam)
    {
        if (message == 0x0006) { return (wparam & 0xFFFF) != 0; }
        if (message == 0x0018) { return wparam != 0; }
        if (message != 0x0047 || lparam == 0) { return false; }
        var position = Marshal.PtrToStructure<WindowPosition>(lparam);
        return (position.Flags & NoZOrder) == 0 || (position.Flags & ShowWindowFlag) != 0;
    }

    private bool Validate(WindowPair pair)
    {
        if (pair.Host == pair.Drawing)
        {
            throw new InvalidOperationException("The presence drawing window must be separate from its host.");
        }
        var host = native.Inspect(pair.Host);
        var drawing = native.Inspect(pair.Drawing);
        if (!host.Exists || !drawing.Exists)
        {
            throw new InvalidOperationException("The current presence window pair is no longer available.");
        }
        var thread = native.CurrentThreadId;
        if (host.ProcessId != Environment.ProcessId || drawing.ProcessId != Environment.ProcessId
            || host.ThreadId != thread || drawing.ThreadId != thread
            || host.Root != pair.Host || drawing.Root != pair.Drawing || drawing.Owner != pair.Host)
        {
            throw new InvalidOperationException("The presence window pair no longer belongs to its current UI owner.");
        }
        return host.Visible && drawing.Visible && !host.Minimized && !drawing.Minimized;
    }

    internal readonly record struct WindowState(bool Exists, bool Visible, bool Minimized,
        uint ProcessId, uint ThreadId, nint Root, nint Owner);

    internal interface INative
    {
        uint CurrentThreadId { get; }
        WindowState Inspect(nint window);
        bool Position(nint window, nint after, uint flags, out int error);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WindowPosition
    {
        public nint Window;
        public nint After;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public uint Flags;
    }

    private sealed class Native : INative
    {
        public uint CurrentThreadId => GetCurrentThreadId();

        public WindowState Inspect(nint window)
        {
            if (!IsWindow(window)) { return default; }
            var thread = GetWindowThreadProcessId(window, out var process);
            return new(true, IsWindowVisible(window), IsIconic(window), process, thread,
                GetAncestor(window, 2), GetWindow(window, 4));
        }

        public bool Position(nint window, nint after, uint flags, out int error)
        {
            var positioned = SetWindowPos(window, after, 0, 0, 0, 0, flags);
            error = positioned ? 0 : Marshal.GetLastPInvokeError();
            return positioned;
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);
    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint window, uint flags);
    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint command);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindow(nint window);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
