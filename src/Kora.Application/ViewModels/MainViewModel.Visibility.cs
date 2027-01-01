using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Tools;
using Kora.Tools.Presentation;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<SurfaceVisibility, Func<bool>, bool>? visibilityPresenter;

    public void BindVisibilityPresenter(Func<SurfaceVisibility, Func<bool>, bool> present) =>
        visibilityPresenter = present;

    private async Task ExecuteVisibilityAsync(SurfaceVisibility action, string text, SecurityAuditInitiator initiator,
        ManualCallInput? original)
    {
        var input = original ?? CaptureManualCallInput(OriginalOrigin(initiator), CallPolicyRevision);
        var revision = Interlocked.Increment(ref workspaceSurfaceInputRevision);
        var source = chatCommandCapture.Value?.SourceCurrent;
        var command = CommandText;
        bool Current() => input.NavigationInitiallyAdmitted && input.Eligible() && input.Revision == CallPolicyRevision
            && input.NavigationOwnerRevision == auditImpactOwnerRevision()
            && input.OwnershipBindingRevision == Interlocked.Read(ref settingsOwnershipBindingRevision)
            && input.AssistantNameRevision == assistantNameConfiguration.Get().Revision
            && revision == Interlocked.Read(ref workspaceSurfaceInputRevision)
            && string.Equals(command, CommandText, StringComparison.Ordinal) && source?.Invoke() != false
            && (initiator == SecurityAuditInitiator.TypedCommand && input.Origin == RequestOrigin.LocalUi
                || initiator == SecurityAuditInitiator.VoiceCommand && input.Origin == RequestOrigin.ActivatedVoice
                    && isAssistantNameAvailable && HasCurrentNameActivation(text));
        var reply = await SetVisibility.ExecuteAsync(action, Current,
            (target, admitted, token) => PresentVisibilityAsync(target, admitted, initiator, token), CancellationToken.None);
        if (reply.Outcome != CapabilityOutcome.Succeeded)
        {
            var message = action == SurfaceVisibility.ShowPresence && !IsPresenceDisplayEnabled
                ? "Presence is off. Turn on Show presence in Settings > Appearance first."
                : $"I couldn't confirm that change. Use the unlocked app outside a call, or start the voice command with {AssistantName}.";
            Transcript = message;
            CaptureChatCommandReply(AssistantState.Failure, "Visibility", message, marksCurrentResponse: false);
        }
    }

    public Task<bool> PresentModelVisibilityAsync(SurfaceVisibility action, Func<bool> admitted, CancellationToken token) =>
        PresentVisibilityAsync(action, admitted, SecurityAuditInitiator.ModelSuggestion, token);

    private async Task<bool> PresentVisibilityAsync(SurfaceVisibility action, Func<bool> admitted,
        SecurityAuditInitiator initiator, CancellationToken token)
    {
        var owner = settingsOwnershipRevision();
        var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var call = CallPolicyRevision;
        var presenter = visibilityPresenter;
        bool Current() => !token.IsCancellationRequested && admitted() && CanRevealPrivatePresentation && IsHostInputEligible
            && !IsProtectedCall && call == CallPolicyRevision && settingsOwnershipRevision() == owner
            && binding == Interlocked.Read(ref settingsOwnershipBindingRevision)
            && ReferenceEquals(presenter, visibilityPresenter)
            && (action != SurfaceVisibility.ShowPresence || IsPresenceDisplayEnabled)
            && (action != SurfaceVisibility.ShowWindow || IsVisualResponseVisible);
        var completed = false;
        await uiDispatcher.InvokeAsync(async () =>
        {
            var request = HostActivity.RequireCurrent().Request;
            if (presenter is null || request.InvocationId is not null
                || request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || !Current()) { return; }
            var audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation, SurfaceVisibilityTool.Id,
                initiator, SurfaceVisibilityTool.Name(action));
            var outcome = SecurityAuditOutcome.Failed;
            try
            {
                if (!Current()) { outcome = SecurityAuditOutcome.Cancelled; return; }
                if (action == SurfaceVisibility.ShowPresence && State == AssistantState.Hidden)
                { State = AssistantState.Information; }
                completed = Current() && presenter(action, Current);
                if (completed) { outcome = SecurityAuditOutcome.Succeeded; }
            }
            finally { await CompleteAuditAsync(audit, outcome); }
        });
        return completed;
    }
}
