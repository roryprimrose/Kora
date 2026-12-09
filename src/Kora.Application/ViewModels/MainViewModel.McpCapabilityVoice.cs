using Kora.Application.Definitions;
using Kora.Application.Diagnostics;
using Kora.Application.Mcp;
using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record McpCapabilityVoiceTarget(Func<bool> IsCurrent,
        Action<IReadOnlyList<int>, bool> Edit, Func<string> Readback,
        Action<Func<bool>> ReadbackCompleted, Func<bool> CanConfirm,
        Action<IInstructionMutationReview.Answer> Confirm)
    {
        public Func<IInstructionMutationReview.Review>? ReviewBinding { get; init; }
    }

    private McpCapabilityVoiceTarget? mcpCapabilityVoiceTarget;
    private bool mcpCapabilityVoiceBusy;

    public void BindMcpCapabilityVoice(McpCapabilityVoiceTarget target)
    {
        if (mcpCapabilityVoiceTarget is not null)
        { throw new InvalidOperationException("Another MCP capability editor already owns spoken input."); }
        mcpCapabilityVoiceTarget = target;
    }

    public void ReleaseMcpCapabilityVoice(McpCapabilityVoiceTarget target)
    {
        if (ReferenceEquals(mcpCapabilityVoiceTarget, target)) { mcpCapabilityVoiceTarget = null; }
    }

    private Func<bool> CaptureMcpCapabilityChannel()
    {
        var privacy = privacyObservation.Current.TopologyRevision;
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var owner = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var call = CallPolicyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var voice = activeSpeechVoice;
        var output = SelectedOutputDevice;
        var expires = TimeProvider.System.GetUtcNow().AddMinutes(2);
        return () => !disposed && IsHostInputEligible && CanRevealPrivatePresentation
            && IsVoiceEnabled && HasVoiceConsent && privacyObservation.Current.CanCapture
            && privacyObservation.Current.TopologyRevision == privacy
            && Interlocked.Read(ref voiceRecoveryRevision) == recovery
            && voiceOwnershipEligible() && owner == Interlocked.Read(ref voiceOwnershipBindingRevision)
            && call == CallPolicyRevision && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls)
            && assistantNameConfiguration.Get().Revision == name
            && activeSpeechVoice == voice && SelectedOutputDevice == output && IsSpeechResponseEnabled
            && TimeProvider.System.GetUtcNow() < expires;
    }

    private async Task ExecuteMcpCapabilityVoice(McpCommand command, SecurityAuditInitiator initiator)
    {
        const string refused = "The tool choices weren't saved. Review the current MCP editor and use its buttons, or make a new numbered change.";
        var target = mcpCapabilityVoiceTarget;
        var origin = initiator == SecurityAuditInitiator.VoiceCommand ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
        var generation = voiceRecognition.Generation;
        var channel = CaptureMcpCapabilityChannel();
        bool Current() => target is not null && ReferenceEquals(mcpCapabilityVoiceTarget, target)
            && target.IsCurrent() && channel()
            && (origin != RequestOrigin.ActivatedVoice || generation == voiceRecognition.Generation);
        if (mcpCapabilityVoiceBusy || origin == RequestOrigin.ActivatedVoice && !command.HasActivation || !Current())
        { Transcript = refused; return; }
        mcpCapabilityVoiceBusy = true;
        try
        {
            if (command.ConfirmCapabilities)
            {
                if (!target!.CanConfirm()) { Transcript = refused; return; }
                // The answer outlives the editor, but never its admitted input or channel.
                var review = target.ReviewBinding?.Invoke() ?? new IInstructionMutationReview.Review();
                var answer = review.Capture(true, () => channel()
                    && (origin != RequestOrigin.ActivatedVoice || generation == voiceRecognition.Generation));
                if (!Current() || !target.CanConfirm()) { Transcript = refused; return; }
                target.Confirm(answer);
                Transcript = "Tool choices confirmed. Check the editor's result to see whether they were saved.";
                return;
            }
            target!.Edit(command.ToolNumbers!, command.Include!.Value);
            var readback = target.Readback();
            await SpeakExactQuestionAsync(readback, Current, CancellationToken.None);
            if (!Current()) { Transcript = refused; return; }
            target.ReadbackCompleted(channel);
            Transcript = readback;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Reviewing MCP tool choices");
            Transcript = refused;
        }
        finally { mcpCapabilityVoiceBusy = false; }
    }
}
