using Kora.Application.Hosting;
using Kora.Application.ViewModels;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private Task SubmitAutomation(MainViewModel main, AutomationConversationService.Input input, Func<bool> presented)
    {
        var revision = composerBufferRevision;
        return RunConversationAsync(async (target, live) =>
        {
            if (!live() || !presented() || !target.Authority.IsActive || revision != composerBufferRevision)
            { throw new ConversationRecoveryException("Use Send in the active chat. Nothing was submitted."); }
            // Leave the composer intact if the captured interaction expires before admission.
            void Consume()
            {
                composerBody = string.Empty;
                revision = Interlocked.Increment(ref composerBufferRevision);
                RememberUnsent();
            }
            bool Current() => live() && presented() && access.CanControl && revision == composerBufferRevision
                && !conversationHeld && !conversationSourceHeld;
            try
            {
                await main.SubmitChatAutomation(input, target, Current, ShowManagementStatus, lifetime.Token,
                    CaptureDraftPresentationEligibility(), Consume);
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
                or OperationCanceledException or UnauthorizedAccessException or TimeoutException)
            {
                Failure(logger, exception.GetType().Name);
                throw new ConversationRecoveryException(
                    "I couldn't confirm the request. Check Automations or the original session before repeating it.", exception);
            }
        }, requireOriginalInput: true);
    }

    private Action ShowManagementStatus(string text)
    {
        conversationStatus = text;
        var revision = Interlocked.Read(ref conversationStatusRevision);
        NotifyConversation();
        return () =>
        {
            if (closed || revision != Interlocked.Read(ref conversationStatusRevision)) { return; }
            conversationStatus = string.Empty;
            NotifyConversation();
        };
    }
}
