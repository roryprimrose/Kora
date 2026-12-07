using Kora.Application.Hosting;
using Kora.Application.Skills;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using OwnedSkillConfirmation = Kora.Application.Skills.OwnedSkillAuthoringCommand.Confirmation;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<OwnedSkillAuthoringCommand, OwnedSkillAuthoringAuthority, Task>? ownedSkillAuthoring;
    private Func<Task<bool>>? ownedSkillAuthoringShutdown;
    private long ownedSkillAuthoringBindingRevision;
    private OwnedSkillConfirmation? ownedSkillConfirmation;
    private OwnedSkillAuthoringAuthority? ownedSkillConfirmationInput;
    private IQuestionVoiceRecognitionService? ownedSkillConfirmationCapture;

    internal IDisposable BindOwnedSkillConfirmation(OwnedSkillConfirmation confirmation, OwnedSkillAuthoringAuthority input)
    {
        if (ownedSkillConfirmation is not null) { throw new InvalidOperationException("Finish the current skill review first."); }
        var capture = voiceRecognition as IQuestionVoiceRecognitionService;
        var handover = input.Questions is { } continuation && capture is not null ? continuation.OpenExact(capture) : null;
        ownedSkillConfirmation = confirmation;
        ownedSkillConfirmationInput = input;
        ownedSkillConfirmationCapture = handover is null ? null : capture;
        return new OwnedSkillConfirmationBinding(this, confirmation, handover);
    }

    private sealed class OwnedSkillConfirmationBinding(MainViewModel main, OwnedSkillConfirmation confirmation, IDisposable? handover)
        : IDisposable
    {
        public void Dispose()
        {
            if (ReferenceEquals(main.ownedSkillConfirmation, confirmation))
            {
                main.ownedSkillConfirmation = null;
                main.ownedSkillConfirmationInput = null;
                main.ownedSkillConfirmationCapture = null;
            }
            handover?.Dispose();
        }
    }

    internal async Task<OwnedSkillConfirmation?> ReadOwnedSkillConfirmation(
        OwnedSkillAuthoringCommand command, OwnedSkillAuthoringAuthority authority)
    {
        var target = ownedSkillConfirmation;
        var input = ownedSkillConfirmationInput;
        bool Current() => target is not null && ReferenceEquals(target, ownedSkillConfirmation)
            && input?.IsCurrent() == true && target.Current() && !target.Token.IsCancellationRequested && authority.IsCurrent();
        if (target is null || target.Command != command || !Current())
        {
            ReportHostInteractionFailure("That confirmation doesn't match the open skill review. Use its exact command or its on-screen buttons.");
            return null;
        }
        if (authority.Origin == RequestOrigin.ActivatedVoice && ownedSkillConfirmationCapture is { } capture)
        { input!.Questions!.AcknowledgeExact(capture.CaptureGeneration); }
        await SpeakExactQuestionAsync(target.Readback, Current, target.Token);
        if (Current()) { return target with { Current = Current }; }
        ReportHostInteractionFailure("The skill review changed during readback. Open the operation again and review the current skill.");
        return null;
    }

    public Func<bool> CaptureOwnedSkillFixtureEligibility(OwnedSkillAuthoringAuthority? authority = null)
    {
        var input = authority is null ? CaptureInstructionRefinementEligibility() : authority.IsCurrent;
        var mode = providerModeConfiguration?.Get().Revision;
        var profile = providerProfileConfiguration?.Get().Revision;
        return () => input() && mode == providerModeConfiguration?.Get().Revision
            && profile == providerProfileConfiguration?.Get().Revision;
    }

    internal Func<bool> CaptureOwnedSkillWorkflowDiscardEligibility(OwnedSkillAuthoringAuthority authority)
    {
        var call = CallPolicyRevision;
        var current = CaptureManualCallInput(authority.Origin, call).SkillQuestionEligible;
        return () => current() && authority.IsCurrent() && call == CallPolicyRevision
            && !IsProtectedCall && CanRevealPrivatePresentation;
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
        { ReportHostInteractionFailure($"{AssistantName} didn't recognise that skill command. See \"Create and use a declarative skill\" in Help for the commands you can use."); return; }
        if (!isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName)
            || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        { ReportHostInteractionFailure($"{AssistantName} couldn't take that skill request. Type it, or start with \"{AssistantName}\" when speaking."); return; }
        var captured = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        var privacy = CaptureInstructionEditorEligibility();
        var handler = ownedSkillAuthoring;
        var binding = Interlocked.Read(ref ownedSkillAuthoringBindingRevision);
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin, async () =>
        {
            if (!captured()) { ReportHostInteractionFailure("That skill request is out of date. Make a new request for the skill you want; the old request wasn't run."); return; }
            var workflowConfirmation = command.Operation is "workflow"
                && ObservationWorkflowCommand.Parse(command.Literal!).Operation is "save" or "close";
            var questions = (command.Operation is ("use" or "fixture" or "test" or "start-test" or "save" or "delete" or "rename")
                || workflowConfirmation)
                && input.Origin == RequestOrigin.ActivatedVoice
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
            { ReportHostInteractionFailure("Skill editing isn't available in this app instance. There is no available setup action here."); return; }
            await handler(command, authority);
        }));
    }
}
