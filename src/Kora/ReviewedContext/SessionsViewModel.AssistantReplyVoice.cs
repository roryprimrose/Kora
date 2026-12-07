using Kora.Application.Hosting;
using Kora.Application.Hosting.ReviewedContext;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal const string OlderNativeReplyRefusal = "Another answer is selected for Reply. "
        + "Use the native Reply controls, or choose Cancel reply before replying to the latest answer by voice. Nothing was sent.";

    private ConversationMessage? LatestReplyVoiceSource => ObservedConversationMessages
        .Where(CanReplySource).MaxBy(message => message.Sequence);

    internal async Task<AssistantReplyVoiceReview> ReviewAssistantReplyVoiceAsync(string body, Func<bool> admitted)
    {
        var origin = HostActivity.RequireCurrent().Request.Origin;
        SessionConversationService.RequireOriginalSource(origin);
        if (origin != RequestOrigin.ActivatedVoice || !CanCompose || !admitted())
        { throw new ConversationRecoveryException("Choose an Active conversation in Sessions and read its answers before replying by voice. Nothing was sent."); }
        var source = LatestReplyVoiceSource
            ?? throw new ConversationRecoveryException($"The displayed page has no saved answer from {AssistantNameDisplay.Current.Name}. Read a page with an answer before replying. Nothing was sent.");
        if (assistantReply && (!ReplySourceCurrent || !ReferenceEquals(replySource, source)))
        { throw new ConversationRecoveryException(OlderNativeReplyRefusal); }
        var target = RequireSelected();
        var page = conversationPage;
        var completed = completedConversationMessage;
        var control = access.ControlRevision;
        var selection = selectionEpoch;
        var nativeReply = replyRevision;
        bool Current() => !closed && admitted() && access.CanInspect && access.CanControl
            && !conversationHeld && !conversationSourceHeld && access.ControlRevision == control
            && selectionEpoch == selection && selected == target && target.Authority.IsActive
            && ReferenceEquals(conversationPage, page) && ReferenceEquals(completedConversationMessage, completed)
            && replyRevision == nativeReply && ReferenceEquals(LatestReplyVoiceSource, source)
            && (!assistantReply || ReplySourceCurrent && ReferenceEquals(replySource, source));
        var workflow = conversation!.CreateReplyContextWorkflow();
        try
        {
            var review = await workflow.ReviewReplyAsync(target, body, source, Current, lifetime.Token);
            return new(workflow, review, Current, () => ConfirmAssistantReplyVoiceAsync(workflow, review, Current));
        }
        catch
        {
            workflow.Dispose();
            throw;
        }
    }

    private async Task<ConversationSubmissionReceipt?> ConfirmAssistantReplyVoiceAsync(MixedContextWorkflow workflow,
        ConversationHistoryReview review, Func<bool> admitted)
    {
        ConversationSubmissionReceipt? result = null;
        await RunConversationAsync(async (_, live) =>
        {
            if (!admitted() || !review.IsCurrent)
            { throw new OperationCanceledException("The latest answer or reply review changed. Nothing was confirmed."); }
            var receipt = await workflow.ConfirmReplyAsync(review, () => live() && admitted(), lifetime.Token);
            if (!live() || !admitted())
            { throw new OperationCanceledException("The original voice reply presentation was revoked."); }
            PublishConversationCompletion(receipt.Message);
            result = receipt;
            conversationStatus = receipt.Message.AssistantResponse is null
                ? $"{AssistantNameDisplay.Current.Name} did not answer your reply. Read its outcome in this conversation." : string.Empty;
        }, submission: true, origin: RequestOrigin.ActivatedVoice, replyOperation: true);
        return result;
    }

    internal sealed class AssistantReplyVoiceReview(MixedContextWorkflow workflow, ConversationHistoryReview review,
        Func<bool> current, Func<Task<ConversationSubmissionReceipt?>> confirm) : IDisposable
    {
        internal bool IsCurrent => current() && review.IsCurrent;
        internal string Text => IsCurrent ? review.Text : string.Empty;
        internal Task<ConversationSubmissionReceipt?> ConfirmAsync() => confirm();
        public void Dispose() { review.Dispose(); workflow.Dispose(); }
    }
}
