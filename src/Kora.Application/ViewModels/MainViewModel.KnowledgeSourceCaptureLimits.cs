using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public event Func<KnowledgeSourceCaptureLimitsCommand, Func<bool>, Task>? KnowledgeSourceCaptureLimitsRequested;

    private async Task ExecuteKnowledgeSourceCaptureLimits(KnowledgeSourceCaptureLimitsCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        var originalCurrent = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        var hostCurrent = CaptureKnowledgeSourceAnswerEligibility(input.Origin);
        bool Current() => originalCurrent() && hostCurrent();
        if (IsResponseInteractionPending || !Current()
            || !isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        {
            ReportHostInteractionFailure($"{AssistantName} can't change source limits right now. Finish any open question, then type the request or start with \"{AssistantName}\" when speaking.");
            return;
        }
        if (command.Invalid || KnowledgeSourceCaptureLimitsRequested is not { } route)
        {
            ReportHostInteractionFailure(command.Invalid
                ? $"{AssistantName} didn't recognise that. Use source capture limits get, lower or reset followed by the source name in quotes, or source capture limits confirm or cancel. Lower also needs three numbers: files, bytes per file and total bytes."
                : "Source limits can't be changed right now. Nothing was changed.");
            return;
        }
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin, () => route(command, Current)));
    }
}
