using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public event Func<InstructionUseCommand, RequestOrigin, Func<bool>, Guid?, Task<Guid?>>? InstructionUseRequested;
    private Func<Task>? instructionUseShutdown;
    private Guid? instructionUseReview;
    private long instructionUseReviewRevision;

    public void BindInstructionUseShutdown(Func<Task>? shutdown) => instructionUseShutdown = shutdown;
    public void RetireInstructionUseReview(Guid? expected)
    {
        if (instructionUseReview == expected) { instructionUseReview = null; }
    }
    private Task CloseInstructionUse() => instructionUseShutdown?.Invoke() ?? Task.CompletedTask;

    private async Task ExecuteInstructionUseCommand(InstructionUseCommand command, string text,
        ManualCallInput? originalInput, Func<bool>? queuedEligibility)
    {
        var origin = Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request.Origin;
        if (origin == RequestOrigin.ActivatedVoice && (originalInput is null || queuedEligibility is null))
        { ReportHostInteractionFailure($"{AssistantName} lost track of that voice request, so the instruction wasn't used. Please say it again."); return; }
        var input = originalInput ?? CaptureManualCallInput(origin, CallPolicyRevision);
        var eligible = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        if (IsResponseInteractionPending)
        { Transcript = "Finish the open question or security review before using an instruction."; return; }
        if (command.Error is not null)
        { ReportHostInteractionFailure($"{AssistantName} didn't recognise that instruction request. Use: " + command.Error); return; }
        if (!eligible() || !CanRevealPrivatePresentation || IsProtectedCall
            || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        { ReportHostInteractionFailure($"{AssistantName} can't use an instruction right now. Finish any open question or approval, then type the request or start with \"{AssistantName}\" when speaking."); return; }
        if (command.Action is "Confirm" && (instructionUseReview is null
            || input.Origin == RequestOrigin.ActivatedVoice && input.InputRevision < instructionUseReviewRevision))
        { ReportHostInteractionFailure("There's nothing to confirm yet. Review the instruction request first, then confirm it."); return; }
        if (InstructionUseRequested is not { } route)
        { ReportHostInteractionFailure("Using instructions isn't available in this app instance. There is no available setup action here."); return; }
        var expected = instructionUseReview;
        var result = await route(command, input.Origin, eligible, expected);
        instructionUseReview = result;
        if (result is not null && command.Action is "Review")
        {
            instructionUseReviewRevision = Interlocked.Increment(ref workspaceSurfaceInputRevision);
        }
    }
}
