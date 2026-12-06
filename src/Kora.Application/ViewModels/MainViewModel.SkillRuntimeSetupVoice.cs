using Kora.Application.Diagnostics;
using Kora.Application.Skills;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using SkillRuntimeSetupAction = Kora.Application.Skills.SkillReviewCommand.RuntimeOperation;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly Dictionary<object, ISkillRuntimeSetupVoiceTarget> skillRuntimeSetupTargets = [];
    private long skillRuntimeSetupBinding;

    public void BindSkillRuntimeSetupVoice(object owner, ISkillRuntimeSetupVoiceTarget target)
    {
        skillRuntimeSetupTargets[owner] = target;
        Interlocked.Increment(ref skillRuntimeSetupBinding);
    }

    public void UnbindSkillRuntimeSetupVoice(object owner)
    {
        skillRuntimeSetupTargets.Remove(owner);
        Interlocked.Increment(ref skillRuntimeSetupBinding);
    }

    private async Task ExecuteSkillRuntimeSetupCommand(SkillRuntimeSetupAction action, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        const string refused = "Runtime setup refused or unconfirmed. Open Settings > Readiness, review the PowerShell setup for built-in skills, then separately confirm. No runtime is installed or executed.";
        Transcript = refused;
        var binding = Interlocked.Read(ref skillRuntimeSetupBinding);
        var name = assistantNameConfiguration.Get().Revision;
        var call = CallPolicyRevision;
        var owner = auditImpactOwnerRevision();
        var voice = input.Origin == RequestOrigin.ActivatedVoice;
        var voiceEligible = CaptureExactVoiceControlEligibility(text, SecurityAuditInitiator.VoiceCommand);
        bool Admitted() => !disposed && IsHostInputEligible && CanRevealPrivatePresentation
            && !IsResponseInteractionPending && IsSkillReviewCallEligible
            && name == assistantNameConfiguration.Get().Revision && call == CallPolicyRevision
            && owner == auditImpactOwnerRevision() && binding == Interlocked.Read(ref skillRuntimeSetupBinding)
            && (!voice || voiceEligible());
        if (input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || voice && !HasCurrentNameActivation(text)
            || !isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName))
        { return; }
        try
        {
            await uiDispatcher.InvokeAsync(async () =>
            {
                if (!(queuedEligibility ?? input.Eligible)() || !Admitted()) { return; }
                var targets = skillRuntimeSetupTargets.Values.Where(target => target.IsCurrent).ToArray();
                if (targets.Length != 1) { return; }
                var target = targets[0];
                bool Current() => Admitted() && target.IsCurrent
                    && skillRuntimeSetupTargets.Values.Count(candidate => candidate.IsCurrent) == 1;
                Transcript = await target.ExecuteAsync(action, input.Origin, Current, SpeakExactQuestionAsync);
            });
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Controlling the exact bundled runtime setup window");
            Transcript = refused;
        }
    }
}
