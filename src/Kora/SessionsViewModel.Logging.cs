using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private enum SessionOperation { Unknown, RefreshList, NextPage, SelectConversation, CreateConversation, RenameConversation, ChangeLifecycle, ReadHistory, ReadEvidence, ChatCommand }
    private enum SessionFailureStage { Admission, Operation, Presentation, Retention }
    private enum SessionFailureReason { Unknown, PrivateAccessUnavailable }

    [LoggerMessage(313, LogLevel.Error, "Native Sessions workspace failed; exception type {ExceptionType}.")]
    private static partial void Failure(ILogger logger, string exceptionType);

    [LoggerMessage(316, LogLevel.Error, "Conversation operation {SessionOperation} failed during {Stage}; reason {Reason}; exception type {ExceptionType}.")]
    private static partial void OperationFailure(ILogger logger, SessionOperation sessionOperation,
        SessionFailureStage stage, SessionFailureReason reason, string exceptionType);

    [LoggerMessage(317, LogLevel.Information, "Session action stopped because check {StaleCheck} no longer matched.")]
    private static partial void SessionLifecycleStale(ILogger logger, SessionLifecycleStaleCheck staleCheck);

    private static SessionOperation FailureOperation(string caller) => caller switch
    {
        nameof(RefreshAsync) => SessionOperation.RefreshList,
        nameof(NextAsync) => SessionOperation.NextPage,
        nameof(SelectAsync) or nameof(SelectExactAsync) => SessionOperation.SelectConversation,
        nameof(CreateAsync) => SessionOperation.CreateConversation,
        nameof(RenameAsync) => SessionOperation.RenameConversation,
        nameof(ChangeLifecycleAsync) => SessionOperation.ChangeLifecycle,
        nameof(ReadHistoryAsync) => SessionOperation.ReadHistory,
        nameof(ReadEvidenceAsync) => SessionOperation.ReadEvidence,
        _ => SessionOperation.Unknown,
    };
}
