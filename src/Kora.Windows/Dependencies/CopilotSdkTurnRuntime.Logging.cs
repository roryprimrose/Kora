using Microsoft.Extensions.Logging;

namespace Kora.Windows.Dependencies;

public sealed partial class CopilotSdkTurnRuntime
{
    [LoggerMessage(12, LogLevel.Warning, "Copilot blocked a duplicate submission in the current exchange.")]
    private static partial void DuplicateSubmissionBlocked(ILogger<CopilotSdkTurnRuntime> logger);

    [LoggerMessage(11, LogLevel.Warning, "Copilot first response validation failure. Reason={Reason}")]
    private static partial void ValidationFailed(ILogger<CopilotSdkTurnRuntime> logger, CopilotToolTransport.ValidationFailure reason);

    [LoggerMessage(10, LogLevel.Warning, "Copilot exchange failed. First model response stage={Stage}; StatusCode={StatusCode}")]
    private static partial void FirstModelResponse(ILogger<CopilotSdkTurnRuntime> logger,
        CopilotFinalRequestHandler.ResponseStage stage, int? statusCode);

    [LoggerMessage(9, LogLevel.Warning, "Copilot request blocked. First failed check={Refusal}; ModelCalls={ModelCalls}")]
    private static partial void RequestBlocked(ILogger<CopilotSdkTurnRuntime> logger,
        CopilotFinalRequestHandler.Refusal refusal, int modelCalls);

    [LoggerMessage(8, LogLevel.Warning, "Copilot startup catalogue read failed. StatusCode={StatusCode}")]
    private static partial void CatalogueReadFailed(ILogger<CopilotSdkTurnRuntime> logger, int statusCode);

    [LoggerMessage(7, LogLevel.Warning, "Copilot runtime request failed. Operation={Operation}; ErrorCode={ErrorCode}")]
    private static partial void RpcFailed(ILogger<CopilotSdkTurnRuntime> logger, RpcOperation operation, int errorCode);

    [LoggerMessage(6, LogLevel.Warning, "Copilot tool exchange was refused. Outcome={Outcome}")]
    private static partial void ToolExchangeDenied(ILogger<CopilotSdkTurnRuntime> logger, Kora.Core.Dependencies.ModelTurnOutcome outcome);

    [LoggerMessage(1, LogLevel.Warning, "Copilot late output was discarded after callback authority closed. ExceptionType={ExceptionType}")]
    private static partial void LateOutputDiscarded(ILogger<CopilotSdkTurnRuntime> logger, string exceptionType);

    [LoggerMessage(2, LogLevel.Error, "Copilot process termination is unconfirmed; the runtime remains non-quiescent and unavailable.")]
    private static partial void StopUnconfirmed(ILogger<CopilotSdkTurnRuntime> logger);

    [LoggerMessage(3, LogLevel.Warning, "Copilot final transmission was denied. ExceptionType={ExceptionType}")]
    private static partial void TransmissionDenied(ILogger<CopilotSdkTurnRuntime> logger, string exceptionType);

    [LoggerMessage(4, LogLevel.Warning, "Copilot account lease renewal failed. ExceptionType={ExceptionType}; the lease lapses and later checks fail closed.")]
    private static partial void LeaseRenewalFailed(ILogger<CopilotSdkTurnRuntime> logger, string exceptionType);

    [LoggerMessage(5, LogLevel.Warning, "Copilot screenshots were withheld from the selected model. Reason={Reason}")]
    private static partial void ImagesWithheld(ILogger<CopilotSdkTurnRuntime> logger, string reason);
}
