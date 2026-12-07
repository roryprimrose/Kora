using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private AppearanceSuggestionReview? appearanceReview;
    public bool CanReviewAppearanceSuggestion => CanReadConversation && access.CanControl
        && selected?.Authority.IsActive == true && !conversationSourceHeld
        && reviewAppearanceSuggestion is not null && confirmAppearanceSuggestion is not null;
    public bool CanConfirmAppearanceSuggestion => CanReviewAppearanceSuggestion && appearanceReview?.Available == true;
    public string AppearanceSuggestionDescription => appearanceReview?.Description ?? string.Empty;

    public Task ReviewAppearanceSuggestionAsync(ConversationMessage message) =>
        ReviewRegisteredSettingSuggestionAsync(message, SettingReviewFamily.Appearance);

    public Task ConfirmAppearanceSuggestionAsync() => RunConversationAsync(async (_, _) =>
    {
        var review = appearanceReview ?? throw new InvalidOperationException("Review an exact appearance suggestion first.");
        appearanceReview = null;
        using (review)
        {
            try
            {
                var result = await (confirmAppearanceSuggestion
                    ?? throw new InvalidOperationException("Native appearance confirmation is unavailable."))(review, lifetime.Token);
                conversationStatus = result.Succeeded ? SettingsText.Describe(result.State)
                    : $"{AssistantNameDisplay.Current.Name} isn't sure the appearance change was saved. " + result.Error
                        + " Check Settings before trying again.";
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException
                or UnauthorizedAccessException or InvalidOperationException)
            {
                throw new InvalidOperationException(
                    $"{AssistantNameDisplay.Current.Name} isn't sure the appearance change was saved. Check Settings before trying again.", exception);
            }
        }
    });

    public void CancelAppearanceSuggestion(bool reportCancellation = true)
    {
        registeredSettingReviewIdentity = null;
        appearanceReview?.Dispose();
        appearanceReview = null;
        if (reportCancellation)
        {
            conversationStatus = string.Empty;
            OnPropertyChanged(nameof(ConversationStatus));
            OnPropertyChanged(nameof(ShowsConversationStatus));
        }
        OnPropertyChanged(nameof(AppearanceSuggestionDescription));
        OnPropertyChanged(nameof(CanConfirmAppearanceSuggestion));
        NotifyRegisteredSettings();
    }
}
