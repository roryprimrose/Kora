using Microsoft.Extensions.Logging;

namespace Kora.Application.Voice;

public sealed partial class HandsFreeVoiceRecognitionService
{
    [LoggerMessage(1, LogLevel.Information, "Hands-free voice state changed to {State}.")]
    private static partial void LifecycleStateChanged(ILogger logger, HandsFreeVoiceState state);

    [LoggerMessage(2, LogLevel.Error, "Hands-free voice failed with {FailureKind}; explicit recovery required.")]
    private static partial void LifecycleFailed(ILogger logger, string? failureKind);

    [LoggerMessage(3, LogLevel.Information, "Wake word detected.")]
    private static partial void WakeDetected(ILogger logger);

    [LoggerMessage(4, LogLevel.Information,
        "Wake command captured {ElapsedMilliseconds} ms after the wake word; recognizer confidence {Confidence}.")]
    private static partial void WakeCommandCaptured(ILogger logger, long elapsedMilliseconds, float confidence);

    [LoggerMessage(5, LogLevel.Information,
        "Wake word detected but no command followed within {ElapsedMilliseconds} ms; this may be a false wake.")]
    private static partial void WakeWithoutCommand(ILogger logger, long elapsedMilliseconds);
}
