using Kora.Core.Commands;
using Kora.Core.Auditing;
using Kora.Core.Context.EvidenceAnswers;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using EvidenceVoiceOperation = Kora.Core.Commands.EvidenceVoiceCommand.OperationKind;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private EvidenceVoiceCapture? evidenceVoiceReview;
    private EvidenceVoiceCapture? evidenceVoiceActive;
    private bool evidenceVoiceBusy;
    private Func<EvidenceConversationCapture?>? evidenceVoiceSelection;
    public event Func<EvidenceVoiceCapture, Task<bool>>? EvidenceVoiceRequested;
    public event Func<EvidenceVoiceCapture, Task<bool>>? RequestAuditVoiceRequested;

    public sealed record EvidenceConversationCapture(SessionWorkspaceEntry Target, Func<bool> IsCurrent);

    public void BindEvidenceVoiceSelection(Func<EvidenceConversationCapture?>? capture) => evidenceVoiceSelection = capture;

    public sealed class EvidenceVoiceCapture
    {
        private readonly Func<bool> eligible;
        private Func<bool>? nativeCurrent;
        private Func<Task<EvidenceAnswerOutcome?>>? confirm;
        private Action? cancel;

        internal EvidenceVoiceCapture(EvidenceVoiceCommand command, EvidenceConversationCapture conversation,
            Func<bool> eligible, long input, long surface)
        {
            Command = command;
            Conversation = conversation;
            Request = new(new(Guid.NewGuid()), conversation.Target.Authority.SessionId,
                new(Guid.NewGuid()), RequestOrigin.ActivatedVoice);
            this.eligible = eligible;
            InputRevision = input;
            SurfaceRevision = surface;
        }

        public EvidenceVoiceCommand Command { get; }
        public EvidenceConversationCapture Conversation { get; }
        public HostRequest Request { get; }
        public EvidenceAnswerReview? Review { get; private set; }
        public bool IsAdmitted => IsInputCurrent;
        public bool IsCurrent => IsInputCurrent && nativeCurrent?.Invoke() == true;
        public int RecordCount { get; private set; }
        public bool HasMore { get; private set; }
        internal long InputRevision { get; }
        internal long SurfaceRevision { get; }
        internal Func<bool> InputAdmission { get; set; } = static () => false;
        internal bool IsInputCurrent => eligible() && InputAdmission();

        public bool TryBindPage(int count, bool more, Func<bool> current)
        {
            if (nativeCurrent is not null || !IsInputCurrent || !current()) { return false; }
            RecordCount = count;
            HasMore = more;
            nativeCurrent = current;
            return true;
        }

        public bool TryBindReview(EvidenceAnswerReview review, Func<bool> current,
            Func<Task<EvidenceAnswerOutcome?>> execute, Action retire)
        {
            if (!ReferenceEquals(review.Original, Request) || !TryBindPage(review.Records.Count, false, current)) { return false; }
            Review = review;
            confirm = execute;
            cancel = retire;
            return true;
        }

        internal Task<EvidenceAnswerOutcome?> ConfirmAsync() => confirm!();
        internal void Cancel() => cancel?.Invoke();
    }

    private async Task ExecuteEvidenceVoiceAsync(EvidenceVoiceCommand command)
    {
        var requestAudit = command.Operation is EvidenceVoiceOperation.RequestAudit or EvidenceVoiceOperation.RequestAuditNext;
        const string refused = "Evidence voice operation unavailable or not confirmed. "
            + "Choose a conversation in Sessions, use the current activation name, review its exact page on screen, "
            + "and separately confirm or cancel. No answer claimed.";
        var refusal = requestAudit
            ? $"{AssistantName} couldn't read that request audit. Choose a conversation in Sessions and read a page with a request, "
                + $"then say {AssistantName}, read request audit. To continue, keep that page and its audit selected."
            : refused;
        Transcript = refusal;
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
        bool Authority() => origin == RequestOrigin.ActivatedVoice && command.IsActivated
            && IsClipboardEligible(origin, call) && CanRevealPrivatePresentation && IsSpeechResponseEnabled
            && isAssistantNameAvailable && name == assistantNameConfiguration.Get().Revision
            && privacy == privacyObservation.Current.TopologyRevision && owner == auditImpactOwnerRevision()
            && IsVoiceEnabled && HasVoiceConsent && voiceOwnershipEligible()
            && voiceOwner == Interlocked.Read(ref voiceOwnershipBindingRevision)
            && voice == Volatile.Read(ref voiceRecoveryRevision)
            && !IsResponseInteractionPending && composerDictation?.IsActive != true
            && promptInputVoice?.IsActive != true && questionVoiceReplies?.IsActive != true
            && activeCustomizationVoice is null
            && ReferenceEquals(binding, evidenceVoiceSelection) && selection?.IsCurrent() == true
            && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls);
        bool CurrentInput() => Authority() && input == Interlocked.Read(ref approvalPreparationRevision)
            && surface == Interlocked.Read(ref workspaceSurfaceInputRevision);
        if (evidenceVoiceBusy) { return; }
        evidenceVoiceBusy = true;
        var confirmed = false;
        var failed = false;
        string? terminal = null;
        try
        {
            await OnFileAnswerUiAsync(() => selection = binding?.Invoke());
            var previous = evidenceVoiceReview;
            evidenceVoiceReview = null;
            if (!CurrentInput() || command.Operation == EvidenceVoiceOperation.Invalid)
            {
                await OnFileAnswerUiAsync(() => previous?.Cancel());
                return;
            }
            if (command.Operation == EvidenceVoiceOperation.Cancel)
            {
                await OnFileAnswerUiAsync(() => previous?.Cancel());
                terminal = "Evidence answer cancelled. No answer claimed.";
                return;
            }
            EvidenceVoiceCapture capture;
            if (command.Operation == EvidenceVoiceOperation.Confirm)
            {
                if (previous?.Review is null || input != previous.InputRevision
                    || surface != previous.SurfaceRevision + 1)
                {
                    await OnFileAnswerUiAsync(() => previous?.Cancel());
                    return;
                }
                previous.InputAdmission = CurrentInput;
                if (!previous.IsCurrent)
                {
                    await OnFileAnswerUiAsync(previous.Cancel);
                    return;
                }
                capture = previous;
            }
            else
            {
                await OnFileAnswerUiAsync(() => previous?.Cancel());
                capture = new(command, selection!, Authority, input, surface);
            }
            evidenceVoiceActive = capture;
            capture.InputAdmission = CurrentInput;
            if (command.Operation != EvidenceVoiceOperation.Confirm)
            {
                var prepared = false;
                await OnFileAnswerUiAsync(async () =>
                {
                    using var activity = HostActivity.BeginRoot(capture.Request, HostActivityLayer.Application, HostOperation.Request);
                    var handler = requestAudit ? RequestAuditVoiceRequested : EvidenceVoiceRequested;
                    if (handler is not null)
                    {
                        prepared = requestAudit
                            ? await ReadRequestAuditByVoiceAsync(capture, handler, CurrentInput)
                            : command.Operation is EvidenceVoiceOperation.Search or EvidenceVoiceOperation.Next
                            ? await ShowSessionLogsByVoiceAsync(capture.Conversation.Target, CurrentInput,
                                () => handler(capture), CancellationToken.None)
                            : await handler(capture);
                    }
                    activity.Complete(prepared ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                });
                if (!prepared || !CurrentInput() || !capture.IsCurrent) { return; }
                if (requestAudit)
                {
                    var summary = $"{AssistantName} read committed request-audit records for the latest request on this page: {capture.RecordCount} records. "
                        + "Details are shown on screen. "
                        + (capture.HasMore ? "More pages available. " : "No more pages in this snapshot. ")
                        + "Audit content will not be spoken.";
                    await SpeakExactQuestionAsync(summary, () => CurrentInput() && capture.IsCurrent, CancellationToken.None);
                    terminal = summary;
                    return;
                }
                if (command.Operation is EvidenceVoiceOperation.Search or EvidenceVoiceOperation.Next)
                {
                    var summary = $"Evidence log: {capture.RecordCount} records. "
                        + (capture.HasMore ? "More bounded pages available." : "No more pages in this snapshot.");
                    await SpeakExactQuestionAsync(summary, () => CurrentInput() && capture.IsCurrent, CancellationToken.None);
                    terminal = summary;
                    return;
                }
                var readback = $"Answer from this conversation's exact evidence page of {capture.RecordCount} records: "
                    + (capture.Conversation.Target.Metadata?.Name.Value ?? "Unnamed conversation") + ". "
                    + "One local-only, tool-free request uses only this page and the question shown on screen. "
                    + "A NEW Local context conversation retains the question and validated final answer under conversation retention. "
                    + "Diagnostic sources keep their independent expiry. Source-use policy and a qualified local model must admit the request; otherwise it is unavailable. "
                    + "The page, question and answer will not be spoken. Say exactly confirm evidence answer or cancel evidence answer.";
                var reply = await SpeakExactQuestionAsync(readback, () => CurrentInput() && capture.IsCurrent,
                    new("confirm evidence answer", "cancel evidence answer"), CancellationToken.None);
                if (!CurrentInput() || !capture.IsCurrent) { return; }
                if (reply == false)
                {
                    await OnFileAnswerUiAsync(capture.Cancel);
                    terminal = "Evidence answer cancelled. No answer claimed.";
                    return;
                }
                if (reply is null)
                {
                    if (!AreConversationalRepliesEnabled)
                    {
                        evidenceVoiceReview = capture;
                        terminal = "Readback complete. Separately say confirm evidence answer or cancel evidence answer.";
                    }
                    return;
                }
            }
            EvidenceAnswerOutcome? result = null;
            await OnFileAnswerUiAsync(async () =>
            {
                using var activity = HostActivity.BeginRoot(capture.Request, HostActivityLayer.Application, HostOperation.Request);
                result = await capture.ConfirmAsync();
                confirmed = true;
                activity.Complete(result is EvidenceAnswerOutcome.Succeeded or EvidenceAnswerOutcome.Unsupported
                    ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            });
            terminal = CurrentInput() && result is not null
                ? result switch
                {
                    EvidenceAnswerOutcome.Succeeded => "Local evidence answer: completed. Read it in Evidence.",
                    EvidenceAnswerOutcome.Unsupported => "Local evidence answer: the page does not support an answer. Read the result in Evidence.",
                    _ => "Local evidence answer: Kora couldn't complete the answer. Read the reason in Evidence.",
                }
                : "Local evidence answer did not complete. No answer claimed.";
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
                if (!confirmed && evidenceVoiceActive is { } active && !ReferenceEquals(evidenceVoiceReview, active))
                {
                    await OnFileAnswerUiAsync(active.Cancel);
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException
                or UnauthorizedAccessException or OperationCanceledException or ArgumentException or AggregateException)
            {
                failed = true;
            }
            finally
            {
                evidenceVoiceActive = null;
                evidenceVoiceBusy = false;
            }
            if (failed) { ReportHostInteractionFailure(refusal); }
            else { Transcript = terminal ?? Transcript; }
        }
    }

    private async Task<bool> ReadRequestAuditByVoiceAsync(EvidenceVoiceCapture capture,
        Func<EvidenceVoiceCapture, Task<bool>> handler, Func<bool> admitted)
    {
        var audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation, "session.request-audit.read",
            SecurityAuditInitiator.VoiceCommand, capture.Conversation.Target.Authority.SessionId.Value.ToString("D"));
        var outcome = SecurityAuditOutcome.Failed;
        try
        {
            if (!admitted()) { throw new OperationCanceledException("The selected request-audit input changed."); }
            var shown = await handler(capture);
            outcome = shown && admitted() && capture.IsCurrent ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Cancelled;
            return outcome == SecurityAuditOutcome.Succeeded;
        }
        catch (OperationCanceledException) { outcome = SecurityAuditOutcome.Cancelled; throw; }
        finally { await CompleteAuditAsync(audit, outcome); }
    }
}
