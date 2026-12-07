using Microsoft.Extensions.Logging;

namespace Kora.Windows.Dependencies;

public sealed partial class CopilotAccountBroker
{
    [LoggerMessage(EventId = 0, Level = LogLevel.Warning, Message = "Copilot account operation ended with {FailureType}; late setup output discarded")]
    private static partial void SetupOutputDiscarded(ILogger logger, string failureType);

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "GitHub rejected the saved Copilot sign-in; it was removed and sign-in is required.")]
    private static partial void CredentialRejected(ILogger logger);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning,
        Message = "The Copilot runtime didn't accept the GitHub account: {RejectionReason} (auth type {AuthType}, host {AuthHost})")]
    private static partial void AccountRejected(ILogger logger, string rejectionReason, string authType, string authHost);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning,
        Message = "The Copilot runtime failed during sign-in step {SetupStep} with {FailureType}: {FailureDetail}")]
    private static partial void RuntimeStepFailed(ILogger logger, string setupStep, string failureType, string failureDetail);

    [LoggerMessage(EventId = 4, Level = LogLevel.Warning,
        Message = "Account setup refused a Copilot runtime request: {RequestMethod} {RequestHost} ({RefusalReason})")]
    private static partial void SetupRequestRefused(ILogger logger, string requestMethod, string requestHost, string refusalReason);
}
