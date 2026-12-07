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
        try
        {
            var saved = await (confirmPlaybackVolumeSuggestion
                ?? throw new InvalidOperationException("Volume confirmation is unavailable."))(review, lifetime.Token);
            conversationStatus = saved ? string.Empty
                : $"{AssistantNameDisplay.Current.Name} isn't sure the volume change was saved. Check Settings before trying again.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new InvalidOperationException($"{AssistantNameDisplay.Current.Name} isn't sure the volume change was saved. Check Settings before trying again.", exception);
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
