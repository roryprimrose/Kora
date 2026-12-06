using Kora.Core.Scripts;

using Microsoft.Extensions.Logging;

namespace Kora.Windows.Scripts;

public sealed partial class WindowsScriptHost
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Script run finished with outcome {Outcome}")]
    private static partial void RunFinished(ILogger logger, ScriptRunOutcome outcome);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Script host channel failed ({FailureKind}); the run was stopped")]
    private static partial void ProtocolFailed(ILogger logger, string failureKind);

    [LoggerMessage(Level = LogLevel.Error, Message = "Stopping a script run failed")]
    private static partial void StopFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "A script run could not be confirmed stopped; scripts stay unavailable until Kora restarts")]
    private static partial void JoinFailed(ILogger logger, Exception exception);
}
