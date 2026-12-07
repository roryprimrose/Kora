using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class BundledFixedActionController
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Governed bundled action or required terminal evidence failed")]
    private static partial void Failed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Windows rejected the governed request with native error {NativeError}")]
    private static partial void NativeRequestFailed(ILogger logger, int nativeError);
}