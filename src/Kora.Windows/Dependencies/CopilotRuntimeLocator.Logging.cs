using Microsoft.Extensions.Logging;

namespace Kora.Windows.Dependencies;

public sealed partial class CopilotRuntimeLocator
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "A discovered Copilot runtime was not admitted ({FailureType}).")]
    private static partial void RuntimeRejected(ILogger logger, string failureType);
}
