using Kora.Application.Hosting;
using Kora.Application.Skills;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Communication;
using Kora.Core.Auditing;
using Kora.Application.Diagnostics;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private ISkillReviewNavigation? skillReviewNavigation;
    private Func<long> skillReviewOwnershipRevision = static () => 0;
    private long skillReviewBindingRevision;

    internal bool IsSkillReviewCallEligible => !CallObservation.ManualControlEvidenceUnavailable
        && AutomaticCallState is CallState.Unavailable or CallState.Clear or CallState.Active or CallState.Suspected;

    public void BindSkillReviewNavigation(ISkillReviewNavigation? navigation, Func<long> ownershipRevision)
    {
        skillReviewNavigation = navigation;
        skillReviewOwnershipRevision = ownershipRevision;
        Interlocked.Increment(ref skillReviewBindingRevision);
    }

    private void ReportRetiredSkillReview(string text)
    {
        if (SkillReviewCommand.Parse(text, AssistantName) is not null)
        {
            Transcript = "Skill review navigation is unavailable because activated voice admission was retired.";
        }
    }

    private sealed class SkillReviewInputCapture(Func<bool> current, Func<bool> sharedSourcesCurrent)
    {
        public bool IsCurrent() => current();
        public bool IsSharedSourceCurrent() => current() && sharedSourcesCurrent();
    }

    private Func<bool> CaptureSkillReviewEligibility(ManualCallInput input, OwnedSkillQuestionContinuation? questions = null) =>
        CaptureSkillReviewInput(input, questions).IsCurrent;

    private SkillReviewInputCapture CaptureSkillReviewInput(ManualCallInput input, OwnedSkillQuestionContinuation? questions = null)
    {
        var binding = Interlocked.Read(ref skillReviewBindingRevision);
        var owner = skillReviewOwnershipRevision();
        var sharedSources = skillReviewNavigation?.CaptureSharedSourcesEligibility() ?? (static () => true);
        return new(() => (questions?.IsCurrent() ?? input.Eligible()) && input.Revision == CallPolicyRevision
            && binding == Interlocked.Read(ref skillReviewBindingRevision) && owner == skillReviewOwnershipRevision()
            && IsSkillReviewCallEligible && !IsResponseInteractionPending, sharedSources);
    }

    private async Task ExecuteSkillReviewCommand(SkillReviewCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        if (command.SharedSourceAction is not null)
        {
            await ExecuteSharedSourceCommand(command, text, input, queuedEligibility);
            return;
        }
        if (command.RuntimeAction is { } runtimeAction)
        {
            await ExecuteSkillRuntimeSetupCommand(runtimeAction, text, input, queuedEligibility);
            return;
        }
        if (IsResponseInteractionPending)
        {
            Transcript = "Skill review navigation is unavailable while a question or security review is pending.";
            return;
        }
        if (command.Surface is not { } surface)
        {
            Transcript = "Use an exact review-only command: " + SkillReviewCommand.Syntax + ". No other names or paths are accepted.";
            return;
        }
        if (!isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName)
            || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        {
            Transcript = "Skill review navigation requires original typed input or current-name activated voice.";
            return;
        }
        var navigation = skillReviewNavigation;
        var eligible = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        await uiDispatcher.InvokeAsync(() =>
        {
            HostRequestRunner.Run(input.Origin, () =>
            {
                if (!eligible() || navigation is null || !navigation.TryOpen(surface, eligible, command.PackageId))
                {
                    ReportTranscriptFeedback(surface == SkillReviewSurface.RuntimeSetup
                        ? $"{AssistantName} couldn't open PowerShell setup for built-in skills. Open Settings > Readiness and use the PowerShell card's menu."
                        : "Skill review navigation is unavailable; no inspector was confirmed opened.",
                        actions: surface == SkillReviewSurface.RuntimeSetup
                            ? [new(ResponseActionKind.OpenSettings, "Open readiness settings", "settings.readiness")]
                            : null);
                    return;
                }
                Transcript = surface switch
                {
                    SkillReviewSurface.BundledPackages => "Opened the built-in skills in Customizations. Nothing was switched on or run.",
                    SkillReviewSurface.RuntimeSetup => "Opened PowerShell setup for built-in skills in Settings > Readiness. Nothing was checked, prepared or run.",
                    _ => "Shared skill source review opened. Refresh registrations to see the numbered sources. No discovery, registration or invocation was requested.",
                };
            }, operation: HostOperation.Presentation);
            return Task.CompletedTask;
        });
    }

    private async Task ExecuteSharedSourceCommand(SkillReviewCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        const string refused = "Shared skill source request refused or unconfirmed. Open shared skill sources, refresh the numbered list, and review the exact source before confirming unregister.";
        Transcript = refused;
        var navigation = skillReviewNavigation;
        var binding = Interlocked.Read(ref skillReviewBindingRevision);
        var owner = skillReviewOwnershipRevision();
        var privacy = privacyObservation.Current.TopologyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var voice = input.Origin == RequestOrigin.ActivatedVoice;
        var voiceCurrent = CaptureExactVoiceControlEligibility(text, SecurityAuditInitiator.VoiceCommand);
        bool ReviewCurrent() => !disposed && IsHostInputEligible && CanRevealPrivatePresentation
            && !IsResponseInteractionPending && IsSkillReviewCallEligible && input.Revision == CallPolicyRevision
            && privacy == privacyObservation.Current.TopologyRevision && name == assistantNameConfiguration.Get().Revision
            && binding == Interlocked.Read(ref skillReviewBindingRevision) && owner == skillReviewOwnershipRevision()
            && ReferenceEquals(navigation, skillReviewNavigation)
            && (!voice || IsVoiceEnabled && HasVoiceConsent && voiceOwnershipEligible()
                && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls));
        bool Current() => ReviewCurrent() && input.Eligible() && (!voice || voiceCurrent());
        if (input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || voice && !HasCurrentNameActivation(text)
            || !isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName))
        { return; }
        try
        {
            // The unchanged prequeue delegate contract carries our typed capture as its bound target.
            var capture = queuedEligibility is null ? CaptureSkillReviewInput(input)
                : (SkillReviewInputCapture)queuedEligibility.Target!;
            await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin, async () =>
            {
                if (navigation is null || !capture.IsSharedSourceCurrent() || !Current()) { return; }
                Transcript = await navigation.ExecuteSharedSourcesAsync(command, input.Origin, Current, ReviewCurrent, SpeakExactQuestionAsync);
            }));
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            // Reader/storage exception messages can contain profile paths or package content.
            ApplicationLog.Error(logger, new InvalidOperationException(exception.GetType().Name),
                "Controlling the exact shared skill source inspector");
            Transcript = refused;
        }
    }
}
