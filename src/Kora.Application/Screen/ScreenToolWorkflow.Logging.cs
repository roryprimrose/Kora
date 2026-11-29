using Kora.Core.Tools;

using Microsoft.Extensions.Logging;

namespace Kora.Application.Screen;

public sealed partial class ScreenToolWorkflow
{
    [LoggerMessage(1, LogLevel.Information, "Screen tool {ToolId} completed {Outcome} with reason {Reason}")]
    private static partial void Outcome(ILogger logger, string toolId, CapabilityOutcome outcome, string reason);

    [LoggerMessage(2, LogLevel.Error, "Screen tool failed with {FailureType}")]
    private static partial void Failure(ILogger logger, string failureType);

    [LoggerMessage(3, LogLevel.Warning, "Screenshot retention failed with {FailureType}; no image was disclosed")]
    private static partial void RetentionFailed(ILogger logger, string failureType);
}
