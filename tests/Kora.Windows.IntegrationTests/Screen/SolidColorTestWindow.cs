using System.Runtime.InteropServices;

namespace Kora.Windows.IntegrationTests.Screen;

/// <summary>A topmost solid-magenta popup owned by the test process, pumped on its own thread.</summary>
internal sealed partial class SolidColorTestWindow : IDisposable
{
    public const nint PerMonitorAwareV2 = -4;
    public const nint Unaware = -1;
    private const uint Magenta = 0x00FF00FF;
    private const uint Popup = 0x80000000;
    private const uint Topmost = 0x8;
    private const int ShowNoActivate = 4;
    private const uint Quit = 0x12;
    private const uint TransitionsForceDisabled = 3;
    private const uint NoSize = 0x1;
    private const uint NoMove = 0x2;
    private const uint NoActivate = 0x10;
    private const uint ShowWindowFlag = 0x40;
    private readonly Thread thread;
    private readonly string className = $"KoraScreenTest_{Guid.NewGuid():N}";
    private readonly nint brush;
    private readonly nint module;
    private readonly TaskCompletionSource<nint> created = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private uint threadId;
    private bool disposed;

    private SolidColorTestWindow(int x, int y, int width, int height, nint dpiContext)
    {
        Title = $"Kora screen test {Guid.NewGuid():N}";
        module = GetModuleHandle(null);
        brush = CreateSolidBrush(Magenta);
        thread = new Thread(() => Pump(x, y, width, height, dpiContext, created)) { IsBackground = true, Name = "Screen test window" };
        thread.Start();
    }

    public nint Handle { get; private set; }
    public string Title { get; }

    public static async Task<SolidColorTestWindow> ShowAsync(nint dpiContext)
    {
        var window = new SolidColorTestWindow(100, 100, 480, 320, dpiContext);
        try
        {
            window.Handle = await window.created.Task;
        }
        catch
        {
            window.Dispose();
            throw;
        }
        for (var frame = 0; frame < 3; frame++)
        {
            _ = DwmFlush();
        }
        return window;
    }

    public uint DisplayAffinity => GetWindowDisplayAffinity(Handle, out var affinity)
        ? affinity
        : throw new InvalidOperationException("Display affinity query failed.");

    /// <summary>Whether this window is the visible top window at a physical desktop point.</summary>
    public bool OwnsPhysicalPoint(int x, int y) => WindowFromPhysicalPoint(new Point { X = x, Y = y }) == Handle;

    /// <summary>Reasserts topmost order without activation when another process's test window covered this one.</summary>
    public void RaiseToTop()
    {
        if (!SetWindowPos(Handle, -1, 0, 0, 0, 0, NoSize | NoMove | NoActivate | ShowWindowFlag))
        {
            throw new InvalidOperationException($"SetWindowPos failed: {Marshal.GetLastPInvokeError()}.");
        }
        for (var frame = 0; frame < 2; frame++)
        {
            _ = DwmFlush();
        }
    }

    public unsafe void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        PostThreadMessage(threadId, Quit, 0, 0);
        thread.Join();
        fixed (char* name = className)
        {
            UnregisterClass(name, module);
        }
        DeleteObject(brush);
    }

    private unsafe void Pump(int x, int y, int width, int height, nint dpiContext, TaskCompletionSource<nint> completion)
    {
        nint window = 0;
        try
        {
            threadId = GetCurrentThreadId();
            SetThreadDpiAwarenessContext(dpiContext);
            fixed (char* name = className)
            fixed (char* title = Title)
            {
                var windowClass = new WindowClass
                {
                    Procedure = NativeLibrary.GetExport(NativeLibrary.Load("user32.dll"), "DefWindowProcW"),
                    Instance = module,
                    Background = brush,
                    ClassName = name,
                };
                if (RegisterClass(ref windowClass) == 0)
                {
                    throw new InvalidOperationException($"RegisterClassW failed: {Marshal.GetLastPInvokeError()}.");
                }
                window = CreateWindowEx(Topmost, name, title, Popup, x, y, width, height, 0, 0, module, 0);
            }
            if (window == 0)
            {
                throw new InvalidOperationException($"CreateWindowExW failed: {Marshal.GetLastPInvokeError()}.");
            }
            var disabled = 1;
            _ = DwmSetWindowAttribute(window, TransitionsForceDisabled, &disabled, sizeof(int));
            ShowWindow(window, ShowNoActivate);
            UpdateWindow(window);
            completion.SetResult(window);
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
            return;
        }
        while (GetMessage(out var message, 0, 0, 0) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessage(ref message);
        }
        DestroyWindow(window);
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct WindowClass
    {
        public uint Style;
        public nint Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public char* MenuName;
        public char* ClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Value;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandle(string? name);
    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateSolidBrush(uint color);
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint value);
    [LibraryImport("user32.dll")]
    private static partial nint SetThreadDpiAwarenessContext(nint context);
    [LibraryImport("user32.dll", EntryPoint = "RegisterClassW", SetLastError = true)]
    private static partial ushort RegisterClass(ref WindowClass windowClass);
    [LibraryImport("user32.dll", EntryPoint = "UnregisterClassW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool UnregisterClass(char* name, nint instance);
    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true)]
    private static unsafe partial nint CreateWindowEx(uint extendedStyle, char* className, char* title, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateWindow(nint window);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);
    [LibraryImport("user32.dll", EntryPoint = "GetMessageW")]
    private static partial int GetMessage(out Message message, nint window, uint minimum, uint maximum);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TranslateMessage(ref Message message);
    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    private static partial nint DispatchMessage(ref Message message);
    [LibraryImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostThreadMessage(uint thread, uint message, nuint wParam, nint lParam);
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowDisplayAffinity(nint window, out uint affinity);
    [LibraryImport("dwmapi.dll")]
    private static unsafe partial int DwmSetWindowAttribute(nint window, uint attribute, void* value, uint size);
    [LibraryImport("dwmapi.dll")]
    private static partial int DwmFlush();
    [LibraryImport("user32.dll")]
    private static partial nint WindowFromPhysicalPoint(Point point);
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}
