using Kora.Application.Hosting;
using Kora.Application.KnowledgeSources;
using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly HashSet<IKnowledgeSourceQuestionVoiceTarget> knowledgeSourceQuestionVoiceTargets = [];
    private IKnowledgeSourceQuestionVoiceTarget? knowledgeSourceQuestionVoiceTarget;
    private Func<bool> knowledgeSourceQuestionVoiceAdmission = static () => false;
    private long knowledgeSourceQuestionVoiceBinding;
    private bool knowledgeSourceQuestionVoicePending;

    public void BindKnowledgeSourceQuestionVoice(IKnowledgeSourceQuestionVoiceTarget target)
    {
        CancelKnowledgeSourceQuestionVoiceReview();
        knowledgeSourceQuestionVoiceTargets.Add(target);
        knowledgeSourceQuestionVoiceBinding++;
    }

    public void UnbindKnowledgeSourceQuestionVoice(IKnowledgeSourceQuestionVoiceTarget target)
    {
        CancelKnowledgeSourceQuestionVoiceReview();
        knowledgeSourceQuestionVoiceTargets.Remove(target);
        knowledgeSourceQuestionVoiceBinding++;
    }

    private void CancelKnowledgeSourceQuestionVoiceReview()
    {
        knowledgeSourceQuestionVoiceTarget?.CancelVoiceQuestion();
        knowledgeSourceQuestionVoiceTarget = null;
        knowledgeSourceQuestionVoiceAdmission = static () => false;
    }

    private async Task ExecuteKnowledgeSourceQuestionVoiceAsync(
        KnowledgeSourceQuestionVoiceCommand command, string input, SecurityAuditInitiator initiator)
    {
        const string refused = "Source question voice command refused. Open one conversation source window or one source answer view, "
            + "then find excerpts outside a protected call. Use the current assistant name when speaking.";
        var admission = ObserveQuestionVoiceAdmission();
        var name = assistantNameConfiguration.Get().Revision;
        var binding = knowledgeSourceQuestionVoiceBinding;
        var owner = auditImpactOwnerRevision();
        bool Eligible() => admission is not null && ObserveQuestionVoiceAdmission() == admission
            && !disposed && CanRevealPrivatePresentation && IsCallMutationHostEligible && !IsProtectedCall
            && HasVoiceConsent && name == assistantNameConfiguration.Get().Revision
            && binding == knowledgeSourceQuestionVoiceBinding && owner == auditImpactOwnerRevision();
        if (knowledgeSourceQuestionVoicePending) { Transcript = refused; return; }
        if (command.Action is null || initiator != SecurityAuditInitiator.VoiceCommand
            || OriginalOrigin(initiator) != RequestOrigin.ActivatedVoice
            || !isAssistantNameAvailable || !HasCurrentNameActivation(input) || !Eligible())
        {
            CancelKnowledgeSourceQuestionVoiceReview();
            Transcript = refused;
            return;
        }
        knowledgeSourceQuestionVoicePending = true;
        bool? reply = null;
        try
        {
            var targets = knowledgeSourceQuestionVoiceTargets.Where(target => target.IsCurrent).ToArray();
            if (targets.Length != 1) { CancelKnowledgeSourceQuestionVoiceReview(); Transcript = refused; return; }
            var selected = targets[0];
            bool Current() => Eligible() && selected.IsCurrent
                && knowledgeSourceQuestionVoiceTargets.Count(target => target.IsCurrent) == 1;
            if (command.Action == KnowledgeSourceQuestionVoiceCommand.Operation.Cancel)
            {
                CancelKnowledgeSourceQuestionVoiceReview();
                selected.CancelVoiceQuestion();
                Transcript = "Source question cancelled. Find excerpts again to ask another question.";
                return;
            }
            if (command.Action == KnowledgeSourceQuestionVoiceCommand.Operation.Answer
                && knowledgeSourceQuestionVoiceTarget is { } target)
            {
                if (!ReferenceEquals(target, selected) || !knowledgeSourceQuestionVoiceAdmission())
                { CancelKnowledgeSourceQuestionVoiceReview(); Transcript = refused; return; }
                await target.ConfirmVoiceAnswerAsync(CancellationToken.None);
                Transcript = target.Status;
                knowledgeSourceQuestionVoiceTarget = null;
                knowledgeSourceQuestionVoiceAdmission = static () => false;
                return;
            }
            CancelKnowledgeSourceQuestionVoiceReview();
            if (command.Action != KnowledgeSourceQuestionVoiceCommand.Operation.Answer)
            {
                Transcript = await selected.ExecuteVoiceAsync(command, Current, CancellationToken.None);
                await SpeakExactQuestionAsync(Transcript, Current, CancellationToken.None);
                return;
            }
            knowledgeSourceQuestionVoiceTarget = selected;
            knowledgeSourceQuestionVoiceAdmission = Current;
            var readback = await selected.PrepareVoiceAnswerAsync(Current, CancellationToken.None);
            Transcript = readback;
            reply = await SpeakExactQuestionAsync(readback, Current,
                new("get source answer", "cancel source question"), CancellationToken.None);
            if (!Current()) { CancelKnowledgeSourceQuestionVoiceReview(); Transcript = refused; return; }
            selected.CompleteVoiceReadback();
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            CancelKnowledgeSourceQuestionVoiceReview();
            Transcript = "Source question operation unconfirmed. Check the source window and conversation before trying again. "
                + "If the readback couldn't be spoken, use Find excerpts and Get answer.";
            ReportHostInteractionFailure(Transcript);
        }
        finally { knowledgeSourceQuestionVoicePending = false; }
        if (reply is { } confirmed)
        {
            var operation = confirmed ? KnowledgeSourceQuestionVoiceCommand.Operation.Answer : KnowledgeSourceQuestionVoiceCommand.Operation.Cancel;
            await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, () => ExecuteKnowledgeSourceQuestionVoiceAsync(
                new(operation), AssistantName + ", " + (confirmed ? "get source answer" : "cancel source question"),
                SecurityAuditInitiator.VoiceCommand));
        }
    }
}
