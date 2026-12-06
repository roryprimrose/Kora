using Microsoft.Extensions.Logging;

namespace Kora.Windows.Dependencies;

public sealed partial class WindowsOllamaRuntimeResolver
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information,
        Message = "Local model runtime unavailable: {Reason}. Check the running runtime and the selected installed model; no fallback.")]
    private static partial void Unavailable(ILogger logger, string reason);
}
