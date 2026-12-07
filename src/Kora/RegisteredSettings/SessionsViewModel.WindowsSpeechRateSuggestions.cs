using Kora.Application.Configuration;
using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private WindowsSpeechRateSuggestionReview? windowsSpeechRateReview;
    private Func<ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken,
        Task<WindowsSpeechRateSuggestionReview>>? reviewWindowsSpeechRateSuggestion;
    private Func<WindowsSpeechRateSuggestionReview, CancellationToken, Task<bool>>? confirmWindowsSpeechRateSuggestion;

    internal void BindWindowsSpeechRateSuggestions(
        Func<ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken, Task<WindowsSpeechRateSuggestionReview>> review,
        Func<WindowsSpeechRateSuggestionReview, CancellationToken, Task<bool>> confirm)
    {
        if (closed || conversationBusy) { throw new InvalidOperationException("Cannot rebind rate review while closing or an operation is pending."); }
        CancelWindowsSpeechRateSuggestion();
        reviewWindowsSpeechRateSuggestion = review;
        confirmWindowsSpeechRateSuggestion = confirm;
        NotifyRegisteredSettings();
    }

    public bool CanReviewWindowsSpeechRateSuggestion => CanReadConversation && access.CanControl
        && selected?.Authority.IsActive == true && !conversationSourceHeld
        && reviewWindowsSpeechRateSuggestion is not null && confirmWindowsSpeechRateSuggestion is not null;
    public bool CanConfirmWindowsSpeechRateSuggestion => CanReviewWindowsSpeechRateSuggestion && windowsSpeechRateReview?.Available == true;
    public string WindowsSpeechRateSuggestionDescription => windowsSpeechRateReview?.Description ?? string.Empty;

    public Task ConfirmWindowsSpeechRateSuggestionAsync() => RunConversationAsync(async (_, _) =>
    {
        using var review = windowsSpeechRateReview ?? throw new InvalidOperationException("Review an exact rate suggestion first.");
        windowsSpeechRateReview = null;
        var feedbackSource = CaptureConversationFeedbackSource();
        try
        {
            var saved = await (confirmWindowsSpeechRateSuggestion
                ?? throw new InvalidOperationException("Rate confirmation is unavailable."))(review, lifetime.Token);
            SetConversationSettingsResult(saved, string.Empty, UnconfirmedWindowsRateSave,
                "settings.speech-audio.output.windows-rate", "Open Windows speech rate", feedbackSource);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        { throw new ConversationSettingsFeedbackException(UnconfirmedWindowsRateSave,
            "settings.speech-audio.output.windows-rate", "Open Windows speech rate", feedbackSource, exception); }
    });

    private const string UnconfirmedWindowsRateSave = "The Windows speech rate change may have been saved, but it could not be confirmed. Check the current value in Windows speech rate before changing it again.";

    private void CancelWindowsSpeechRateSuggestion()
    {
        registeredSettingReviewIdentity = null;
        windowsSpeechRateReview?.Dispose();
        windowsSpeechRateReview = null;
    }
}
