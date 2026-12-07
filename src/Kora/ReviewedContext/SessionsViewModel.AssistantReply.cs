using Kora.Application.Hosting;
using Kora.Application.Hosting.ReviewedContext;
using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private bool assistantReply;
    private ConversationMessage? replySource;
    private Func<bool> replySourceAdmission = static () => false;
    private MixedContextWorkflow? replyWorkflow;
    private ConversationHistoryReview? replyReview;
    private long replyRevision;

    public bool HasAssistantReply => assistantReply;
    public bool CanReplyToAnswer => CanCompose;
    private bool ReplySourceCurrent => assistantReply && replySource is not null && replySourceAdmission();
    public string ReplySourceText => ReplySourceCurrent
        ? "Replying to this answer from Kora:\n" + replySource!.AssistantResponse!.Body
        : assistantReply ? "The answer you're replying to changed or is no longer available. Cancel the reply, or choose the answer again."
        : string.Empty;
    public string ReplyReviewText => ReplySourceCurrent ? replyReview?.Text ?? string.Empty : string.Empty;
    public bool CanReviewAssistantReply => CanCompose && ReplySourceCurrent && ComposerDirty;
    public bool CanConfirmAssistantReply => CanReviewAssistantReply && replyReview?.IsCurrent == true;

    public Task ReplyToAnswerAsync(ConversationMessage message, Func<bool>? presenterAdmission = null) => RunConversationAsync((target, live) =>
    {
        if (!CanReplySource(message) || presenterAdmission?.Invoke() == false)
        {
            assistantReply = true;
            InvalidateReplySource();
            RememberUnsent();
            throw new ConversationRecoveryException("Choose the answer from the currently displayed conversation before replying. Nothing was sent.");
        }
        ClearAssistantReply();
        ClearHistoryContext();
        ClearMixedContext();
        var page = conversationPage;
        var completed = completedConversationMessage;
        var control = access.ControlRevision;
        var selection = selectionEpoch;
        assistantReply = true;
        replySource = message;
        replySourceAdmission = () => live() && access.CanControl && access.ControlRevision == control
            && presenterAdmission?.Invoke() != false
            && selectionEpoch == selection && selected == target && target.Authority.IsActive
            && ReferenceEquals(conversationPage, page) && ReferenceEquals(completedConversationMessage, completed)
            && ObservedConversationMessages.Any(row => ReferenceEquals(row, message));
        replyWorkflow = conversation!.CreateReplyContextWorkflow();
        RememberUnsent();
        conversationStatus = "Type your reply, then check it and confirm. Nothing has been sent.";
        return Task.CompletedTask;
    }, replyOperation: true);

    private bool CanReplySource(ConversationMessage message) => access.CanControl && selected?.Authority.IsActive == true
        && message.AssistantResponse is not null && ObservedConversationMessages.Any(row => ReferenceEquals(row, message));

    public Task ReviewAssistantReplyAsync() => RunConversationAsync(async (target, live) =>
    {
        RetireReplyReview();
        if (!ReplySourceCurrent)
        { throw new ConversationRecoveryException("The answer you're replying to is no longer displayed. Cancel the reply or choose the answer again. Nothing was sent."); }
        var source = replySource!;
        var version = replyRevision;
        var buffer = composerBufferRevision;
        var body = composerBody;
        bool Original() => live() && ReplySourceCurrent && replyRevision == version && composerBufferRevision == buffer
            && string.Equals(composerBody, body, StringComparison.Ordinal);
        try
        {
            replyReview = await (replyWorkflow ?? throw new InvalidOperationException("Choose an exact answer again."))
                .ReviewReplyAsync(target, body, source, Original, lifetime.Token);
            conversationStatus = $"Check {AssistantNameDisplay.Current.Name}'s earlier answer and your reply, then confirm to send. "
                + "Your earlier message isn't included.";
        }
        catch
        {
            InvalidateReplySource();
            throw;
        }
    }, replyOperation: true);

    public Task ConfirmAssistantReplyAsync() => RunConversationAsync(async (_, live) =>
    {
        var review = replyReview ?? throw new ConversationRecoveryException("Review the answer you're replying to and your unchanged reply before confirming. Nothing was sent.");
        var body = composerBody;
        try
        {
            var receipt = await (replyWorkflow ?? throw new InvalidOperationException("The reply workflow was retired."))
                .ConfirmReplyAsync(review, () => live() && ReplySourceCurrent, lifetime.Token);
            if (!live() || !ReplySourceCurrent)
            { throw new OperationCanceledException("The original reply presentation was revoked."); }
            PublishConversationCompletion(receipt.Message);
            if (string.Equals(composerBody, body, StringComparison.Ordinal))
            { composerBody = string.Empty; Interlocked.Increment(ref composerBufferRevision); }
            ClearAssistantReply();
            RememberUnsent();
            conversationStatus = receipt.Message.AssistantResponse is null
                ? $"{AssistantNameDisplay.Current.Name} didn't answer your reply (" + receipt.Message.Outcome + ", " + receipt.Message.Reason + ")."
                : string.Empty;
        }
        catch
        {
            InvalidateReplySource();
            throw;
        }
        finally { RetireReplyReview(); }
    }, submission: true, replyOperation: true);

    public void CancelAssistantReply()
    {
        ClearAssistantReply();
        RememberUnsent();
        conversationStatus = string.Empty;
        NotifyConversation();
    }

    private void RetireReplyReview()
    {
        replyRevision++;
        replyWorkflow?.Retire();
        replyReview?.Dispose();
        replyReview = null;
    }

    private void InvalidateReplySource()
    {
        RetireReplyReview();
        replySource = null;
        replySourceAdmission = static () => false;
    }

    private void ClearAssistantReply()
    {
        InvalidateReplySource();
        replyWorkflow?.Dispose();
        replyWorkflow = null;
        assistantReply = false;
    }

    private void NotifyAssistantReply()
    {
        if (assistantReply && !ReplySourceCurrent) { InvalidateReplySource(); }
        if (replyReview is { IsCurrent: false }) { RetireReplyReview(); }
        foreach (var name in new[] { nameof(HasAssistantReply), nameof(CanReplyToAnswer), nameof(ReplySourceText),
            nameof(ReplyReviewText), nameof(CanReviewAssistantReply), nameof(CanConfirmAssistantReply) })
        { OnPropertyChanged(name); }
    }
}
