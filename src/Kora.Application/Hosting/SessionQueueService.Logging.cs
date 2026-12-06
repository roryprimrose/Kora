using Microsoft.Extensions.Logging;

namespace Kora.Application.Hosting;

public sealed partial class SessionQueueService
{
    [LoggerMessage(184, LogLevel.Error, "Deterministic session queue failed; exception type {ExceptionType}.")]
    private static partial void Failure(ILogger logger, string exceptionType);

    [LoggerMessage(185, LogLevel.Warning, "Exit or work stop could not review queued work; reason {Reason}.")]
    private static partial void LifecycleReviewRefused(ILogger logger, string reason);
}
