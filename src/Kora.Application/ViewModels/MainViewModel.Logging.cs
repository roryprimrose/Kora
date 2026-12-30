using Microsoft.Extensions.Logging;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    [LoggerMessage(127, LogLevel.Warning, "New session notification speech unconfirmed: {FailureType}.")]
    private static partial void SessionNoticeSpeechFailed(ILogger logger, string failureType);

    [LoggerMessage(125, LogLevel.Warning, "Application exit did not dispatch Close at {ExitPhase}: {ExitReason}; outcome {ExitOutcome}; exception type {ExceptionType}.")]
    private static partial void ExitNotDispatched(ILogger logger, ExitPhase exitPhase, ExitReason exitReason,
        ExitOutcome exitOutcome, string? exceptionType);

    [LoggerMessage(126, LogLevel.Information, "Application exit dispatched Close at {ExitPhase}; outcome {ExitOutcome}.")]
    private static partial void ExitCloseDispatched(ILogger logger, ExitPhase exitPhase, ExitOutcome exitOutcome);

    [LoggerMessage(128, LogLevel.Warning, "Application exit is retrying {ExitPhase} after attempt {Attempt}; exception type {ExceptionType}.")]
    private static partial void ExitSubmittedWorkRetrying(ILogger logger, ExitPhase exitPhase, int attempt, string? exceptionType);

    [LoggerMessage(129, LogLevel.Warning, "Application exit could not stop current requests during {ExitPhase} after {Attempt} attempts; closing so host shutdown cancels and joins them. Last exception type {ExceptionType}.")]
    private static partial void ExitClosingThroughHostShutdown(ILogger logger, ExitPhase exitPhase, int attempt, string? exceptionType);

    [LoggerMessage(130, LogLevel.Warning, "Application exit's stop attempt {Attempt} during {ExitPhase} was still running at the time limit; closing so host shutdown cancels and joins current requests.")]
    private static partial void ExitStopAttemptOutlastedLimit(ILogger logger, ExitPhase exitPhase, int attempt);

    [LoggerMessage(131, LogLevel.Warning, "A stop attempt left running at the application exit time limit ended with exception type {ExceptionType}.")]
    private static partial void ExitLateStopAttemptFailed(ILogger logger, string exceptionType);

    [LoggerMessage(124, LogLevel.Warning, "Scheduled quiet-hours control not confirmed: {FailureType}.")]
    private static partial void QuietHoursControlFailed(ILogger logger, string failureType);

    [LoggerMessage(123, LogLevel.Error, "Exact-session speech interruption unconfirmed; exception type {ExceptionType}.")]
    private static partial void SpeechInterruptionFailed(ILogger logger, string exceptionType);

    [LoggerMessage(122, LogLevel.Warning, "Exact retained attachment inspection unavailable; exception type {ExceptionType}.")]
    private static partial void RetainedAttachmentInspectionFailed(ILogger logger, string exceptionType);

    [LoggerMessage(630, LogLevel.Error, "Local web summary was not admitted: {FailureKind}")]
    private partial void WebSummaryFailed(string failureKind);

    [LoggerMessage(119, LogLevel.Error, "Current-response one-shot unavailable; exception type {ExceptionType}.")]
    private static partial void ResponseReadFailed(ILogger logger, string exceptionType);

    [LoggerMessage(118, LogLevel.Warning, "Original-user web-result presentation failed; exception type {ExceptionType}.")]
    private static partial void WebPagePresentationFailed(ILogger logger, string exceptionType);

    [LoggerMessage(115, LogLevel.Error, "Native speech-text presentation failed; exception type {ExceptionType}.")]
    private static partial void CaptionPresentationFailed(ILogger logger, string exceptionType);

    [LoggerMessage(116, LogLevel.Warning, "Exact local event command unavailable; exception type {ExceptionType}.")]
    private static partial void LocalEventCommandFailed(ILogger logger, string exceptionType);

    [LoggerMessage(117, LogLevel.Warning, "Original-user memory command unavailable; exception type {ExceptionType}.")]
    private static partial void MemoryCommandFailed(ILogger logger, string exceptionType);
}
