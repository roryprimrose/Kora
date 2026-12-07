using Kora.Application.Agents;
using Kora.Application.Hosting;
using Kora.Application.Skills;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public event Func<AgentRunCommand, RequestOrigin, Func<bool>, Task>? AgentRunRequested;
    public Func<bool> CaptureAgentTaskEligibility() =>
        CaptureSkillReviewEligibility(CaptureManualCallInput(RequestOrigin.LocalUi, CallPolicyRevision));

    private Func<Task>? agentShutdown;
    public void BindAgentShutdown(Func<Task>? close) => agentShutdown = close;
    private async Task CloseAgentRun()
    {
        if (discoveryShutdown is { } discovery) { await discovery(); }
        if (agentAuthoringShutdown is { } close && !await close())
        { throw new OperationCanceledException("Agent authoring close was cancelled; shutdown is not approved."); }
        await Task.WhenAll(agentShutdown?.Invoke() ?? Task.CompletedTask, CloseAgentRunSet());
    }

    private async Task ExecuteAgentCommand(AgentRunCommand command, string text, ManualCallInput input,
        Func<bool>? queuedEligibility)
    {
        var eligible = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        if (IsResponseInteractionPending || !eligible()
            || !isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName)
            || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        { Transcript = "Finish the pending approval, then type your agent request in the private window or begin the spoken request with the current assistant name."; return; }
        if (command.Authoring is { } authoring)
        {
            if (AgentProfileAuthoringRequested is not { } author)
            { Transcript = "This app instance can't create or edit agent profiles. There is no available setup action here."; return; }
            var questions = input.Origin == RequestOrigin.ActivatedVoice && !authoring.IsDialogAnswer
                ? new OwnedSkillQuestionContinuation(input.Eligible, input.SkillQuestionEligible, () => voiceRecognition.Generation) : null;
            var admitted = authoring.IsDialogAnswer ? CaptureAgentAuthoringAnswerEligibility(input)
                : questions is null ? eligible : CaptureSkillReviewEligibility(input, questions);
            await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin,
                () => author(authoring with { Questions = questions }, input.Origin, admitted), operation: HostOperation.Request));
            return;
        }
        if (command.RunSet is { } runSet)
        {
            if (AgentRunSetRequested is not { } runSetRoute)
            { Transcript = "This app instance can't run independent agents. There is no available setup action here."; return; }
            await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin,
                () => runSetRoute(runSet, input.Origin, eligible), operation: HostOperation.Request));
            return;
        }
        if (AgentRunRequested is not { } route)
        { Transcript = "This app instance can't run agents. There is no available setup action here."; return; }
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin,
            () => route(command, input.Origin, eligible), operation: HostOperation.Request));
    }
}
