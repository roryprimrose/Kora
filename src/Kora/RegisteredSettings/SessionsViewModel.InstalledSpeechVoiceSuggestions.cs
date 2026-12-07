using Kora.Application.Configuration;
using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private InstalledSpeechVoiceSuggestionReview? installedVoiceReview;
    private Func<ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken,
        Task<InstalledSpeechVoiceSuggestionReview>>? reviewInstalledVoiceSuggestion;
    private Func<InstalledSpeechVoiceSuggestionReview, CancellationToken, Task<SpeechApplyResult>>? confirmInstalledVoiceSuggestion;

    internal void BindInstalledSpeechVoiceSuggestions(
        Func<ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken, Task<InstalledSpeechVoiceSuggestionReview>> review,
        Func<InstalledSpeechVoiceSuggestionReview, CancellationToken, Task<SpeechApplyResult>> confirm)
    {
        if (closed || conversationBusy) { throw new InvalidOperationException("Cannot rebind installed voice review while closing or an operation is pending."); }
        CancelInstalledSpeechVoiceSuggestion();
        reviewInstalledVoiceSuggestion = review;
        confirmInstalledVoiceSuggestion = confirm;
        NotifyRegisteredSettings();
    }

    public bool CanReviewInstalledSpeechVoiceSuggestion => CanReadConversation && access.CanControl
        && selected?.Authority.IsActive == true && !conversationSourceHeld
        && reviewInstalledVoiceSuggestion is not null && confirmInstalledVoiceSuggestion is not null;
    public bool CanConfirmInstalledSpeechVoiceSuggestion => CanReviewInstalledSpeechVoiceSuggestion && installedVoiceReview?.Available == true;
    public string InstalledSpeechVoiceSuggestionDescription => installedVoiceReview?.Description ?? string.Empty;

    public Task ConfirmInstalledSpeechVoiceSuggestionAsync() => RunConversationAsync(async (_, _) =>
    {
        using var review = installedVoiceReview ?? throw new InvalidOperationException("Review an exact installed voice suggestion first.");
        installedVoiceReview = null;
        var feedbackSource = CaptureConversationFeedbackSource();
        try
        {
            var result = await (confirmInstalledVoiceSuggestion
                ?? throw new InvalidOperationException("Installed voice confirmation is unavailable."))(review, lifetime.Token);
            SetConversationSettingsResult(result.Succeeded, string.Empty, UnconfirmedInstalledVoiceSave,
                "settings.speech-audio.output.voice", "Open Voice", feedbackSource);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        { throw new ConversationSettingsFeedbackException(UnconfirmedInstalledVoiceSave,
            "settings.speech-audio.output.voice", "Open Voice", feedbackSource, exception); }
    });

    private const string UnconfirmedInstalledVoiceSave = "The Voice change may have been saved, but it could not be confirmed. Check the current value in Voice before changing it again.";

    private void CancelInstalledSpeechVoiceSuggestion()
    {
        registeredSettingReviewIdentity = null;
        installedVoiceReview?.Dispose();
        installedVoiceReview = null;
    }
}
