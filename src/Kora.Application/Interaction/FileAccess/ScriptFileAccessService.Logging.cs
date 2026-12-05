using Microsoft.Extensions.Logging;

namespace Kora.Application.Interaction.FileAccess;

public sealed partial class ScriptFileAccessService
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Script file-access request {Outcome}: {ReasonCode}")]
    private static partial void RequestCompleted(ILogger logger, FileAccessOutcomeKind outcome, string reasonCode);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Script file-access request failed: {FailureType}")]
    private static partial void RequestFailed(ILogger logger, string failureType);
}
