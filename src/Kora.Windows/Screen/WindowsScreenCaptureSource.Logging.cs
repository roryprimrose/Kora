using Microsoft.Extensions.Logging;

namespace Kora.Windows.Screen;

public sealed partial class WindowsScreenCaptureSource
{
    [LoggerMessage(9401, LogLevel.Debug,
        "Screen capture encoded a {Width}x{Height} PNG of {ByteCount} bytes in {Attempts} attempt(s).")]
    private static partial void CaptureEncoded(ILogger logger, int width, int height, int byteCount, int attempts);

    [LoggerMessage(9402, LogLevel.Warning, "Screen operation {Operation} failed with {FailureType}; no content logged.")]
    private static partial void ScreenOperationFailed(ILogger logger, string operation, string failureType);

    [LoggerMessage(9403, LogLevel.Warning,
        "Restoring capture affinity failed for {FailedWindows} Kora window(s); they may remain hidden from screen capture.")]
    private static partial void CaptureAffinityRestoreFailed(ILogger logger, int failedWindows);

    [LoggerMessage(9404, LogLevel.Debug, "Window capture fell back to a screen copy; PrintWindow error {ErrorCode}.")]
    private static partial void WindowCaptureFellBack(ILogger logger, int errorCode);

    [LoggerMessage(9405, LogLevel.Debug, "Excluded {WindowCount} Kora window(s) from the monitor capture.")]
    private static partial void KoraWindowsExcluded(ILogger logger, int windowCount);
}
