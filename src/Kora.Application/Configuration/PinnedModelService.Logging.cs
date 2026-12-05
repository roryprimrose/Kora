using Microsoft.Extensions.Logging;

namespace Kora.Application.Configuration;

public sealed partial class PinnedModelService
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Pinned models are unreadable: {FailureType}")]
    private static partial void Unreadable(ILogger logger, string failureType);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Pinned models were not saved: {FailureType}")]
    private static partial void NotSaved(ILogger logger, string failureType);
}
