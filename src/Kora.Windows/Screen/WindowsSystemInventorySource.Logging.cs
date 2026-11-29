using Microsoft.Extensions.Logging;

namespace Kora.Windows.Screen;

public sealed partial class WindowsSystemInventorySource
{
    [LoggerMessage(9411, LogLevel.Warning, "System inventory {Operation} failed with {FailureType}; no content logged.")]
    private static partial void InventoryFailed(ILogger logger, string operation, string failureType);

    [LoggerMessage(9412, LogLevel.Debug,
        "System inventory {Operation} returned {RecordCount} record(s); {UnavailableCount} had unavailable details.")]
    private static partial void InventoryCompleted(ILogger logger, string operation, int recordCount, int unavailableCount);
}
