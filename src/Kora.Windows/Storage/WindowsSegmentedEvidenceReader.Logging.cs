using Microsoft.Extensions.Logging;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSegmentedEvidenceReader
{
    [LoggerMessage(216, LogLevel.Error,
        "Segmented evidence read failed during {Phase}; SQLite code {SqliteCode}, extended code {SqliteExtendedCode}.")]
    private static partial void ReadFailed(ILogger logger, ReadPhase phase, int sqliteCode, int sqliteExtendedCode);
}
