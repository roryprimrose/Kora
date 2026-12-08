using Kora.Application.ViewModels;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal async Task<bool> ReviewMemoryContextVoiceAsync(MainViewModel.MemoryContextVoiceCapture capture,
        Func<bool> admitted)
    {
        var origin = HostActivity.RequireCurrent().Request.Origin;
        if (origin != RequestOrigin.ActivatedVoice || !admitted() || !CanCompose
            || selected != capture.Target)
        { throw new ConversationRecoveryException("Choose an Active conversation in Sessions before reviewing a memory answer. Nothing was sent."); }
        var target = RequireSelected();
        var epoch = selectionEpoch;
        var workflow = (memories ?? throw new InvalidOperationException("Memory management is unavailable.")).CreateContextWorkflow();
        bool Current() => admitted() && !closed && access.CanInspect && access.CanControl
            && selectionEpoch == epoch && selected == target && !conversationHeld && !conversationSourceHeld;
        try
        {
            var review = await workflow.ReviewAsync(target, capture.Selection, capture.Question, Current, lifetime.Token, origin);
            async Task<ConversationSubmissionReceipt?> Confirm()
            {
                ConversationSubmissionReceipt? result = null;
                await RunConversationAsync(async (_, live) =>
                {
                    if (!Current() || !review.Current)
                    { throw new ConversationRecoveryException("The selected memories or conversation changed. Review again. Nothing was confirmed."); }
                    var receipt = await conversation!.SubmitMemoryContextAsync(workflow, review, () => live() && Current(), lifetime.Token);
                    if (!live() || !Current()) { throw new OperationCanceledException("The original voice memory presentation changed."); }
                    PublishConversationCompletion(receipt.Message);
                    conversationStatus = receipt.Message.AssistantResponse is null
                        ? $"{AssistantNameDisplay.Current.Name} did not answer. Read its outcome in this conversation." : string.Empty;
                    result = receipt;
                }, submission: true, origin: origin, requireOriginalInput: true);
                return result;
            }
            if (capture.TryBind(() => Current() && review.Current, Confirm, workflow.Dispose)) { return true; }
            workflow.Dispose();
            return false;
        }
        catch
        {
            workflow.Dispose();
            throw;
        }
    }
}
