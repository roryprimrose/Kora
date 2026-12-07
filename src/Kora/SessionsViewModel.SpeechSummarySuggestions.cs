using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SpeechSummarySuggestionReview? speechSummaryReview;
    public bool CanReviewSpeechSummarySuggestion => CanReadConversation && access.CanControl
        && selected?.Authority.IsActive == true && !conversationSourceHeld
        && reviewSpeechSummarySuggestion is not null && confirmSpeechSummarySuggestion is not null;
    public bool CanConfirmSpeechSummarySuggestion => CanReviewSpeechSummarySuggestion && speechSummaryReview?.Available == true;
    public string SpeechSummarySuggestionDescription => speechSummaryReview?.Description ?? string.Empty;

    public Task ReviewSpeechSummarySuggestionAsync(ConversationMessage message) =>
        ReviewRegisteredSettingSuggestionAsync(message, SettingReviewFamily.Summary);

    public Task ConfirmSpeechSummarySuggestionAsync() => RunConversationAsync(async (_, _) =>
    {
        using var review = speechSummaryReview ?? throw new InvalidOperationException("Review an exact speech limit suggestion first.");
        speechSummaryReview = null;
        var feedbackSource = CaptureConversationFeedbackSource();
        try
        {
            var result = await (confirmSpeechSummarySuggestion
                ?? throw new InvalidOperationException("Speech limit confirmation is unavailable."))(review, lifetime.Token);
            SetConversationSettingsResult(result.Succeeded, result.Succeeded ? SettingsText.Describe(result.State) : string.Empty,
                "The speech summary limits change may have been saved, but it could not be confirmed. Check the current value in speech summary limits before changing it again.",
                "settings.speech-audio.output", "Open speech summary limits", feedbackSource);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new ConversationSettingsFeedbackException(
                "The speech summary limits change may have been saved, but it could not be confirmed. Check the current value in speech summary limits before changing it again.",
                "settings.speech-audio.output", "Open speech summary limits", feedbackSource, exception);
        }
    });

    public void CancelSpeechSummarySuggestion(bool reportCancellation = true)
    {
        registeredSettingReviewIdentity = null;
        speechSummaryReview?.Dispose();
        speechSummaryReview = null;
        if (reportCancellation)
        {
            conversationStatus = string.Empty;
            OnPropertyChanged(nameof(ConversationStatus));
            OnPropertyChanged(nameof(ShowsConversationStatus));
        }
        OnPropertyChanged(nameof(SpeechSummarySuggestionDescription));
        OnPropertyChanged(nameof(CanConfirmSpeechSummarySuggestion));
        NotifyRegisteredSettings();
    }
}
