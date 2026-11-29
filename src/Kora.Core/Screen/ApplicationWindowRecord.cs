namespace Kora.Core.Screen;

/// <summary>A windowed application: one record per visible top-level window.</summary>
public sealed record ApplicationWindowRecord(string ApplicationName, string ProcessName, int ProcessId, string Title,
    int? MonitorNumber, bool IsForeground);
