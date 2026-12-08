using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsWindowController
{
    internal Func<bool> CaptureAnswerContextEligibility()
    {
        var state = model;
        var selection = CaptureEvidenceConversation();
        bool Current() => !disposed && ReferenceEquals(model, state) && selection?.IsCurrent() == true;
        var source = state?.CaptureLatestAnswerContext(Current);
        return source?.IsCurrent ?? (static () => false);
    }

    internal async Task<bool> ShowLatestAnswerContextAsync(RequestOrigin origin, Func<bool> admitted)
    {
        var state = model;
        var selection = CaptureEvidenceConversation();
        bool Current() => !disposed && admitted() && ReferenceEquals(model, state)
            && selection?.IsCurrent() == true;
        var source = state?.CaptureLatestAnswerContext(Current);
        if (details is null || selection is null || source is null)
        {
            main.ReportHostInteractionFailure($"Choose a conversation in Sessions and read a page with an answer from {AssistantNameDisplay.Current.Name}, then ask to show answer context.");
            return false;
        }
        bool SourceCurrent() => Current() && source.Value.IsCurrent();
        async Task<bool> Show()
        {
            if (!SourceCurrent()) { throw new OperationCanceledException("The selected answer changed before inspection."); }
            await state!.OpenConversationDetailAsync(source.Value.Message, detailAdmission: SourceCurrent,
                submittedContext: true, origin: origin);
            return SourceCurrent();
        }
        try
        {
            var shown = origin == RequestOrigin.ActivatedVoice
                ? await main.ShowAnswerContextByVoiceAsync(selection.Target, SourceCurrent, Show, CancellationToken.None)
                : await Show();
            if (!shown)
            { main.ReportHostInteractionFailure("The answer context could not be opened. Select the conversation and read its answers again."); }
            return shown;
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException
            or IOException or UnauthorizedAccessException)
        {
            main.ReportHostInteractionFailure("The answer context was not opened because the selected answer or private voice playback is unavailable. Read the conversation and choose Context submitted for this answer on screen.");
            return false;
        }
    }
}
