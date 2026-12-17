using Microsoft.Extensions.Logging;

namespace Kora.Application.Hosting;

public sealed partial class DeferredStartupRetention
{
    [LoggerMessage(1, LogLevel.Error, "Deferred startup retention step {RetentionStep} failed; later steps still run and the next launch retries.")]
    private static partial void StepFailed(ILogger logger, Exception exception, DeferredStartupRetentionStep retentionStep);

    [LoggerMessage(2, LogLevel.Information, "Deferred startup retention stopped at step {RetentionStep} because Kora is shutting down.")]
    private static partial void Cancelled(ILogger logger, DeferredStartupRetentionStep retentionStep);
}
