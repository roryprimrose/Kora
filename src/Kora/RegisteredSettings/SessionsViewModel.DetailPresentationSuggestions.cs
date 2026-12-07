using Kora.Application.Configuration;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private DetailPresentationSuggestionReview? detailPresentationSuggestionReview;
    private Func<ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken,
        Task<DetailPresentationSuggestionReview>>? reviewDetailPresentationSuggestion;
    private Func<DetailPresentationSuggestionReview, CancellationToken, Task<bool>>? confirmDetailPresentationSuggestion;
    internal Func<Func<bool>>? CaptureDetailPresentationNativeLifetime { get; set; }

    internal void BindDetailPresentationSuggestions(
        Func<ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken, Task<DetailPresentationSuggestionReview>> review,
        Func<DetailPresentationSuggestionReview, CancellationToken, Task<bool>> confirm)
    {
        if (closed || conversationBusy) { throw new InvalidOperationException("Cannot rebind Details review during an operation or closure."); }
        CancelDetailPresentationSuggestion();
        reviewDetailPresentationSuggestion = review;
        confirmDetailPresentationSuggestion = confirm;
        NotifyRegisteredSettings();
    }

    private bool CanReviewDetailPresentationSuggestion => CanReadConversation && access.CanControl
        && selected?.Authority.IsActive == true && !conversationSourceHeld
        && reviewDetailPresentationSuggestion is not null && confirmDetailPresentationSuggestion is not null;
    private bool CanConfirmDetailPresentationSuggestion => CanReviewDetailPresentationSuggestion && detailPresentationSuggestionReview?.Available == true;
    private string DetailPresentationSuggestionDescription => detailPresentationSuggestionReview?.Description ?? string.Empty;

    private Task ConfirmDetailPresentationSuggestionAsync()
    {
        var originalInput = HostActivity.Current;
        return RunConversationAsync(async (_, _) =>
        {
            RequireDetailPresentationNativeInput(originalInput);
            using var review = detailPresentationSuggestionReview ?? throw new InvalidOperationException("Review the exact Details answer first.");
            detailPresentationSuggestionReview = null;
            var feedbackSource = CaptureConversationFeedbackSource();
            try
            {
                var saved = await (confirmDetailPresentationSuggestion
                    ?? throw new InvalidOperationException("Details confirmation is unavailable."))(review, lifetime.Token);
                SetConversationSettingsResult(saved, string.Empty, UnconfirmedDetailPresentationSave,
                    "settings.responses.presentation.detail-presentation", "Open Details", feedbackSource);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
            { throw new ConversationSettingsFeedbackException(UnconfirmedDetailPresentationSave,
                "settings.responses.presentation.detail-presentation", "Open Details", feedbackSource, exception); }
            finally { CancelDetailPresentationSuggestion(); }
        });
    }

    private const string UnconfirmedDetailPresentationSave = "The Details change may have been saved, but it could not be confirmed. Check the current value in Details before changing it again.";

    private static void RequireDetailPresentationNativeInput(HostActivity? originalInput)
    {
        if (originalInput is not null && (originalInput.Request.Origin != RequestOrigin.LocalUi
            || originalInput.Request.InvocationId is not null || originalInput.Activity!.IsStopped
            || originalInput.Outcome != HostOperationOutcome.Unknown))
        { throw new InvalidOperationException("Details review requires original native input, not relabelled model or voice authority."); }
    }

    private void CancelDetailPresentationSuggestion()
    {
        registeredSettingReviewIdentity = null;
        detailPresentationSuggestionReview?.Dispose();
        detailPresentationSuggestionReview = null;
    }
}
