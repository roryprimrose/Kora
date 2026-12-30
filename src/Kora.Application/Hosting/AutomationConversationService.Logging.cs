using Microsoft.Extensions.Logging;

namespace Kora.Application.Hosting;

public sealed partial class AutomationConversationService
{
    [LoggerMessage(1, LogLevel.Information, "Handled transient session management request: {Accepted}")]
    private static partial void Handled(ILogger logger, bool accepted);

    [LoggerMessage(2, LogLevel.Warning, "Transient session management could not be confirmed: {ExceptionType}")]
    private static partial void Failed(ILogger logger, string exceptionType);
}
