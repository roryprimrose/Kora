using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using ReplyOperation = Kora.Core.Commands.AssistantReplyVoiceCommand.OperationKind;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private AssistantReplyVoiceCapture? assistantReplyVoiceReview;
    private bool assistantReplyVoiceBusy;
    private Func<EvidenceConversationCapture?>? assistantReplyVoiceSelection;
    public event Func<AssistantReplyVoiceCapture, Task<bool>>? AssistantReplyVoiceRequested;

    public void BindAssistantReplyVoiceSelection(Func<EvidenceConversationCapture?>? capture) =>
        assistantReplyVoiceSelection = capture;

    public sealed class AssistantReplyVoiceCapture
    {
        private readonly Func<bool> eligible;
        private Func<bool>? nativeCurrent;
        private Func<Task<ConversationSubmissionReceipt?>>? confirm;
        private Action? cancel;

        internal AssistantReplyVoiceCapture(string body, EvidenceConversationCapture conversation,
            Func<bool> eligible, long input, long surface)
        {
            Body = body;
            Conversation = conversation;
            Request = new(new(Guid.NewGuid()), conversation.Target.Authority.SessionId,
                new(Guid.NewGuid()), RequestOrigin.ActivatedVoice);
            this.eligible = eligible;
            InputRevision = input;
            SurfaceRevision = surface;
        }

        public string Body { get; }
        public EvidenceConversationCapture Conversation { get; }
        public HostRequest Request { get; }
        public string? Refusal { get; set; }
        public bool IsAdmitted => eligible() && InputAdmission();
        public bool IsCurrent => IsAdmitted && nativeCurrent?.Invoke() == true;
        internal long InputRevision { get; }
        internal long SurfaceRevision { get; }
        internal Func<bool> InputAdmission { get; set; } = static () => false;

        public bool TryBind(Func<bool> current, Func<Task<ConversationSubmissionReceipt?>> execute, Action retire)
        {
            if (nativeCurrent is not null || !IsAdmitted || !current()) { return false; }
            nativeCurrent = current;
            confirm = execute;
            cancel = retire;
            return true;
        }

        internal Task<ConversationSubmissionReceipt?> ConfirmAsync() => confirm!();
        internal void Cancel() => cancel?.Invoke();
    }

    private async Task ExecuteAssistantReplyVoiceAsync(AssistantReplyVoiceCommand command)
    {
        const string refused = "Answer reply was not confirmed. Choose an Active conversation in Sessions and read its answers, "
            + "then use the current activation name and reply to latest answer followed by your message. "
            + "Review it on screen and separately confirm answer reply or cancel answer reply. No answer claimed.";
        var origin = HostActivity.RequireCurrent().Request.Origin;
        var call = CallPolicyRevision;
        var voice = Volatile.Read(ref voiceRecoveryRevision);
        var privacy = privacyObservation.Current.TopologyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        var voiceOwner = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var input = Interlocked.Read(ref approvalPreparationRevision);
        var surface = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var binding = assistantReplyVoiceSelection;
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
            && activeCustomizationVoice is null
            && ReferenceEquals(binding, assistantReplyVoiceSelection) && selection?.IsCurrent() == true
            && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls);
        bool CurrentInput() => Authority() && input == Interlocked.Read(ref approvalPreparationRevision)
            && surface == Interlocked.Read(ref workspaceSurfaceInputRevision);
        if (assistantReplyVoiceBusy) { Transcript = refused; return; }
        assistantReplyVoiceBusy = true;
        AssistantReplyVoiceCapture? active = null;
        var failed = false;
        var terminal = refused;
        try
        {
            await OnFileAnswerUiAsync(() => selection = binding?.Invoke());
            var previous = assistantReplyVoiceReview;
            assistantReplyVoiceReview = null;
            if (!CurrentInput() || !IsSpeechResponseEnabled || command.Operation == ReplyOperation.Invalid)
            {
                await OnFileAnswerUiAsync(() => previous?.Cancel());
                return;
            }
            if (command.Operation == ReplyOperation.Cancel)
            {
                await OnFileAnswerUiAsync(() => previous?.Cancel());
                terminal = "Voice answer reply cancelled. Your unsent message and native Reply selection are unchanged.";
                return;
            }
            if (command.Operation == ReplyOperation.Confirm)
            {
                if (previous is null || input != previous.InputRevision || surface != previous.SurfaceRevision + 1)
                {
                    await OnFileAnswerUiAsync(() => previous?.Cancel());
                    return;
                }
                active = previous;
                active.InputAdmission = CurrentInput;
                if (!active.IsCurrent) { return; }
            }
            else
            {
                await OnFileAnswerUiAsync(() => previous?.Cancel());
                active = new(command.Body!, selection!, Authority, input, surface) { InputAdmission = CurrentInput };
                var prepared = false;
                await OnFileAnswerUiAsync(async () =>
                {
                    using var activity = HostActivity.BeginRoot(active.Request, HostActivityLayer.Application, HostOperation.Request);
                    var handler = AssistantReplyVoiceRequested;
                    if (handler is not null) { prepared = await handler(active); }
                    activity.Complete(prepared ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                });
                if (!prepared || !CurrentInput() || !active.IsCurrent)
                {
                    terminal = active.Refusal ?? refused;
                    return;
                }
                var readback = (active.Conversation.Target.Metadata?.Name.Value ?? "Unnamed conversation") + ". "
                    + $"Replying to {AssistantName}'s latest answer on the displayed page. "
                    + "One local-only request, no tools. The earlier user message is not included. "
                    + "Your spoken reply is shown on screen and does not change your unsent message. "
                    + "The answer and reply will not be spoken. This review expires after 60 seconds. "
                    + $"A local answer requires existing model admission; otherwise {AssistantName} records why it could not answer. "
                    + "Say exactly confirm answer reply or cancel answer reply.";
                var reply = await SpeakExactQuestionAsync(readback, () => CurrentInput() && active.IsCurrent,
                    new("confirm answer reply", "cancel answer reply"), CancellationToken.None);
                if (!CurrentInput() || !active.IsCurrent || !IsSpeechResponseEnabled) { return; }
                if (reply == false)
                {
                    terminal = "Voice answer reply cancelled. Your unsent message and native Reply selection are unchanged.";
                    return;
                }
                if (reply is null)
                {
                    if (!AreConversationalRepliesEnabled)
                    {
                        assistantReplyVoiceReview = active;
                        terminal = "Readback complete. Separately say confirm answer reply or cancel answer reply.";
                    }
                    return;
                }
            }
            ConversationSubmissionReceipt? result = null;
            await OnFileAnswerUiAsync(async () =>
            {
                using var activity = HostActivity.BeginRoot(active.Request, HostActivityLayer.Application, HostOperation.Request);
                result = await active.ConfirmAsync();
                activity.Complete(result?.Message.AssistantResponse is not null
                    ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            });
            terminal = !CurrentInput() || result is null ? "Answer reply did not complete. No answer claimed."
                : result.Message.AssistantResponse is not null ? $"{AssistantName} answered your reply. Read it in the conversation."
                : $"{AssistantName} did not answer your reply. Read the outcome in the conversation.";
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
                if (active is not null && !ReferenceEquals(assistantReplyVoiceReview, active))
                { await OnFileAnswerUiAsync(active.Cancel); }
            }
            finally
            {
                assistantReplyVoiceBusy = false;
                if (failed) { ReportHostInteractionFailure(refused); }
                else { Transcript = terminal; }
            }
        }
    }
}
