using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using SuggestionOperation = Kora.Core.Commands.ModelMemoryProposalVoiceCommand.OperationKind;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private ModelMemoryProposalVoiceCapture? modelMemoryProposalVoice;
    private bool modelMemoryProposalVoiceBusy;
    public event Func<ModelMemoryProposalVoiceCapture, Task<bool>>? ModelMemoryProposalVoiceRequested;

    public sealed class ModelMemoryProposalVoiceCapture
    {
        private readonly Func<bool> authority;
        private Func<bool>? current;
        private Func<SuggestionOperation, Task<bool>>? execute;
        private Action? cancel;

        internal ModelMemoryProposalVoiceCapture(EvidenceConversationCapture conversation,
            Func<bool> authority, long input, long surface)
        {
            Conversation = conversation;
            this.authority = authority;
            InputRevision = input;
            SurfaceRevision = surface;
        }

        public EvidenceConversationCapture Conversation { get; }
        public bool HasAuthority => authority();
        public bool IsAdmitted => HasAuthority && InputAdmission();
        public bool IsCurrent => IsAdmitted && current?.Invoke() == true;
        internal long InputRevision { get; }
        internal long SurfaceRevision { get; set; }
        internal Func<bool> InputAdmission { get; set; } = static () => false;
        internal string Readback { get; private set; } = string.Empty;
        internal bool Accepted { get; set; }

        public bool TryBind(Func<bool> admitted, Func<SuggestionOperation, Task<bool>> operation,
            Action retire, string readback)
        {
            if (current is not null || !IsAdmitted || !admitted()) { return false; }
            current = admitted;
            execute = operation;
            cancel = retire;
            Readback = readback;
            return true;
        }

        internal Task<bool> ExecuteAsync(SuggestionOperation operation) => execute!(operation);
        internal void Cancel() => cancel?.Invoke();
    }

    private async Task ExecuteModelMemoryProposalVoiceAsync(ModelMemoryProposalVoiceCommand command)
    {
        var refused = $"Memory suggestion was not confirmed. Choose an Active conversation in Sessions and read its answers. "
            + $"Say {AssistantName}, review memory suggestion, inspect the value and source on screen, "
            + "then separately accept memory suggestion and save memory suggestion, or reject memory suggestion "
            + "or cancel memory suggestion. Check Session memories before retrying; no save or rollback is claimed.";
        if (modelMemoryProposalVoiceBusy) { Transcript = refused; return; }
        modelMemoryProposalVoiceBusy = true;
        var origin = HostActivity.RequireCurrent().Request.Origin;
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
        bool Authority() => !disposed && origin == RequestOrigin.ActivatedVoice && command.IsActivated
            && IsClipboardEligible(origin, call) && CanRevealPrivatePresentation
            && isAssistantNameAvailable && name == assistantNameConfiguration.Get().Revision
            && privacy == privacyObservation.Current.TopologyRevision && owner == auditImpactOwnerRevision()
            && IsVoiceEnabled && HasVoiceConsent && voiceOwnershipEligible()
            && voiceOwner == Interlocked.Read(ref voiceOwnershipBindingRevision)
            && voice == Volatile.Read(ref voiceRecoveryRevision)
            && !IsResponseInteractionPending && composerDictation?.IsActive != true
            && promptInputVoice?.IsActive != true && questionVoiceReplies?.IsActive != true
            && activeCustomizationVoice is null && ReferenceEquals(binding, evidenceVoiceSelection)
            && selection?.IsCurrent() == true
            && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls);
        bool CurrentInput() => Authority() && input == Interlocked.Read(ref approvalPreparationRevision)
            && surface == Interlocked.Read(ref workspaceSurfaceInputRevision);
        var active = modelMemoryProposalVoice;
        modelMemoryProposalVoice = null;
        var terminal = refused;
        var keep = false;
        var failed = false;
        try
        {
            await OnFileAnswerUiAsync(() => selection = binding?.Invoke());
            if (!CurrentInput() || !IsSpeechResponseEnabled || command.Operation == SuggestionOperation.Invalid) { return; }
            if (command.Operation == SuggestionOperation.Review)
            {
                await OnFileAnswerUiAsync(() => active?.Cancel());
                active = new(selection!, Authority, input, surface) { InputAdmission = CurrentInput };
                var prepared = false;
                await OnFileAnswerUiAsync(async () =>
                {
                    using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()),
                        selection!.Target.Authority.SessionId, new(Guid.NewGuid()), origin),
                        HostActivityLayer.Application, HostOperation.Request);
                    var handler = ModelMemoryProposalVoiceRequested;
                    if (handler is not null) { prepared = await handler(active); }
                    activity.Complete(prepared ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                });
                if (!prepared || !active.IsCurrent) { return; }
            }
            else
            {
                if (active is null || active.InputRevision != input || active.SurfaceRevision + 1 != surface
                    || !active.HasAuthority) { return; }
                active.SurfaceRevision = surface;
                active.InputAdmission = CurrentInput;
                if (!active.IsCurrent) { return; }
                if (command.Operation == SuggestionOperation.Cancel)
                { terminal = "Memory suggestion cancelled without saving."; return; }
                if (command.Operation == SuggestionOperation.Save && !active.Accepted
                    || command.Operation == SuggestionOperation.Accept && active.Accepted) { return; }
                if (!await Execute(command.Operation)) { return; }
                if (command.Operation is SuggestionOperation.Save or SuggestionOperation.Reject)
                {
                    terminal = command.Operation == SuggestionOperation.Save
                        ? "This exact Session memory was saved. No memory use or tools were granted."
                        : "Memory suggestion rejected without saving its body.";
                    return;
                }
                active.Accepted = true;
            }
            var next = active.Accepted ? "save memory suggestion" : "accept memory suggestion";
            var readback = active.Readback + (active.Accepted ? "Accepted, not saved. " : "Not accepted or saved. ")
                + "Say exactly " + next + " or cancel memory suggestion. "
                + $"To reject instead, separately say {AssistantName}, reject memory suggestion.";
            var reply = await SpeakExactQuestionAsync(readback, () => CurrentInput() && active.IsCurrent,
                new(next, "cancel memory suggestion"), CancellationToken.None);
            if (!CurrentInput() || !active.IsCurrent || !IsSpeechResponseEnabled) { return; }
            if (reply == false) { terminal = "Memory suggestion cancelled without saving."; return; }
            if (reply == true)
            {
                if (!await Execute(active.Accepted ? SuggestionOperation.Save : SuggestionOperation.Accept)) { return; }
                if (active.Accepted)
                {
                    terminal = "This exact Session memory was saved. No memory use or tools were granted.";
                    return;
                }
                active.Accepted = true;
                var saveReply = await SpeakExactQuestionAsync(active.Readback + "Accepted, not saved. "
                    + "Say exactly save memory suggestion or cancel memory suggestion. "
                    + $"To reject instead, separately say {AssistantName}, reject memory suggestion.",
                    () => CurrentInput() && active.IsCurrent,
                    new("save memory suggestion", "cancel memory suggestion"), CancellationToken.None);
                if (!CurrentInput() || !active.IsCurrent || !IsSpeechResponseEnabled) { return; }
                if (saveReply == false) { terminal = "Memory suggestion cancelled without saving."; return; }
                if (saveReply == true)
                {
                    if (await Execute(SuggestionOperation.Save))
                    { terminal = "This exact Session memory was saved. No memory use or tools were granted."; }
                    return;
                }
            }
            terminal = "Readback complete. Separately say " + (active.Accepted ? "save" : "accept")
                + " memory suggestion, reject memory suggestion or cancel memory suggestion.";
            keep = true;

            async Task<bool> Execute(SuggestionOperation operation)
            {
                var succeeded = false;
                await OnFileAnswerUiAsync(async () =>
                {
                    using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()),
                        active.Conversation.Target.Authority.SessionId, new(Guid.NewGuid()), origin),
                        HostActivityLayer.Application, HostOperation.Request);
                    succeeded = await active.ExecuteAsync(operation);
                    activity.Complete(succeeded ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                });
                return succeeded && CurrentInput();
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        { failed = true; }
        finally
        {
            try
            {
                if (keep) { modelMemoryProposalVoice = active; }
                else { await OnFileAnswerUiAsync(() => active?.Cancel()); }
            }
            finally
            {
                modelMemoryProposalVoiceBusy = false;
                if (failed) { ReportHostInteractionFailure(refused); }
                else { Transcript = terminal; }
            }
        }
    }
}
