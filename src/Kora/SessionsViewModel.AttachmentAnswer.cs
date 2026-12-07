using Kora.Application.Hosting;
using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    public Task OpenAttachmentAnswerAsync() => RunConversationAsync(async (target, live) =>
    {
        if (!target.Authority.IsActive || !access.CanControl || conversationHeld || conversationSourceHeld)
        { throw new InvalidOperationException("Select a current Active private conversation without unconfirmed submission holds."); }
        await (attachments ?? throw new InvalidOperationException("The retained attachment viewer is unavailable."))
            .OpenAnswer(target, conversation!, SubmitAttachmentAnswer, live, lifetime.Token);
        conversationStatus = $"Check the attached file, then confirm if you want {AssistantNameDisplay.Current.Name} to answer from it. Nothing is sent until you confirm.";
    });

    private async Task<ConversationSubmissionReceipt> SubmitAttachmentAnswer(SessionAttachmentAnswerReview review,
        Func<bool> live, CancellationToken token)
    {
        if (!CanCompose || selected != review.Target || !live())
        { throw new InvalidOperationException("The exact original conversation is unavailable or held."); }
        conversationBusy = true;
        busy = true;
        Notify();
        try
        {
            var receipt = await conversation!.SubmitAttachmentAnswerAsync(review, live, token);
            if (!live()) { throw new OperationCanceledException("The private attachment answer presentation was revoked."); }
            PublishConversationCompletion(receipt.Message);
            conversationStatus = receipt.Message.AssistantResponse is null
                ? $"{AssistantNameDisplay.Current.Name} couldn't answer your question about the attachment."
                : $"{AssistantNameDisplay.Current.Name} answered from the attachment. Check the quoted parts before relying on them.";
            return receipt;
        }
        catch (ConversationSubmissionUnconfirmedException)
        {
            conversationHeld = true;
            conversationStatus = $"{AssistantNameDisplay.Current.Name} isn't sure whether it answered your question about the attachment. Check the conversation before asking again.";
            throw;
        }
        finally
        {
            conversationBusy = false;
            busy = false;
            Notify();
        }
    }
}
