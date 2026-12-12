using Microsoft.Extensions.Logging;

namespace Kora;

internal static partial class DesktopLog
{
    [LoggerMessage(300, LogLevel.Debug, "{Operation}.")]
    public static partial void Debug(ILogger logger, string operation);

    [LoggerMessage(301, LogLevel.Information, "{Operation}.")]
    public static partial void Information(ILogger logger, string operation);

    [LoggerMessage(302, LogLevel.Error, "{Operation} failed.")]
    public static partial void Error(ILogger logger, Exception exception, string operation);

    [LoggerMessage(303, LogLevel.Information, "Authoritative audit retention removed {Removed} records; due backlog {HasDueBacklog}; reference hold {ReferenceHeld}.")]
    public static partial void AuditRetentionCompleted(ILogger logger, int removed, bool hasDueBacklog, bool referenceHeld);

    [LoggerMessage(304, LogLevel.Information, "Startup checkpoint {StartupPhase}: {PhaseMilliseconds} ms since preceding checkpoint; {SinceManagedEntryMilliseconds} ms since managed entry.")]
    public static partial void StartupPhaseTiming(ILogger logger, StartupPhase startupPhase,
        double phaseMilliseconds, double sinceManagedEntryMilliseconds);
}
