using Kora.Application.Hosting;
using Kora.Core;
using Kora.Core.Artifacts;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private AutomationConversationService? automationConversation;

    internal void BindAutomationConversation(AutomationConversationService service) => automationConversation = service;

    internal AutomationConversationService.Input? CaptureAutomation(string text, SessionWorkspaceEntry? source,
        RequestOrigin origin, bool dictated = false) =>
        string.IsNullOrWhiteSpace(text) || IsRetiredNewRequestCommand(text) ? null
            : automationConversation?.Capture(ArtifactCommandRouter.RemoveActivationPrefix(text.Trim(), AssistantName),
                source, origin, dictated);

    internal void RetireAutomation() => automationConversation?.Retire();

    internal async Task SubmitChatAutomation(AutomationConversationService.Input input, SessionWorkspaceEntry source,
        Func<bool> presented, Func<string, Action> show, CancellationToken token, Func<bool>? sourceCurrent = null,
        Action? consume = null)
    {
        if (input.Source != source || input.Origin != RequestOrigin.LocalUi)
        { throw new InvalidOperationException("The original chat input changed."); }
        var original = CaptureManualCallInput(RequestOrigin.LocalUi, CallPolicyRevision);
        var admitted = CaptureSessionNavigationEligibility(original);
        bool Current() => presented() && admitted() && CanRevealPrivatePresentation && !IsProtectedCall;
        var service = automationConversation!;
        var reply = await service.Execute(input, Current, token, FocusManagementQuestion, consume);
        if (!Current() || !service.IsCurrent(input)) { throw new OperationCanceledException(token); }
        var clear = show(reply.Text);
        service.Presented(input, reply, () => uiDispatcher.Post(clear),
            () => original.Revision == CallPolicyRevision && sourceCurrent?.Invoke() != false);
    }

    private async Task PresentAutomation(AutomationConversationService.Input input, ManualCallInput original,
        ForegroundConversationTarget? foreground)
    {
        var service = automationConversation!;
        var admitted = CaptureSessionNavigationEligibility(original);
        var voice = original.Origin == RequestOrigin.ActivatedVoice;
        var foregroundRevision = Interlocked.Read(ref foregroundConversationRevision);
        bool Current() => input.Origin == original.Origin && input.Source == foreground?.Entry
            && admitted() && CanRevealPrivatePresentation && !IsProtectedCall
            && (foreground?.IsCurrent ?? voice) && original.WakeActivationCurrent?.Invoke() != false
            && original.OwnershipBindingRevision == Interlocked.Read(ref settingsOwnershipBindingRevision)
            && original.RoutingVoiceOwnerRevision == Interlocked.Read(ref voiceOwnershipBindingRevision);
        if (!Current())
        {
            if (CanRevealPrivatePresentation && !IsResponseInteractionPending)
            { ShowInformation("Management is unavailable.", "Use the active chat outside a call and finish any pending decision first."); }
            return;
        }
        try
        {
            var reply = await service.Execute(input, Current, CancellationToken.None, FocusManagementQuestion);
            bool Live() => Current() && service.IsCurrent(input);
            if (!Live()) { return; }
            if (voice && reply.Review is not null)
            {
                await SpeakExactQuestionAsync(reply.Text, Live, CancellationToken.None);
                if (!Live()) { return; }
            }
            PresentResponse(AssistantState.Information, "Session management", reply.Text,
                refreshOutput: !voice || reply.Review is null);
            var shown = Interlocked.Read(ref webResponseRevision);
            service.Presented(input, reply, () => uiDispatcher.Post(() =>
            {
                if (disposed || shown != Interlocked.Read(ref webResponseRevision)) { return; }
                RetireCurrentResponseSpeech();
                ResponseTitle = string.Empty;
                ResponseBody = string.Empty;
            }), () => original.Revision == CallPolicyRevision && original.AssistantNameRevision == assistantNameConfiguration.Get().Revision
                && foregroundRevision == Interlocked.Read(ref foregroundConversationRevision)
                && foreground?.IsResourceCurrent != false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or OperationCanceledException or UnauthorizedAccessException or TimeoutException)
        {
            service.ReportFailure(exception);
            if (Current())
            {
                ShowFailure("I couldn't confirm the request.",
                    "Check Automations or the original session before repeating it. For a voice review, enable speech or use the active chat.");
            }
        }
    }

    private async Task<bool> FocusManagementQuestion(HostQuestionKey key, Func<bool> current, Func<Task<bool>> validate,
        CancellationToken token)
    {
        var owner = pendingQuestionNavigation;
        var binding = Interlocked.Read(ref pendingQuestionNavigationRevision);
        var origin = HostActivity.RequireCurrent().Request.Origin;
        var continuation = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Presentation, origin);
        var focused = false;
        await uiDispatcher.InvokeAsync(async () =>
        {
            using var activity = continuation();
            bool Live() => current() && !token.IsCancellationRequested && ReferenceEquals(owner, pendingQuestionNavigation)
                && binding == Interlocked.Read(ref pendingQuestionNavigationRevision);
            if (Live() && owner?.CaptureFocus(key.Request.SessionId.Value, key.Request.TaskId.Value) is { } focus)
            {
                if (origin == RequestOrigin.ActivatedVoice)
                { await SpeakExactQuestionAsync("Open the original question. Answer separately in its session.", Live, token); }
                focused = Live() && await validate() && Live() && await focus.FocusAsync(Live) && Live();
            }
            activity.Complete(focused ? HostOperationOutcome.Completed : HostOperationOutcome.Cancelled);
        });
        return focused;
    }
}
