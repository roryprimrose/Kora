using Kora.Application.Configuration;
using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private ResponseModeSuggestionReview? responseModeReview;
    private Func<ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken,
        Task<ResponseModeSuggestionReview>>? reviewResponseModeSuggestion;
    private Func<ResponseModeSuggestionReview, CancellationToken, Task<bool>>? confirmResponseModeSuggestion;

    internal void BindResponseModeSuggestions(
        Func<ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken, Task<ResponseModeSuggestionReview>> review,
        Func<ResponseModeSuggestionReview, CancellationToken, Task<bool>> confirm)
    {
        if (closed || conversationBusy) { throw new InvalidOperationException("Cannot rebind response-mode review while closing or an operation is pending."); }
        CancelResponseModeSuggestion();
        reviewResponseModeSuggestion = review;
        confirmResponseModeSuggestion = confirm;
        NotifyRegisteredSettings();
    }

    public bool CanReviewResponseModeSuggestion => CanReadConversation && access.CanControl
        && selected?.Authority.IsActive == true && !conversationSourceHeld
        && reviewResponseModeSuggestion is not null && confirmResponseModeSuggestion is not null;
    public bool CanConfirmResponseModeSuggestion => CanReviewResponseModeSuggestion && responseModeReview?.Available == true;
    public string ResponseModeSuggestionDescription => responseModeReview?.Description ?? string.Empty;

    public Task ConfirmResponseModeSuggestionAsync() => RunConversationAsync(async (_, _) =>
    {
        using var review = responseModeReview ?? throw new InvalidOperationException("Review an exact response-mode suggestion first.");
        responseModeReview = null;
        var feedbackSource = CaptureConversationFeedbackSource();
        try
        {
            var saved = await (confirmResponseModeSuggestion
                ?? throw new InvalidOperationException("Response-mode confirmation is unavailable."))(review, lifetime.Token);
            SetConversationSettingsResult(saved, string.Empty, UnconfirmedResponseModeSave,
                "settings.responses.output.default-mode", "Open Default response mode", feedbackSource);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        { throw new ConversationSettingsFeedbackException(UnconfirmedResponseModeSave,
            "settings.responses.output.default-mode", "Open Default response mode", feedbackSource, exception); }
    });

    private const string UnconfirmedResponseModeSave = "The Default response mode change may have been saved, but it could not be confirmed. Check the current value in Default response mode before changing it again.";

    private void CancelResponseModeSuggestion()
    {
        registeredSettingReviewIdentity = null;
        responseModeReview?.Dispose();
        responseModeReview = null;
    }
}
