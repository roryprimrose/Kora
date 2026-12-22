using Kora.Core.Commands;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using EvidenceVoiceOperation = Kora.Core.Commands.EvidenceVoiceCommand.OperationKind;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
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
    }

    private async Task ExecuteEvidenceVoiceAsync(EvidenceVoiceCommand command)
    {
        var requestAudit = command.Operation is EvidenceVoiceOperation.RequestAudit or EvidenceVoiceOperation.RequestAuditNext;
        var refusal = requestAudit
            ? $"{AssistantName} couldn't read that request audit. Choose a conversation in Sessions and read a page with a request, "
                + $"then say {AssistantName}, read request audit. To continue, keep that page and its audit selected."
            : "Kora couldn't read the application logs. Choose a conversation in Sessions and use the current activation name to search its logs. "
                + "Questions and answers about log pages are not available.";
        Transcript = refusal;
        if (command.Operation is not (EvidenceVoiceOperation.Search or EvidenceVoiceOperation.Next
            or EvidenceVoiceOperation.RequestAudit or EvidenceVoiceOperation.RequestAuditNext))
        { return; }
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
        var failed = false;
        string? terminal = null;
        try
        {
            await OnFileAnswerUiAsync(() => selection = binding?.Invoke());
            if (!CurrentInput()) { return; }
            var capture = new EvidenceVoiceCapture(command, selection!, Authority, input, surface)
            { InputAdmission = CurrentInput };
            var prepared = false;
            await OnFileAnswerUiAsync(async () =>
            {
                using var activity = HostActivity.BeginRoot(capture.Request, HostActivityLayer.Application, HostOperation.Request);
                var handler = requestAudit ? RequestAuditVoiceRequested : EvidenceVoiceRequested;
                if (handler is not null)
                {
                    prepared = requestAudit
                        ? await ReadRequestAuditByVoiceAsync(capture, handler, CurrentInput)
                        : await ShowSessionLogsByVoiceAsync(capture.Conversation.Target, CurrentInput,
                            () => handler(capture), CancellationToken.None);
                }
                activity.Complete(prepared ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            });
            if (!prepared || !CurrentInput() || !capture.IsCurrent) { return; }
            var summary = requestAudit
                ? $"{AssistantName} read committed request-audit records for the latest request on this page: {capture.RecordCount} records. "
                    + "Details are shown on screen. "
                    + (capture.HasMore ? "More pages available. " : "No more pages in this snapshot. ")
                    + "Audit content will not be spoken."
                : $"Evidence log: {capture.RecordCount} records. "
                    + (capture.HasMore ? "More bounded pages available." : "No more pages in this snapshot.");
            await SpeakExactQuestionAsync(summary, () => CurrentInput() && capture.IsCurrent, CancellationToken.None);
            terminal = summary;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            failed = true;
        }
        finally
        {
            evidenceVoiceBusy = false;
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
