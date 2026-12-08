using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using MixedOperation = Kora.Core.Commands.MixedContextVoiceCommand.OperationKind;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private MixedContextVoiceCapture? mixedContextVoice;
    private bool mixedContextVoiceBusy;
    private Func<EvidenceConversationCapture?>? mixedContextVoiceSelection;
    public event Func<MixedContextVoiceCapture, Task<bool>>? MixedContextVoiceRequested;

    public void BindMixedContextVoiceSelection(Func<EvidenceConversationCapture?>? capture) =>
        mixedContextVoiceSelection = capture;

    public sealed record MixedContextVoiceResult(string Feedback, string? Readback = null,
        bool CanConfirm = false, ConversationSubmissionReceipt? Receipt = null)
    {
        public Func<bool> ReviewCurrent { get; init; } = static () => true;
    }

    public sealed class MixedContextVoiceCapture
    {
        private readonly Func<bool> authority;
        private Func<bool>? current;
        private Func<MixedContextVoiceCommand, Task<MixedContextVoiceResult>>? execute;
        private Action? cancel;

        internal MixedContextVoiceCapture(EvidenceConversationCapture conversation, Func<bool> authority,
            long input, long surface, MixedOperation openingOperation)
        {
            Conversation = conversation;
            this.authority = authority;
            InputRevision = input;
            SurfaceRevision = surface;
            OpeningOperation = openingOperation;
        }

        public EvidenceConversationCapture Conversation { get; }
        public MixedOperation OpeningOperation { get; }
        public bool HasAuthority => authority();
        public bool IsAdmitted => HasAuthority && InputAdmission();
        public bool IsCurrent => IsAdmitted && current?.Invoke() == true;
        internal long InputRevision { get; }
        internal long SurfaceRevision { get; set; }
        internal Func<bool> InputAdmission { get; set; } = static () => false;
        internal Func<bool>? Reviewed { get; set; }

        public bool TryBind(Func<bool> admitted, Func<MixedContextVoiceCommand, Task<MixedContextVoiceResult>> operation,
            Action retire)
        {
            if (current is not null || !IsAdmitted || !admitted()) { return false; }
            current = admitted;
            execute = operation;
            cancel = retire;
            return true;
        }

        internal Task<MixedContextVoiceResult> ExecuteAsync(MixedContextVoiceCommand command) => execute!(command);
        internal void Cancel() => cancel?.Invoke();
    }

    private async Task ExecuteMixedContextVoiceAsync(MixedContextVoiceCommand command)
    {
        const string refused = "Context answer was not confirmed. Select an Active conversation in Sessions and read it, "
            + "then use the current activation name and context answer open, context follow-up open for earlier messages and a new question, or context advisory open for the latest displayed history advisory. Choose the numbered sources and question, "
            + "review context answer, then separately confirm context answer or cancel context answer. No answer claimed.";
        if (mixedContextVoiceBusy) { Transcript = refused; return; }
        mixedContextVoiceBusy = true;
        var origin = HostActivity.RequireCurrent().Request.Origin;
        var call = CallPolicyRevision;
        var voice = Volatile.Read(ref voiceRecoveryRevision);
        var privacy = privacyObservation.Current.TopologyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        var voiceOwner = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var input = Interlocked.Read(ref approvalPreparationRevision);
        var surface = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var binding = mixedContextVoiceSelection;
        EvidenceConversationCapture? selection = null;
        bool Authority() => origin == RequestOrigin.ActivatedVoice && command.IsActivated
            && IsClipboardEligible(origin, call) && CanRevealPrivatePresentation
            && isAssistantNameAvailable && name == assistantNameConfiguration.Get().Revision
            && privacy == privacyObservation.Current.TopologyRevision && owner == auditImpactOwnerRevision()
            && IsVoiceEnabled && HasVoiceConsent && voiceOwnershipEligible()
            && voiceOwner == Interlocked.Read(ref voiceOwnershipBindingRevision)
            && voice == Volatile.Read(ref voiceRecoveryRevision)
            && !IsResponseInteractionPending && composerDictation?.IsActive != true
            && promptInputVoice?.IsActive != true && questionVoiceReplies?.IsActive != true
            && activeCustomizationVoice is null && ReferenceEquals(binding, mixedContextVoiceSelection)
            && selection?.IsCurrent() == true
            && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls);
        bool CurrentInput() => Authority() && input == Interlocked.Read(ref approvalPreparationRevision)
            && surface == Interlocked.Read(ref workspaceSurfaceInputRevision);
        MixedContextVoiceCapture? active = null;
        var terminal = refused;
        var failed = false;
        var keep = false;
        try
        {
            await OnFileAnswerUiAsync(() => selection = binding?.Invoke());
            active = mixedContextVoice;
            mixedContextVoice = null;
            if (!CurrentInput() || !IsSpeechResponseEnabled || command.Operation == MixedOperation.Invalid) { return; }
            if (command.Operation is MixedOperation.Open or MixedOperation.AdvisoryOpen or MixedOperation.FollowUpOpen)
            {
                await OnFileAnswerUiAsync(() => active?.Cancel());
                active = new(selection!, Authority, input, surface, command.Operation) { InputAdmission = CurrentInput };
                var prepared = false;
                await OnFileAnswerUiAsync(async () =>
                {
                    using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()),
                        selection!.Target.Authority.SessionId, new(Guid.NewGuid()), origin),
                        HostActivityLayer.Application, HostOperation.Request);
                    var handler = MixedContextVoiceRequested;
                    if (handler is not null) { prepared = await handler(active); }
                    activity.Complete(prepared ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                });
                if (!prepared || !active.IsCurrent) { return; }
                terminal = command.Operation is MixedOperation.AdvisoryOpen
                    ? "Advisory context selection opened. Choose displayed context history numbers, then review context answer. Your original question and unsent message are unchanged."
                    : command.Operation is MixedOperation.FollowUpOpen
                    ? "History follow-up selection opened. Choose displayed context history numbers, set context question, then review context answer. Your unsent message is unchanged."
                    : "Context selection opened. Choose displayed history, memory and instruction numbers, "
                        + "set context question, then review context answer. Your unsent message is unchanged.";
                keep = true;
                return;
            }
            if (active is null || active.InputRevision != input || active.SurfaceRevision + 1 != surface
                || !active.HasAuthority) { return; }
            active.SurfaceRevision = surface;
            active.InputAdmission = CurrentInput;
            if (!active.IsCurrent) { return; }
            if (command.Operation == MixedOperation.Cancel)
            {
                terminal = "Context answer cancelled. Your unsent message is unchanged.";
                return;
            }
            if (command.Operation == MixedOperation.Confirm && active.Reviewed?.Invoke() != true) { return; }
            MixedContextVoiceResult? result = null;
            async Task Execute(MixedContextVoiceCommand operation)
            {
                await OnFileAnswerUiAsync(async () =>
                {
                    using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()),
                        active.Conversation.Target.Authority.SessionId, new(Guid.NewGuid()), origin),
                        HostActivityLayer.Application, HostOperation.Request);
                    result = await active.ExecuteAsync(operation);
                    activity.Complete(HostOperationOutcome.Completed);
                });
            }
            await Execute(command);
            terminal = result!.Feedback;
            if (!CurrentInput() || !active.IsCurrent) { return; }
            if (command.Operation == MixedOperation.Confirm) { return; }
            active.Reviewed = null;
            if (result.Readback is { } readback)
            {
                var reviewed = result.ReviewCurrent;
                bool ReviewCurrent() => CurrentInput() && active.IsCurrent && reviewed();
                bool? reply = null;
                if (result.CanConfirm)
                {
                    reply = await SpeakExactQuestionAsync(readback, ReviewCurrent,
                        new("confirm context answer", "cancel context answer"), CancellationToken.None);
                }
                else { await SpeakExactQuestionAsync(readback, ReviewCurrent, CancellationToken.None); }
                if (!ReviewCurrent() || !IsSpeechResponseEnabled) { return; }
                if (reply == false)
                {
                    terminal = "Context answer cancelled. Your unsent message is unchanged.";
                    return;
                }
                active.Reviewed = reviewed;
                if (reply == true)
                {
                    await Execute(new(MixedOperation.Confirm, [], null, true));
                    terminal = result!.Feedback;
                    return;
                }
                if (result.CanConfirm && AreConversationalRepliesEnabled) { return; }
                terminal = result.CanConfirm
                    ? "Readback complete. Separately say confirm context answer or cancel context answer."
                    : "Readback complete. Over budget: omit an optional numbered whole context item or cancel context answer.";
            }
            keep = true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            failed = true;
        }
        finally
        {
            try
            {
                if (keep && active!.IsCurrent) { mixedContextVoice = active; }
                else { await OnFileAnswerUiAsync(() => active?.Cancel()); }
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException
                or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
            {
                failed = true;
            }
            finally { mixedContextVoiceBusy = false; }
            if (failed) { ReportHostInteractionFailure(refused); }
            else { Transcript = terminal; }
        }
    }
}
