using Kora.Application.Definitions;
using Kora.Core.Diagnostics;
using Kora.Core.Voice;
using Microsoft.Extensions.Logging;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private static readonly HashSet<string> CustomizationVoiceReviewOperations = new(StringComparer.Ordinal)
    {
        "Delete", "SaveAdaptation", "Save", "RegisterInstructionOriginal", "WithdrawInstructionOriginal",
        "SaveInstructionOriginal", "SaveMcpServer", "Select", "Reload", "Create", "Rename", "Finish rename",
        "Restore previous version", "Update from saved file", "Refine",
    };

    public event Func<CustomizationCommand, Task>? CustomizationRequested;
    private Func<Task<bool>>? customizationShutdown;
    public void BindCustomizationShutdown(Func<Task<bool>>? shutdown) => customizationShutdown = shutdown;
    private CustomizationVoiceTarget? customizationVoiceTarget;
    private CustomizationVoiceTarget? capturedCustomizationVoiceTarget;
    private Func<CustomizationVoiceRequest, Task>? customizationVoice;
    private CustomizationVoiceRequest? activeCustomizationVoice;
    private CustomizationVoiceClarification? customizationClarification;
    private Task customizationClarificationRetirement = Task.CompletedTask;

    private sealed record InstructionOriginalReviewCapture(Func<bool> StableInput, Func<bool> Channel)
    {
        internal bool IsCurrent() => StableInput() && Channel();
    }

    private InstructionOriginalReviewCapture CaptureInstructionOriginalReview()
    {
        var input = CaptureManualCallInput(Kora.Core.Hosting.RequestOrigin.ActivatedVoice, CallPolicyRevision);
        return new(CaptureSkillReviewEligibility(input with { Eligible = input.SkillQuestionEligible }),
            CaptureCustomizationHostedVoiceEligibility());
    }

    private sealed record McpSaveReviewCapture(Func<bool> StableInput, Func<bool> Channel)
    {
        internal bool IsCurrent() => StableInput() && Channel();
    }

    private McpSaveReviewCapture CaptureMcpSaveReview()
    {
        var input = CaptureManualCallInput(Kora.Core.Hosting.RequestOrigin.ActivatedVoice, CallPolicyRevision);
        return new(CaptureSkillReviewEligibility(input with { Eligible = input.SkillQuestionEligible }),
            CaptureCustomizationHostedVoiceEligibility());
    }

    public void BindCustomizationVoice(Func<CustomizationVoiceRequest, Task>? handler) => customizationVoice = handler;

    public CustomizationVoiceClarification CreateCustomizationClarification(CustomizationVoiceRequest request,
        Func<bool> exact, ILogger questionLogger, CancellationToken token)
    {
        if (customizationClarification is not null)
        { throw new InvalidOperationException("An editor clarification already owns this operation."); }
        var question = new CustomizationVoiceClarification(request, exact,
            voiceRecognition as IQuestionVoiceRecognitionService,
            () => ReferenceEquals(activeCustomizationVoice, request) && !questionSpeech
                && questionVoiceReplies?.IsActive != true && promptInputVoice?.IsActive != true
                && Volatile.Read(ref pushToTalkHeld) == 0 && Volatile.Read(ref listeningStopRequests) == 0
                && !listeningStop.IsStopping ? ObserveAdmittedVoiceCaptureReadiness() : null,
            TimeProvider.System, questionLogger, token);
        customizationClarification = question;
        customizationClarificationRetirement = question.Completion;
        PropertyChanged += RevalidateCustomizationClarification;
        return question;
    }

    public void ReleaseCustomizationClarification(CustomizationVoiceClarification question)
    {
        if (!ReferenceEquals(customizationClarification, question)) { return; }
        PropertyChanged -= RevalidateCustomizationClarification;
        customizationClarification = null;
    }

    private void RevalidateCustomizationClarification(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
        customizationClarification?.Revalidate();

    private async Task JoinCustomizationClarification()
    {
#pragma warning disable VSTHRD003 // Join the exact editor question's capture, subscriptions, expiry and cancellation resources.
        await customizationClarificationRetirement;
#pragma warning restore VSTHRD003
    }

    public void PublishCustomizationVoiceTarget(CustomizationVoiceTarget? target)
    {
        Interlocked.Exchange(ref customizationVoiceTarget, target)?.Retire();
    }

    public Func<bool> CaptureCustomizationVoiceEligibility()
    {
        var privacy = privacyObservation.Current.TopologyRevision;
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var call = CallPolicyRevision;
        var ownership = Interlocked.Read(ref voiceOwnershipBindingRevision);
        return () => CanRevealPrivatePresentation && IsHostInputEligible && !IsProtectedCall
            && privacyObservation.Current.TopologyRevision == privacy
            && Interlocked.Read(ref voiceRecoveryRevision) == recovery && CallPolicyRevision == call
            && voiceOwnershipEligible() && Interlocked.Read(ref voiceOwnershipBindingRevision) == ownership;
    }

    private void CaptureCustomizationVoice(CustomizationVoiceTarget? target)
    {
        customizationHostedReview?.AuthoringDecision?.Capture(voiceRecognition.Generation);
        Volatile.Write(ref capturedCustomizationVoiceTarget, target);
    }

    private async Task ExecuteCustomizationVoice(CustomizationVoiceTarget? target, string text)
    {
        if (target is null || !target.IsCurrent || customizationVoice is not { } handler)
        {
            ReportHostInteractionFailure($"{AssistantName} couldn't tell which editor that was for, so nothing was changed. Click in the editor and try again, or type the change instead.");
            return;
        }
        var call = CallPolicyRevision;
        var original = CaptureCustomizationVoiceEligibility();
        var request = new CustomizationVoiceRequest(target, text, HostActivity.RequireCurrent().Request,
            () => original() && IsHostInputEligible && CallPolicyRevision == call && voiceOwnershipEligible(),
            () => voiceRecognition.Generation);
        activeCustomizationVoice = request;
        IsBusy = true;
        try { await handler(request); }
        finally { request.Retire(); activeCustomizationVoice = null; IsBusy = false; }
    }

    private Task ExecuteCustomizationCommand(CustomizationCommand command, Func<bool> admitted)
    {
        if (command.Operation is "HostedDecision")
        {
            Interlocked.Increment(ref customizationItemAnswerRevision);
            return AnswerCustomizationHostedReview(command, admitted);
        }
        if (CustomizationRequested is { } handler)
        {
            if (HostActivity.RequireCurrent().Request.Origin == Kora.Core.Hosting.RequestOrigin.ActivatedVoice
                && CustomizationVoiceReviewOperations.Contains(command.Operation))
            {
                if (!command.HasActivation || !admitted())
                {
                    ReportHostInteractionFailure("Start this voice review with the current assistant name. Nothing was changed.");
                    return Task.CompletedTask;
                }
                command = command with
                {
                    ReviewContinuation = command.Operation is "RegisterInstructionOriginal" or "WithdrawInstructionOriginal" or "SaveInstructionOriginal"
                        ? CaptureInstructionOriginalReview().IsCurrent
                        : command.Operation is "SaveMcpServer" ? CaptureMcpSaveReview().IsCurrent
                        : string.Equals(command.Operation, "Refine", StringComparison.Ordinal)
                            || command.Operation is "Select" or "Reload" or "Create" or "Rename" or "Finish rename" or "Restore previous version" or "Update from saved file"
                            ? CaptureCustomizationItemDecision() : CaptureCustomizationReviewContinuation(),
                };
            }
            return handler(command with { IsCurrent = admitted });
        }
        ReportHostInteractionFailure("The Customizations window isn't available in this app instance. Nothing was changed; there is no available setup action here.");
        return Task.CompletedTask;
    }
}
