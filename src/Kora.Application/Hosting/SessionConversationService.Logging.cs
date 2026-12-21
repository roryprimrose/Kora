using Microsoft.Extensions.Logging;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    [LoggerMessage(4310, LogLevel.Error, "Session conversation operation unconfirmed: {FailureType}; inspect durable request without replay.")]
    private static partial void Failure(ILogger logger, string failureType);

    [LoggerMessage(4311, LogLevel.Information, "Conversation cancellation accepted for task {TaskId}, generation {Generation}; resource join and terminal retention remain pending.")]
    private static partial void CancellationAccepted(ILogger logger, Guid taskId, long generation);

    [LoggerMessage(4312, LogLevel.Information, "Unconfirmed earlier work reconciled from its exact durable terminal; {Remaining} unconfirmed original(s) remain.")]
    private static partial void UnconfirmedReleaseReconciled(ILogger logger, int remaining);

    [LoggerMessage(4313, LogLevel.Warning, "Application work review refused: {Refusal}. No work was stopped.")]
    private static partial void LifecycleReviewRefused(ILogger logger, Kora.Application.Hosting.ApplicationLifecycleRefusal refusal);
}
