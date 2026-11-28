namespace Kora.Core.Screen;

/// <summary>A visible top-level window. <see cref="Handle"/> is an opaque host value, never model input.</summary>
public sealed record CapturableWindow(long Handle, string Title, string ApplicationName, string ProcessName,
    int ProcessId, ScreenRectangle Bounds, bool IsKora, int ZOrder);
