using Microsoft.Extensions.Logging;

namespace Kora.Application.Configuration;

public sealed partial class SessionProviderProfileConfigurationService
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Exact session provider configuration is unconfirmed: {ExceptionType}")]
    private static partial void Failure(ILogger logger, string exceptionType);

    [LoggerMessage(EventId = 2, Level = LogLevel.Debug, Message = "Inert chat model suggestion recorded for original-user review.")]
    private static partial void SuggestionRecorded(ILogger logger);

    [LoggerMessage(EventId = 3, Level = LogLevel.Debug, Message = "Chat model suggestion refused: {Reason}")]
    private static partial void SuggestionRefused(ILogger logger, string reason);
}
