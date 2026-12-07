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
        try
        {
            var result = await (confirmSpeechSummarySuggestion
                ?? throw new InvalidOperationException("Speech limit confirmation is unavailable."))(review, lifetime.Token);
            conversationStatus = result.Succeeded ? SettingsText.Describe(result.State)
                : $"{AssistantNameDisplay.Current.Name} isn't sure the speech limit change was saved. " + result.Error
                    + " Check Settings before trying again.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new InvalidOperationException($"{AssistantNameDisplay.Current.Name} isn't sure the speech limit change was saved. Check Settings before trying again.", exception);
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
