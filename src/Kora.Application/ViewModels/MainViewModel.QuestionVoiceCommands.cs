using Kora.Application.Diagnostics;
using Kora.Application.Interaction;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record QuestionVoiceCommandTarget(
        HostQuestionRecord Question,
        Func<bool> IsCurrent,
        Func<Func<bool>, Task<HostInteractionDecision>> ReviewAsync,
        Func<Func<bool>, Task<bool>> OpenReplyAsync,
        Func<RequestOrigin, Func<bool>, Task<HostInteractionDecision>> CancelAsync,
        QuestionAnswer? FormAnswer = null,
        Func<RequestOrigin, Func<bool>, Task<HostInteractionDecision>>? SubmitFormAsync = null);

    private Func<IReadOnlyList<QuestionVoiceCommandTarget>>? questionVoiceCommands;
    private long questionVoiceCommandBinding;
    private bool questionVoiceCommandPending;

    public void BindQuestionVoiceCommands(Func<IReadOnlyList<QuestionVoiceCommandTarget>> capture)
    {
        questionVoiceCommands = capture;
        Interlocked.Increment(ref questionVoiceCommandBinding);
    }

    private async Task ExecuteQuestionVoiceCommandAsync(QuestionVoiceCommand command, string input,
        SecurityAuditInitiator initiator)
    {
        const string unavailable = "Question command refused. Use one exact current visible ordinary question; nothing was answered or cancelled.";
        var origin = OriginalOrigin(initiator);
        var nameRevision = assistantNameConfiguration.Get().Revision;
        var callRevision = CallPolicyRevision;
        var ownerRevision = auditImpactOwnerRevision();
        var binding = Interlocked.Read(ref questionVoiceCommandBinding);
        var capture = questionVoiceCommands;
        bool Admitted() => !disposed && CanRevealPrivatePresentation && IsHostInputEligible
            && !IsResponseInteractionPending && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && activeCustomizationVoice is null
            && nameRevision == assistantNameConfiguration.Get().Revision && callRevision == CallPolicyRevision
            && ownerRevision == auditImpactOwnerRevision()
            && binding == Interlocked.Read(ref questionVoiceCommandBinding) && ReferenceEquals(capture, questionVoiceCommands)
            && (origin != RequestOrigin.ActivatedVoice || IsVoiceEnabled && voiceOwnershipEligible()
                && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls));
        if (command.Action is null || questionVoiceCommandPending || !isAssistantNameAvailable
            || initiator is not (SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(input) || !Admitted())
        { Transcript = unavailable; return; }

        questionVoiceCommandPending = true;
        try
        {
            var targets = capture?.Invoke().Where(target => target.IsCurrent() && target.Question.Proposal is null).ToArray() ?? [];
            if (targets.Length == 0 && command.Action != QuestionVoiceCommand.Operation.SubmitAnswer && backgroundDecisions is not null)
            { await ExecuteBackgroundDecisionAsync(null, command, null, input, initiator); return; }
            if (targets.Length != 1) { Transcript = unavailable; return; }
            var target = targets[0];
            var submit = command.Action == QuestionVoiceCommand.Operation.SubmitAnswer;
            if (submit && (target.Question.Spec.Kind != QuestionKind.Form
                || !(string.Equals(target.Question.Spec.SourceId, LocalModelQuestionPolicy.SourceId, StringComparison.Ordinal)
                    || target.Question.Spec.IsMcpArgumentsForm)
                || target.FormAnswer is null || target.SubmitFormAsync is null
                || !target.Question.Spec.Accepts(target.FormAnswer, submitting: true)))
            { Transcript = "Form submission refused. Complete the required fields of one exact current visible supported form."; return; }
            if (!submit && command.Action != QuestionVoiceCommand.Operation.Cancel && target.Question.Spec.Kind == QuestionKind.Form)
            { Transcript = "Whole-form voice answering is unavailable. Choose a displayed field or use native controls."; return; }
            var review = await target.ReviewAsync(Admitted);
            if (!Admitted() || !target.IsCurrent() || review.Outcome != HostInteractionOutcome.Presented
                || !HostAuthorizationService.MatchesReplyTarget(target.Question, review.Question))
            { Transcript = unavailable; return; }
            var readback = submit
                ? target.Question.Spec.Text + " " + string.Join(" ", target.Question.Spec.Fields.Select(field =>
                {
                    var value = field.Required
                        ? target.FormAnswer!.Fields.Single(answer => string.Equals(answer.FieldId, field.Id, StringComparison.Ordinal))
                        : target.FormAnswer!.Fields.SingleOrDefault(answer => string.Equals(answer.FieldId, field.Id, StringComparison.Ordinal));
                    if (value is null || !field.Required && string.IsNullOrWhiteSpace(value.Text))
                    { return field.Label + ": omitted."; }
                    return field.Label + ": " + (field.Kind == QuestionKind.Text ? value.Text
                        : field.Options.Single(option => string.Equals(option.Id, value.Choice, StringComparison.Ordinal)).Label) + ".";
                })) + " Submit this complete answer."
                : target.Question.Spec.Text + " "
                + string.Join(" ", target.Question.Spec.Options.Select((option, index) =>
                    $"Option {index + 1}: {option.Label}."))
                + (command.Action == QuestionVoiceCommand.Operation.Cancel ? " Cancel this question." : " Answer this question by voice.");
            if (submit || origin == RequestOrigin.ActivatedVoice || command.Action == QuestionVoiceCommand.Operation.HearThenAnswer)
            {
                Transcript = readback;
                await SpeakExactQuestionAsync(readback, () => Admitted() && target.IsCurrent(), CancellationToken.None);
            }
            if (!Admitted() || !target.IsCurrent()) { Transcript = unavailable; return; }
            if (submit)
            {
                var result = await target.SubmitFormAsync!(origin, Admitted);
                Transcript = result.Outcome == HostInteractionOutcome.Answered
                    ? "Exact unchanged form answer submitted. No other question was answered." : unavailable;
            }
            else if (command.Action == QuestionVoiceCommand.Operation.Cancel)
            {
                var result = await target.CancelAsync(origin, Admitted);
                Transcript = result.Outcome == HostInteractionOutcome.Cancelled
                    ? "Exact question cancelled. No other question was answered or cancelled." : unavailable;
            }
            else
            {
                // The reply service owns admission after opening; its active turn must not invalidate itself.
                var opened = await target.OpenReplyAsync(() => !disposed
                    && nameRevision == assistantNameConfiguration.Get().Revision && callRevision == CallPolicyRevision
                    && ownerRevision == auditImpactOwnerRevision()
                    && binding == Interlocked.Read(ref questionVoiceCommandBinding));
                Transcript = opened ? "Exact question voice reply opened. No answer has been submitted." : unavailable;
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Controlling the exact question by voice");
            Transcript = unavailable;
        }
        finally { questionVoiceCommandPending = false; }
    }
}
