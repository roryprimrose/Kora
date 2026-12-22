using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionRequestCommandService? failedRetryCommands;
    private SessionRequestReview? failedRetryReview;
    public bool CanReviewFailedRetry => CanReadConversation && access.CanControl && selected?.Authority.IsActive == true
        && selectedAnswerRecord?.Outcome is not null;
    public bool CanConfirmFailedRetry => CanReadConversation && access.CanControl && failedRetryReview is not null;
    public string FailedRetryReviewText => !closed && access.CanInspect && failedRetryReview is { FailedSource: { } source } review
        ? "A new attempt, not replay. The original failure and unsent input stay unchanged.\n"
            + "Conversation: " + (review.Target.Metadata?.Name.Value ?? SessionName.Default)
            + "\nOriginal message: " + LocalTimeDisplay.Format(source.Message.SubmittedAt)
            + (review.Origin == RequestOrigin.ActivatedVoice ? " (spoken)" : " (typed)")
            + $"\nOriginal provider: {source.Provider.Provider}, model revision {source.Provider.Revision.Value}."
            + $"\nMessage {source.Message.Sequence}, revision {source.Message.Revision}; task revision {source.Task.Revision.Value}."
            + DescribeRequestProfile(review.RetryProviderProfile)
            + "\nReview expires: " + LocalTimeDisplay.Format(review.ExpiresAt)
            + "\nOnline sends are checked automatically. If sending is paused, trying again won't resume it."
            + "\n\nOriginal message:\n" + review.Body
        : string.Empty;

    private static string DescribeRequestProfile(ProviderProfileTuple? profile) => profile is null
        ? "\nThis request stays on this device. No account or model profile is configured."
        : $"\nCurrent service: {profile.Service}. Account: {profile.Account.Value}. Model: {profile.Model.Value}."
            + $" Thinking level: {profile.Reasoning.Value}. Context size: {profile.Context.Value}.";

    public Task ReviewFailedRetryAsync(Func<bool>? presented = null) => RunConversationAsync(async (target, live) =>
    {
        ClearFailedRetry();
        var source = selectedAnswerRecord
            ?? throw new InvalidOperationException("Select one exact failed USER request from the observed conversation.");
        if (!ObservedConversationMessages.Any(item => ReferenceEquals(item, source)))
        { throw new InvalidOperationException("The selected failed message is no longer observed. Refresh explicitly."); }
        var selection = Interlocked.Read(ref answerSelectionRevision);
        bool SourceLive() => live() && access.CanControl && selection == Interlocked.Read(ref answerSelectionRevision)
            && ReferenceEquals(selectedAnswerRecord, source) && presented?.Invoke() != false;
        failedRetryCommands ??= conversation!.CreateRequestCommands();
        var result = await failedRetryCommands.ExecuteAsync(new(SessionCommandOperation.RequestReview,
            target.Authority.SessionId.Value, target.Authority.Generation.Value, target.Metadata?.Revision.Value ?? 0)
            { RequestFailedMessage = source }, RequestOrigin.LocalUi, SourceLive, lifetime.Token);
        if (!SourceLive()) { throw new OperationCanceledException("The original failed selection changed."); }
        failedRetryReview = result.RequestReview;
        conversationStatus = "Check the message that failed, then confirm to try it again. Nothing has been sent.";
    });

    internal Func<Task> CaptureFailedRetryDecision()
    {
        var expected = failedRetryReview;
        return () => ReferenceEquals(expected, failedRetryReview) && CanConfirmFailedRetry
            ? ConfirmFailedRetryAsync() : Task.CompletedTask;
    }

    public Task ConfirmFailedRetryAsync() => RunConversationAsync(async (_, _) =>
    {
        var review = failedRetryReview ?? throw new InvalidOperationException("Review one exact failed request before confirmation.");
        failedRetryReview = null;
        var result = await failedRetryCommands!.ExecuteAsync(new(SessionCommandOperation.RequestConfirm,
            review.Target.Authority.SessionId.Value) { RequestReviewId = review.Id },
            RequestOrigin.LocalUi, () => !closed && access.CanInspect && access.CanControl, lifetime.Token);
        var receipt = result.RequestSubmission!;
        if (receipt.Message.Outcome is not null)
        {
            PublishConversationCompletion(receipt.Message);
        }
        conversationStatus = receipt.Message.Outcome is not null && receipt.Message.AssistantResponse is null
            ? $"{AssistantNameDisplay.Current.Name} tried again but didn't answer (" + receipt.Message.Outcome + ", " + receipt.Message.Reason + ")."
            : string.Empty;
    }, submission: true);

    public void CancelFailedRetry()
    {
        ClearFailedRetry();
        conversationStatus = string.Empty;
        NotifyConversation();
    }

    private void ClearFailedRetry()
    {
        failedRetryCommands?.Retire();
        failedRetryReview = null;
    }

    internal void RetireChatMessageReview()
    {
        ClearFailedRetry();
        ClearExpiredOrdinary();
        ClearAnswerRead();
        if (CanCancelRegisteredSettingSuggestion) { CancelRegisteredSettingSuggestion(reportCancellation: false); }
        NotifyExpiredOrdinary();
    }

    private void NotifyFailedRetry()
    {
        OnPropertyChanged(nameof(CanReviewFailedRetry));
        OnPropertyChanged(nameof(CanReviewFailedLocalProfile));
        OnPropertyChanged(nameof(CanConfirmFailedRetry));
        OnPropertyChanged(nameof(FailedRetryReviewText));
    }
}
