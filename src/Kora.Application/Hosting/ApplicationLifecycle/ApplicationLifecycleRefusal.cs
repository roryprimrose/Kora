namespace Kora.Application.Hosting;

/// <summary>Closed, content-free reasons a submitted-work lifecycle review refused before stopping anything.</summary>
public enum ApplicationLifecycleRefusal
{
    SourceNotCurrent,
    ReviewActive,
    ConversationsClosed,
    UnconfirmedEarlierWork,
    TitleCommitRunning,
    ClearHeld,
    SubmissionNotSettled,
    PrivateReviewRequired,
}
