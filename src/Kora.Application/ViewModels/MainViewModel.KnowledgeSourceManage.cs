using Kora.Application.Hosting;
using Kora.Application.KnowledgeSources;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public event Func<KnowledgeSourceManageCommand, KnowledgeSourceManageCommand.Authority, Task>? KnowledgeSourceManageRequested;

    private async Task ExecuteKnowledgeSourceManage(KnowledgeSourceManageCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        var captured = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        var hostCurrent = CaptureConfigurationControlEligibility(input.Origin);
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        var binding = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var source = KnowledgeSourceAnswerRevision;
        var mode = DefaultResponseMode;
        var output = SelectedOutputDevice;
        var voice = activeSpeechVoice;
        bool Current() => input.SkillQuestionEligible() && hostCurrent() && CanRevealPrivatePresentation
            && IsClipboardEligible(input.Origin, input.Revision) && voiceOwnershipEligible()
            && name == assistantNameConfiguration.Get().Revision && owner == auditImpactOwnerRevision()
            && binding == Interlocked.Read(ref voiceOwnershipBindingRevision) && source == KnowledgeSourceAnswerRevision
            && (input.Origin != RequestOrigin.ActivatedVoice || IsSpeechResponseEnabled
                && DefaultResponseMode == mode && SelectedOutputDevice == output && activeSpeechVoice == voice)
            && (!IsProtectedCall || input.Origin == RequestOrigin.ActivatedVoice && CallObservation.Settings.AllowSpokenApprovalsDuringCalls);
        if (!captured() || !Current() || IsResponseInteractionPending
            || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || !isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        {
            ReportHostInteractionFailure("Source change refused. Finish any open question and use the current assistant name when speaking. During calls, spoken approvals must be allowed.");
            return;
        }
        if (command.Invalid || KnowledgeSourceManageRequested is not { } route)
        {
            ReportHostInteractionFailure(command.Invalid
                ? "Use source turn off or source remove followed by one source name in quotes, then source manage confirm or source manage cancel."
                : "Source management isn't open. Open Knowledge sources in Customizations and select the source there.");
            return;
        }
        var authority = new KnowledgeSourceManageCommand.Authority(input.Origin, Current, async (readback, exact, token) =>
        {
            if (input.Origin != RequestOrigin.ActivatedVoice) { return null; }
            return await SpeakExactQuestionAsync(readback, () => Current() && exact(),
                new("source manage confirm", "source manage cancel"), token);
        });
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin, () => route(command, authority)));
    }
}
