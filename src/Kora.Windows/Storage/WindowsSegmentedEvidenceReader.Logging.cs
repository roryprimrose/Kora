using Kora.Core.Diagnostics;

using Microsoft.Extensions.Logging;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSegmentedEvidenceReader
{
    [LoggerMessage(216, LogLevel.Error,
        "Segmented evidence read failed during {Phase}; SQLite code {SqliteCode}, extended code {SqliteExtendedCode}.")]
    private static partial void ReadFailed(ILogger logger, ReadPhase phase, int sqliteCode, int sqliteExtendedCode);

    [LoggerMessage(217, LogLevel.Warning,
        "A Logs segment validation was interrupted before scanning. Kora retried validation once.")]
    private static partial void ValidationRetried(ILogger logger);

    [LoggerMessage(218, LogLevel.Error,
        "Segmented evidence validation interrupted for {Source}; integrity check retry: {RetryState}.")]
    private static partial void ValidationInterrupted(ILogger logger, EvidenceSource source, IntegrityRetryState retryState);
}
