using Microsoft.Extensions.Logging;

namespace Kora.Windows.Dependencies;

public sealed partial class WindowsOllamaModelSource
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information,
        Message = "On-device models unavailable: {Reason}. Start Ollama and install a model, then try again.")]
    private static partial void ModelUnavailable(ILogger logger, string reason);
}
