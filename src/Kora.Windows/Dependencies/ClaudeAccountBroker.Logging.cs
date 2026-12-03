using Microsoft.Extensions.Logging;

namespace Kora.Windows.Dependencies;

public sealed partial class ClaudeAccountBroker
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Claude account setup failed ({FailureType}).")]
    private static partial void SetupFailed(ILogger logger, string failureType);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The saved Claude sign-in could not be used ({FailureType}); automatic use pauses briefly.")]
    private static partial void StoredUseFailed(ILogger logger, string failureType);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Anthropic rejected the saved Claude credential; it was removed and sign-in is required.")]
    private static partial void CredentialRejected(ILogger logger);
}
