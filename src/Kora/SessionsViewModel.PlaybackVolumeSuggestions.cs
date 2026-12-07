using Kora.Application.Configuration;

using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private PlaybackVolumeSuggestionReview? playbackVolumeReview;
    public bool CanReviewPlaybackVolumeSuggestion => CanReadConversation && access.CanControl
        && selected?.Authority.IsActive == true && !conversationSourceHeld
        && reviewPlaybackVolumeSuggestion is not null && confirmPlaybackVolumeSuggestion is not null;
    public bool CanConfirmPlaybackVolumeSuggestion => CanReviewPlaybackVolumeSuggestion && playbackVolumeReview?.Available == true;
    public string PlaybackVolumeSuggestionDescription => playbackVolumeReview?.Description ?? string.Empty;

    public Task ReviewPlaybackVolumeSuggestionAsync(ConversationMessage message) =>
        ReviewRegisteredSettingSuggestionAsync(message, SettingReviewFamily.Volume);

    public Task ConfirmPlaybackVolumeSuggestionAsync() => RunConversationAsync(async (_, _) =>
    {
        using var review = playbackVolumeReview ?? throw new InvalidOperationException("Review an exact volume suggestion first.");
        playbackVolumeReview = null;
        var feedbackSource = CaptureConversationFeedbackSource();
        try
        {
            var saved = await (confirmPlaybackVolumeSuggestion
                ?? throw new InvalidOperationException("Volume confirmation is unavailable."))(review, lifetime.Token);
            SetConversationSettingsResult(saved, string.Empty,
                "The Playback volume change may have been saved, but it could not be confirmed. Check the current value in Playback volume before changing it again.",
                "settings.speech-audio.output.playback-volume", "Open Playback volume", feedbackSource);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new ConversationSettingsFeedbackException(
                "The Playback volume change may have been saved, but it could not be confirmed. Check the current value in Playback volume before changing it again.",
                "settings.speech-audio.output.playback-volume", "Open Playback volume", feedbackSource, exception);
        }
    });

    public void CancelPlaybackVolumeSuggestion(bool reportCancellation = true)
    {
        registeredSettingReviewIdentity = null;
        playbackVolumeReview?.Dispose();
        playbackVolumeReview = null;
        if (reportCancellation)
        {
            conversationStatus = string.Empty;
            OnPropertyChanged(nameof(ConversationStatus));
            OnPropertyChanged(nameof(ShowsConversationStatus));
        }
        OnPropertyChanged(nameof(PlaybackVolumeSuggestionDescription));
        OnPropertyChanged(nameof(CanConfirmPlaybackVolumeSuggestion));
        NotifyRegisteredSettings();
    }
}
