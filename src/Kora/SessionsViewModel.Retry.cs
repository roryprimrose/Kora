using Kora.Application.Hosting;
using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private ConversationRetryReview? nativeRetryReview;
    private ConversationPathSnapshot? activeConversationPath;
    private object? visibleMessageSource;
    private ConversationPathSnapshot? visibleMessagePath;
    private IReadOnlyList<ConversationMessage> visibleMessages = [];
    private IReadOnlyList<ConversationMessage>? visibleUpdateSource;
    private ConversationPathSnapshot? visibleUpdatePath;
    private IReadOnlyList<ConversationMessage> visibleUpdates = [];

    public IReadOnlyList<ConversationMessage> DisplayedConversationMessages =>
        ConversationReadingAvailable && HasContentSearch && SelectedContentOccurrence is not null
            && conversationPage is { } page && ReferenceEquals(page, locatedContentPage)
                ? page.Messages : ConversationMessages;
    public bool HasDisplayedConversationContent => selected is not null
        && (DisplayedConversationMessages.Count != 0 || KoraEntries.Count != 0);

    private IReadOnlyList<ConversationMessage> ActiveMessages()
    {
        IReadOnlyList<ConversationMessage> raw = conversationPage is { Messages.Length: > 0 } page
            ? page.Messages : completionMessages;
        if (activeConversationPath is not { Links.Length: > 0 }) { return raw; }
        object source = conversationPage is { Messages.Length: > 0 } ? conversationPage : completionMessages;
        if (!ReferenceEquals(source, visibleMessageSource) || !ReferenceEquals(activeConversationPath, visibleMessagePath))
        {
            visibleMessageSource = source;
            visibleMessagePath = activeConversationPath;
            visibleMessages = raw.Where(IsActiveConversationMessage).ToArray();
        }
        return visibleMessages;
    }

    private IReadOnlyList<ConversationMessage> ActiveUpdates()
    {
        if (activeConversationPath is not { Links.Length: > 0 }) { return completionMessages; }
        if (!ReferenceEquals(completionMessages, visibleUpdateSource) || !ReferenceEquals(activeConversationPath, visibleUpdatePath))
        {
            visibleUpdateSource = completionMessages;
            visibleUpdatePath = activeConversationPath;
            visibleUpdates = completionMessages.Where(IsActiveConversationMessage).ToArray();
        }
        return visibleUpdates;
    }

    public bool CanReviewNativeRetry => CanReadConversation && access.CanControl
        && selected?.Authority.IsActive == true && conversation?.SupportsNativeRetry == true;
    public bool HasNativeRetryReview => !closed && access.CanInspect && nativeRetryReview?.Current == true;
    public bool CanConfirmNativeRetry => CanReviewNativeRetry && nativeRetryReview is not null;
    public string NativeRetryReviewText => HasNativeRetryReview && nativeRetryReview is { } review
        ? "Retry this exact message using " + review.Model + ".\n"
            + "Earlier context: " + review.Included + " included, " + review.Omitted
            + " omitted to fit the input limit, " + review.Ineligible + " unavailable for this model.\n"
            + review.LaterMessages + " later messages and " + review.LaterCommandReplies
            + " command replies will leave the active chat and future context. "
            + "Their private history and audit stay unchanged.\n"
            + "Files, time and external actions are not restored. Previous tool calls and approvals are not replayed. "
            + "Any new repeated action requires its own fresh review. Your unsent text stays unchanged.\n\n"
            + review.Source.Body : string.Empty;

    public Task ReviewNativeRetryAsync(ConversationMessage message, Func<bool> native) =>
        RunConversationAsync(async (target, live) =>
        {
            CancelNativeRetry();
            if (!ObservedConversationMessages.Any(item => ReferenceEquals(item, message)))
            { throw new InvalidOperationException("Select a currently observed USER prompt."); }
            try
            {
                nativeRetryReview = await conversation!.ReviewNativeRetryAsync(target, message,
                    () => live() && native(), lifetime.Token);
                conversationStatus = "Review the original message and the later messages leaving this chat. Nothing has been sent.";
            }
            catch (InvalidOperationException exception) when (exception.Message.StartsWith("MissingCompleteJoin:", StringComparison.Ordinal)
                || exception.Message.StartsWith("MissingOwningEffectReceipts:", StringComparison.Ordinal)
                || exception.Message.StartsWith("UnsupportedProducer:", StringComparison.Ordinal)
                || exception.Message.StartsWith("RetryInputLimit:", StringComparison.Ordinal))
            {
                Failure(logger, exception.GetType().Name);
                SetConversationFailure(exception.Message[(exception.Message.IndexOf(':') + 1)..].Trim());
            }
            NotifyNativeRetry();
        }, requireOriginalInput: true);

    public Task ConfirmNativeRetryAsync() => RunConversationAsync(async (target, live) =>
    {
        var review = nativeRetryReview ?? throw new InvalidOperationException("Review this exact message before retry.");
        nativeRetryReview = null;
        NotifyNativeRetry();
        var receipt = await conversation!.ConfirmNativeRetryAsync(review, lifetime.Token);
        activeConversationPath = await conversation.ReadActivePathAsync(target, live, lifetime.Token);
        PublishConversationCompletion(receipt.Message);
        conversationStatus = receipt.Message.AssistantResponse is null
            ? "The new attempt did not produce an answer. Its original outcome and earlier history are still available."
            : string.Empty;
    }, submission: true, requireOriginalInput: true);

    public void CancelNativeRetry()
    {
        nativeRetryReview?.Retire();
        nativeRetryReview = null;
        NotifyNativeRetry();
    }

    private bool IsActiveConversationMessage(ConversationMessage message) =>
        activeConversationPath is not { } path || path.Head.Session != selected?.Authority.SessionId
        || message.Sequence > path.Head.Ceiling
        || path.Active.Any(item => item.Request == message.Request && item.Generation == message.Generation && item.Sequence == message.Sequence);

    private void NotifyNativeRetry()
    {
        OnPropertyChanged(nameof(CanReviewNativeRetry));
        OnPropertyChanged(nameof(HasNativeRetryReview));
        OnPropertyChanged(nameof(CanConfirmNativeRetry));
        OnPropertyChanged(nameof(NativeRetryReviewText));
    }

    private void ClearNativeProjection()
    {
        CancelNativeRetry();
        activeConversationPath = null;
        visibleMessageSource = null;
        visibleMessagePath = null;
        visibleMessages = [];
        visibleUpdateSource = null;
        visibleUpdatePath = null;
        visibleUpdates = [];
    }
}
