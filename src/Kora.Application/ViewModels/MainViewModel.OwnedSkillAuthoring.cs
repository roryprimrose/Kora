using Kora.Application.Hosting;
using Kora.Application.Skills;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<OwnedSkillAuthoringCommand, OwnedSkillAuthoringAuthority, Task>? ownedSkillAuthoring;
    private Func<Task<bool>>? ownedSkillAuthoringShutdown;
    private long ownedSkillAuthoringBindingRevision;

    public Func<bool> CaptureOwnedSkillFixtureEligibility(OwnedSkillAuthoringAuthority? authority = null)
    {
        var input = authority is null ? CaptureInstructionRefinementEligibility() : authority.IsCurrent;
        var mode = providerModeConfiguration?.Get().Revision;
        var profile = providerProfileConfiguration?.Get().Revision;
        return () => input() && mode == providerModeConfiguration?.Get().Revision
            && profile == providerProfileConfiguration?.Get().Revision;
    }

    public void BindOwnedSkillAuthoring(
        Func<OwnedSkillAuthoringCommand, OwnedSkillAuthoringAuthority, Task>? handler, Func<Task<bool>>? shutdown)
    {
        ownedSkillAuthoring = handler;
        ownedSkillAuthoringShutdown = shutdown;
        Interlocked.Increment(ref ownedSkillAuthoringBindingRevision);
    }

    private async Task ExecuteOwnedSkillAuthoring(OwnedSkillAuthoringCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        if (command.Operation is "Invalid")
        { ReportHostInteractionFailure("Kora didn't recognise that skill command. See \"Create and use a declarative skill\" in Help for the commands you can use."); return; }
        if (!isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName)
            || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        { ReportHostInteractionFailure($"Kora couldn't take that skill request. Type it, or start with \"{AssistantName}\" when speaking."); return; }
        var captured = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        var privacy = CaptureInstructionEditorEligibility();
        var handler = ownedSkillAuthoring;
        var binding = Interlocked.Read(ref ownedSkillAuthoringBindingRevision);
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin, async () =>
        {
            if (!captured()) { ReportHostInteractionFailure("That skill request is out of date. Please try again."); return; }
            var questions = command.Operation is ("use" or "fixture" or "test" or "start-test") && input.Origin == RequestOrigin.ActivatedVoice
                ? new OwnedSkillQuestionContinuation(input.Eligible, input.SkillQuestionEligible, () => voiceRecognition.Generation) : null;
            var useEligibility = questions is null ? captured : CaptureSkillReviewEligibility(input, questions);
            var usePrivacy = questions is null ? privacy : () => input.SkillQuestionEligible() && CanRevealPrivatePresentation;
            var authority = new OwnedSkillAuthoringAuthority(input.Origin,
                () => useEligibility() && usePrivacy() && !IsProtectedCall && !IsResponseInteractionPending && ReferenceEquals(handler, ownedSkillAuthoring)
                    && binding == Interlocked.Read(ref ownedSkillAuthoringBindingRevision))
            {
                Questions = questions,
                FixtureReadback = async (readback, current, request, fixture, token) =>
                {
                    bool Exact() => request.IsCurrent() && fixture.IsCurrent() && current();
                    if (input.Origin == RequestOrigin.ActivatedVoice)
                    {
                        return await SpeakExactQuestionAsync(readback, Exact,
                            new("owned skill start-test", "owned skill cancel-test",
                                capture => request.OpenFixtureReply(capture, fixture),
                                generation => request.AcknowledgeFixtureReply(generation, fixture)), token);
                    }
                    await SpeakExactQuestionAsync(readback, Exact, token);
                    return null;
                },
            };
            if (handler is null || !authority.IsCurrent())
            { ReportHostInteractionFailure("Skill editing isn't available right now. Please try again."); return; }
            await handler(command, authority);
        }));
    }
}
