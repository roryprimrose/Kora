using Kora.Application.Hosting;
using Kora.Application.Tools;
using Kora.Application.Skills;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public event Func<SessionMetadataCommand, RequestOrigin, SessionMetadataReview.Authority, Task>? SessionMetadataRequested;

    private async Task ExecuteSessionMetadata(SessionMetadataCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        if (command.Error is { } error) { ReportHostInteractionFailure(error); return; }
        var captured = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        var privacy = CaptureCustomizationVoiceEligibility();
        bool Eligible() => captured() && privacy() && !IsResponseInteractionPending;
        if (!Eligible() || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        { ReportHostInteractionFailure($"{AssistantName} can't answer questions about sessions right now. Finish any open question, then type the request or start with \"{AssistantName}\" when speaking."); return; }
        if (SessionMetadataRequested is not { } route)
        { ReportHostInteractionFailure("Answering questions about sessions isn't available right now."); return; }
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin, async () =>
        {
            if (!Eligible()) { ReportHostInteractionFailure("That session question is out of date. Ask it again."); return; }
            var questions = input.Origin == RequestOrigin.ActivatedVoice
                ? new OwnedSkillQuestionContinuation(input.Eligible, input.SkillQuestionEligible, () => voiceRecognition.Generation) : null;
            var capturedReview = questions is null ? captured : CaptureSkillReviewEligibility(input, questions);
            var mode = providerModeConfiguration?.Get().Revision;
            var profile = providerProfileConfiguration?.Get().Revision;
            var retired = false;
            var replyUsed = false;
            var resumeReply = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Request, input.Origin);
            bool Current() => !retired && capturedReview() && privacy() && !IsResponseInteractionPending
                && mode == providerModeConfiguration?.Get().Revision && profile == providerProfileConfiguration?.Get().Revision;
            async Task<bool?> Reply(string readback, Func<bool> current, CancellationToken token)
            {
                if (replyUsed || !Current())
                { throw new InvalidOperationException("This session disclosure reply is closed or out of date."); }
                replyUsed = true;
                using var replyActivity = resumeReply();
                bool? result = null;
                try
                {
                    result = await SpeakExactQuestionAsync(readback, () => Current() && current(),
                        new(SessionMetadataCommand.ConfirmPhrase, SessionMetadataCommand.CancelPhrase,
                            capture => questions!.OpenExact(capture), generation => questions!.AcknowledgeExact(generation)), token);
                    if (!Current() || !current()) { result = null; }
                    replyActivity.Complete(result is null ? HostOperationOutcome.Cancelled : HostOperationOutcome.Completed);
                    return result;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    replyActivity.Complete(HostOperationOutcome.Cancelled);
                    return null;
                }
                catch
                {
                    replyActivity.Complete(HostOperationOutcome.Failed);
                    throw;
                }
                finally
                {
                    // A native decision cancels only the joined reply; the controller still validates that decision.
                    if (result is null && !token.IsCancellationRequested) { retired = true; }
                }
            }
            await route(command, input.Origin, new(Current) { VoiceReply = questions is null ? null : Reply });
        }));
    }
}
