using Kora.Application.Diagnostics;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using HandoffOperation = Kora.Core.Commands.ProviderHandoffVoiceCommand.OperationKind;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private ProviderHandoffVoiceCapture? providerHandoffVoice;
    private bool providerHandoffVoiceBusy;
    public event Func<ProviderHandoffVoiceCapture, Task<bool>>? ProviderHandoffVoiceRequested;

    public sealed record ProviderHandoffVoiceResult(string Feedback, string? Readback = null);

    public sealed class ProviderHandoffVoiceCapture
    {
        private readonly Func<bool> authority;
        private Func<bool>? current;
        private Func<ProviderHandoffVoiceCommand, Task<ProviderHandoffVoiceResult>>? execute;
        private Action? retire;

        internal ProviderHandoffVoiceCapture(HostId<SessionIdentity> session, Func<bool> authority, long surface)
        { Session = session; this.authority = authority; SurfaceRevision = surface; }

        public HostId<SessionIdentity> Session { get; }
        public bool HasAuthority => authority();
        public bool IsCurrent => HasAuthority && current?.Invoke() == true;
        internal long SurfaceRevision { get; set; }
        internal bool Reviewed { get; set; }

        public bool TryBind(Func<bool> admitted,
            Func<ProviderHandoffVoiceCommand, Task<ProviderHandoffVoiceResult>> operation, Action cancel)
        {
            if (current is not null || !HasAuthority || !admitted()) { return false; }
            current = admitted;
            execute = operation;
            retire = cancel;
            return true;
        }

        internal Task<ProviderHandoffVoiceResult> Execute(ProviderHandoffVoiceCommand command) => execute!(command);
        internal void Retire() { Reviewed = false; retire?.Invoke(); }
    }

    private async Task ExecuteProviderHandoffVoice(ProviderHandoffVoiceCommand command)
    {
        if (providerHandoffVoiceBusy)
        { Transcript = "Another provider handoff voice operation is still finishing. Nothing was confirmed."; return; }
        providerHandoffVoiceBusy = true;
        try { await ExecuteProviderHandoffVoiceCore(command); }
        finally { providerHandoffVoiceBusy = false; }
    }

    private async Task ExecuteProviderHandoffVoiceCore(ProviderHandoffVoiceCommand command)
    {
        const string refused = "Provider handoff was not confirmed. Select its original conversation, "
            + "review provider handoff when private speech is permitted and no protected call is active, "
            + "then separately confirm provider handoff or decline provider handoff. No provider, sign-in or privacy setting changed.";
        var request = HostActivity.RequireCurrent().Request;
        var call = CallPolicyRevision;
        var voice = Volatile.Read(ref voiceRecoveryRevision);
        var privacy = privacyObservation.Current.TopologyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        var voiceOwner = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var input = Interlocked.Read(ref approvalPreparationRevision);
        var surface = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var binding = evidenceVoiceSelection;
        EvidenceConversationCapture? selection = null;
        bool Authority() => !disposed && request.Origin == RequestOrigin.ActivatedVoice
            && request.InvocationId is null && command.IsActivated && !IsProtectedCall
            && IsClipboardEligible(request.Origin, call) && CanRevealPrivatePresentation
            && isAssistantNameAvailable && name == assistantNameConfiguration.Get().Revision
            && privacy == privacyObservation.Current.TopologyRevision && owner == auditImpactOwnerRevision()
            && IsVoiceEnabled && HasVoiceConsent && voiceOwnershipEligible()
            && voiceOwner == Interlocked.Read(ref voiceOwnershipBindingRevision)
            && voice == Volatile.Read(ref voiceRecoveryRevision)
            && !IsResponseInteractionPending && composerDictation?.IsActive != true
            && promptInputVoice?.IsActive != true && questionVoiceReplies?.IsActive != true
            && activeCustomizationVoice is null && ReferenceEquals(binding, evidenceVoiceSelection)
            && selection?.IsCurrent() == true;
        bool CurrentInput() => Authority() && input == Interlocked.Read(ref approvalPreparationRevision)
            && surface == Interlocked.Read(ref workspaceSurfaceInputRevision)
            && IsSpeechResponseEnabled && EffectiveResponseMode != ResponseOutputMode.VisualOnly;
        var active = providerHandoffVoice;
        providerHandoffVoice = null;
        var keep = false;
        try
        {
            await OnFileAnswerUiAsync(() => selection = binding?.Invoke());
            if (!CurrentInput() || command.Operation == HandoffOperation.Invalid) { Transcript = refused; return; }
            if (active is not null)
            {
                if (!active.HasAuthority || active.SurfaceRevision + 1 != surface
                    || active.Session != selection!.Target.Authority.SessionId)
                { Transcript = refused; return; }
                active.SurfaceRevision = surface;
            }
            else
            {
                if (command.Operation != HandoffOperation.Review) { Transcript = refused; return; }
                active = new(selection!.Target.Authority.SessionId, Authority, surface);
                var prepared = false;
                await OnFileAnswerUiAsync(async () =>
                {
                    if (ProviderHandoffVoiceRequested is { } handler) { prepared = await handler(active); }
                });
                if (!prepared || !active.IsCurrent)
                {
                    Transcript = "Unavailable: no single pending qualified provider handoff for the selected conversation. Nothing was confirmed.";
                    return;
                }
            }
            if (!active.IsCurrent) { Transcript = refused; return; }
            if (command.Operation is HandoffOperation.Confirm or HandoffOperation.Remove && !active.Reviewed)
            { keep = true; Transcript = refused; return; }
            ProviderHandoffVoiceResult? result = null;
            await OnFileAnswerUiAsync(async () =>
            {
                if (CurrentInput() && active.IsCurrent) { result = await active.Execute(command); }
            });
            if (result is null) { Transcript = refused; return; }
            Transcript = result.Feedback;
            if (command.Operation is HandoffOperation.Confirm or HandoffOperation.Decline) { return; }
            while (true)
            {
                active.Reviewed = false;
                if (result.Readback is not { } readback || !CurrentInput() || !active.IsCurrent) { return; }
                var reply = await SpeakExactQuestionAsync(readback, () => CurrentInput() && active.IsCurrent,
                    command.Operation == HandoffOperation.Review
                        ? new ConfirmationReplyWindow("confirm provider handoff", "decline provider handoff")
                        : new ConfirmationReplyWindow("review provider handoff", "decline provider handoff"), CancellationToken.None);
                if (!CurrentInput() || !active.IsCurrent) { return; }
                active.Reviewed = command.Operation == HandoffOperation.Review;
                if (reply is not { } confirm)
                {
                    keep = true;
                    Transcript = command.Operation == HandoffOperation.Remove
                        ? "Evidence removed. Fresh readback complete; separately review provider handoff before confirming."
                        : "Readback complete. Separately confirm provider handoff or decline provider handoff.";
                    return;
                }
                var next = !confirm ? HandoffOperation.Decline
                    : active.Reviewed ? HandoffOperation.Confirm : HandoffOperation.Review;
                command = new(next, [], true);
                result = null;
                await OnFileAnswerUiAsync(async () =>
                {
                    if (CurrentInput() && active.IsCurrent) { result = await active.Execute(command); }
                });
                if (result is null) { Transcript = refused; return; }
                Transcript = result.Feedback;
                if (next != HandoffOperation.Review) { return; }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Reviewing an exact provider handoff by voice");
            ReportHostInteractionFailure("Provider handoff is unconfirmed. Inspect the original conversation and host receipts. No success, rollback or automatic retry is claimed.");
        }
        finally
        {
            if (keep) { providerHandoffVoice = active; }
            else { await OnFileAnswerUiAsync(() => active?.Retire()); }
        }
    }
}
