using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class ConversationScreenshotGallery
{
    [LoggerMessage(7330, LogLevel.Warning, "Retained session screenshot thumbnails unavailable; exception type {ExceptionType}.")]
    private static partial void Unavailable(ILogger logger, string exceptionType);
}
