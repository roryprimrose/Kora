using Kora.Application.Hosting;
using Kora.Application.KnowledgeSources;
using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly HashSet<IKnowledgeSourceLinkVoiceTarget> knowledgeSourceLinkVoiceTargets = [];
    private IKnowledgeSourceLinkVoiceTarget? knowledgeSourceLinkVoiceTarget;
    private Func<bool> knowledgeSourceLinkVoiceAdmission = static () => false;
    private long knowledgeSourceLinkVoiceBinding;
    private bool knowledgeSourceLinkVoicePending;

    public void BindKnowledgeSourceLinkVoice(IKnowledgeSourceLinkVoiceTarget target)
    {
        CancelKnowledgeSourceLinkVoiceReview();
        knowledgeSourceLinkVoiceTargets.Add(target);
        knowledgeSourceLinkVoiceBinding++;
    }

    public void UnbindKnowledgeSourceLinkVoice(IKnowledgeSourceLinkVoiceTarget target)
    {
        CancelKnowledgeSourceLinkVoiceReview();
        knowledgeSourceLinkVoiceTargets.Remove(target);
        knowledgeSourceLinkVoiceBinding++;
    }

    private void CancelKnowledgeSourceLinkVoiceReview()
    {
        knowledgeSourceLinkVoiceTarget?.CancelVoiceReview();
        knowledgeSourceLinkVoiceTarget = null;
        knowledgeSourceLinkVoiceAdmission = static () => false;
    }

    private async Task ExecuteKnowledgeSourceLinkVoiceAsync(
        KnowledgeSourceLinkVoiceCommand command, string input, SecurityAuditInitiator initiator)
    {
        const string refused = "Source link voice command refused. Open one Documentation source for this conversation window, "
            + "then review the link or unlink outside a protected call. Use the current assistant name when speaking.";
        var admission = ObserveQuestionVoiceAdmission();
        var name = assistantNameConfiguration.Get().Revision;
        var binding = knowledgeSourceLinkVoiceBinding;
        var owner = auditImpactOwnerRevision();
        bool Eligible() => admission is not null && ObserveQuestionVoiceAdmission() == admission
            && !disposed && CanRevealPrivatePresentation && IsCallMutationHostEligible && !IsProtectedCall
            && HasVoiceConsent && name == assistantNameConfiguration.Get().Revision
            && binding == knowledgeSourceLinkVoiceBinding && owner == auditImpactOwnerRevision();
        if (knowledgeSourceLinkVoicePending) { Transcript = refused; return; }
        if (command.Action is null || initiator != SecurityAuditInitiator.VoiceCommand
            || OriginalOrigin(initiator) != RequestOrigin.ActivatedVoice
            || !isAssistantNameAvailable || !HasCurrentNameActivation(input) || !Eligible())
        {
            CancelKnowledgeSourceLinkVoiceReview();
            Transcript = refused;
            return;
        }
        knowledgeSourceLinkVoicePending = true;
        bool? reply = null;
        var confirm = command.Action == KnowledgeSourceLinkVoiceCommand.Operation.ReviewUnlink
            ? KnowledgeSourceLinkVoiceCommand.Operation.ConfirmUnlink : KnowledgeSourceLinkVoiceCommand.Operation.ConfirmLink;
        try
        {
            if (command.Action == KnowledgeSourceLinkVoiceCommand.Operation.Cancel)
            {
                CancelKnowledgeSourceLinkVoiceReview();
                Transcript = "Source link review cancelled. To make a change, review the link or unlink again.";
                return;
            }
            if (command.Action is KnowledgeSourceLinkVoiceCommand.Operation.ConfirmLink or KnowledgeSourceLinkVoiceCommand.Operation.ConfirmUnlink)
            {
                var target = knowledgeSourceLinkVoiceTarget;
                if (target is null || !knowledgeSourceLinkVoiceAdmission())
                { CancelKnowledgeSourceLinkVoiceReview(); Transcript = refused; return; }
                await target.ConfirmVoiceReviewAsync(command.Action.Value, CancellationToken.None);
                Transcript = target.Status;
                CancelKnowledgeSourceLinkVoiceReview();
                return;
            }
            CancelKnowledgeSourceLinkVoiceReview();
            var targets = knowledgeSourceLinkVoiceTargets.Where(target => target.IsCurrent).ToArray();
            if (targets.Length != 1) { Transcript = refused; return; }
            var selected = targets[0];
            knowledgeSourceLinkVoiceTarget = selected;
            knowledgeSourceLinkVoiceAdmission = () => Eligible() && selected.IsCurrent;
            var readback = await selected.PrepareVoiceReviewAsync(command, knowledgeSourceLinkVoiceAdmission, CancellationToken.None);
            Transcript = readback;
            reply = await SpeakExactQuestionAsync(readback, knowledgeSourceLinkVoiceAdmission,
                new(confirm == KnowledgeSourceLinkVoiceCommand.Operation.ConfirmUnlink ? "confirm source unlink" : "confirm source link",
                    "cancel source link"), CancellationToken.None);
            if (!knowledgeSourceLinkVoiceAdmission())
            { CancelKnowledgeSourceLinkVoiceReview(); Transcript = refused; return; }
            selected.CompleteVoiceReadback();
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            CancelKnowledgeSourceLinkVoiceReview();
            // Source failures can contain private paths; do not forward their messages to diagnostic sinks.
            Transcript = "Source link operation unconfirmed. Check the conversation's documentation source window "
                + "before reviewing again. If the readback couldn't be spoken, use Review link or Review unlink and its button.";
            ReportHostInteractionFailure(Transcript);
        }
        finally { knowledgeSourceLinkVoicePending = false; }
        if (reply is { } confirmed)
        {
            var operation = confirmed ? confirm : KnowledgeSourceLinkVoiceCommand.Operation.Cancel;
            var phrase = confirmed
                ? confirm == KnowledgeSourceLinkVoiceCommand.Operation.ConfirmUnlink ? "confirm source unlink" : "confirm source link"
                : "cancel source link";
            await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, () => ExecuteKnowledgeSourceLinkVoiceAsync(
                new(operation), AssistantName + ", " + phrase, SecurityAuditInitiator.VoiceCommand));
        }
    }
}
