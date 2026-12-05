namespace Kora.Core.Screen;

/// <summary>Basic process detail. No command line, executable path or user name.</summary>
public sealed record ProcessRecord(string Name, int ProcessId, string? Description, string? WindowTitle,
    long WorkingSetMegabytes, DateTimeOffset? StartedAt);
