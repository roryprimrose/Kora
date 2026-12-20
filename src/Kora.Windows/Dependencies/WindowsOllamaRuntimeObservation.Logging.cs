using Microsoft.Extensions.Logging;

namespace Kora.Windows.Dependencies;

public sealed partial class WindowsOllamaRuntimeObservation
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information,
        Message = "On-device runtime observation unavailable: {Reason}. Start the installed Ollama runtime, then try again.")]
    private static partial void ObservationUnavailable(ILogger logger, string reason);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information,
        Message = "On-device runtime verification failed at {Stage} (native error {NativeError}).")]
    private static partial void ProcessVerificationFailed(ILogger logger, WindowsOllamaToolProcessObservation.Check stage, int nativeError);
}
