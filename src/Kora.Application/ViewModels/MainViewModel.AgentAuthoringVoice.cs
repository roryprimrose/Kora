using Kora.Application.Agents;
using Kora.Application.Skills;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private AgentAuthoringDecisionBinding? agentAuthoringDecision;

    private Func<bool> CaptureAgentAuthoringAnswerEligibility(ManualCallInput input)
    {
        var binding = agentAuthoringDecision;
        var stable = CaptureSkillReviewEligibility(input with { Eligible = input.SkillQuestionEligible }, binding?.Questions);
        return () => ReferenceEquals(binding, agentAuthoringDecision) && stable();
    }

    // The existing Save question owns exact reply admission through submission and joined release.
    internal IDisposable? OpenAgentAuthoringSaveHandover(OwnedSkillQuestionContinuation? questions) => questions?.Open();

    internal IDisposable BindAgentAuthoringDecision(AgentProfileAuthoringCommand.DialogDecision decision,
        RequestOrigin origin, OwnedSkillQuestionContinuation? questions)
    {
        if (agentAuthoringDecision is not null)
        { throw new InvalidOperationException("Finish the current agent decision first."); }
        var capture = voiceRecognition as IQuestionVoiceRecognitionService;
        var handover = questions is not null && capture is not null ? questions.OpenExact(capture) : null;
        var binding = new AgentAuthoringDecisionBinding(this, decision, origin, questions, handover is null ? null : capture, handover);
        agentAuthoringDecision = binding;
        return binding;
    }

    private sealed class AgentAuthoringDecisionBinding(MainViewModel main, AgentProfileAuthoringCommand.DialogDecision decision,
        RequestOrigin origin, OwnedSkillQuestionContinuation? questions, IQuestionVoiceRecognitionService? capture, IDisposable? handover)
        : IDisposable
    {
        internal AgentProfileAuthoringCommand.DialogDecision Decision { get; } = decision;
        internal RequestOrigin Origin { get; } = origin;
        internal OwnedSkillQuestionContinuation? Questions { get; } = questions;
        internal AgentProfileAuthoringAction? PendingConfirmation { get; private set; }
        private IDisposable? collection = handover;
        private IQuestionVoiceRecognitionService? pendingCapture;
        private long pendingGeneration;

        internal bool IsExpectedReply => pendingCapture is null || pendingCapture.CaptureGeneration == pendingGeneration + 1;

        internal void WaitForConfirmation(AgentProfileAuthoringAction action, IQuestionVoiceRecognitionService recognizer)
        {
            PendingConfirmation = action;
            pendingCapture = recognizer;
            pendingGeneration = recognizer.CaptureGeneration;
            collection = Questions?.OpenExact(recognizer);
        }

        internal void Acknowledge(RequestOrigin replyOrigin)
        {
            if (replyOrigin == RequestOrigin.ActivatedVoice && !IsExpectedReply)
            { throw new InvalidOperationException("The agent decision reply is not the admitted next capture."); }
            if (replyOrigin == RequestOrigin.ActivatedVoice && collection is not null)
            { Questions!.AcknowledgeExact((pendingCapture ?? capture)!.CaptureGeneration); }
            Interlocked.Exchange(ref collection, null)?.Dispose();
            pendingCapture = null;
            PendingConfirmation = null;
        }

        public void Dispose()
        {
            if (ReferenceEquals(main.agentAuthoringDecision, this)) { main.agentAuthoringDecision = null; }
            Interlocked.Exchange(ref collection, null)?.Dispose();
        }
    }

    internal async Task<bool> AnswerAgentAuthoringDecision(AgentProfileAuthoringAction action, RequestOrigin origin, Func<bool> eligible)
    {
        var binding = agentAuthoringDecision;
        var target = binding?.Decision;
        var choice = target?.Choices.SingleOrDefault(candidate => candidate.Action == action);
        bool Current() => binding is not null && ReferenceEquals(agentAuthoringDecision, binding) && target!.Current()
            && !target.Token.IsCancellationRequested && eligible() && CanRevealPrivatePresentation
            && origin is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice
            && binding.Origin is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice
            && (origin != RequestOrigin.ActivatedVoice || voiceOwnershipEligible()
                && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls));
        if (choice is null || !Current())
        {
            ReportHostInteractionFailure("That command doesn't match the open agent decision. Use its exact command or its on-screen buttons.");
            return false;
        }
        var confirming = binding!.PendingConfirmation == action;
        binding.Acknowledge(origin);
        if (!Current())
        {
            ReportHostInteractionFailure("The agent decision expired. Review the current draft again.");
            return false;
        }
        if (origin == RequestOrigin.ActivatedVoice && !confirming)
        {
            var readback = $"{target!.Purpose}. Agent {target.AgentId}, folder {target.Folder}. {choice.Effect}";
            if (action is AgentProfileAuthoringAction.DiscardDraft or AgentProfileAuthoringAction.OverwriteOriginal
                or AgentProfileAuthoringAction.ReloadOriginal)
            {
                if (conversationalReplies?.Get()?.Enabled != true)
                {
                    await SpeakExactQuestionAsync(readback + " Repeat " + choice.Phrase + " to confirm.", Current, target.Token);
                    if (!Current() || voiceRecognition is not IQuestionVoiceRecognitionService recognizer)
                    { throw new InvalidOperationException("The exact agent confirmation capture is unavailable."); }
                    binding.WaitForConfirmation(action, recognizer);
                    Transcript = "Use push-to-talk and repeat " + choice.Phrase + ", or keep the draft with its on-screen button.";
                    return false;
                }
                var result = await SpeakExactQuestionAsync(readback + " Say " + choice.Phrase + " to confirm, or agent author keep draft.",
                    Current, new(choice.Phrase, "agent author keep draft",
                        capture => binding.Questions?.OpenExact(capture),
                        generation => binding.Questions?.AcknowledgeExact(generation)), target.Token);
                if (result != true)
                {
                    ReportHostInteractionFailure("The agent decision wasn't confirmed. Keep the draft or use the on-screen buttons.");
                    return false;
                }
            }
            else { await SpeakExactQuestionAsync(readback, Current, target.Token); }
        }
        if (!Current() || !target!.Choose(choice.Index))
        {
            ReportHostInteractionFailure("The agent decision changed. Nothing was chosen; review the current draft again.");
            return false;
        }
        return true;
    }
}
