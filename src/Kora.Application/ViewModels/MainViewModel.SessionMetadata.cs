using Kora.Application.Hosting;
using Kora.Application.Tools;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public event Func<SessionMetadataCommand, RequestOrigin, Func<bool>, Task>? SessionMetadataRequested;

    private async Task ExecuteSessionMetadata(SessionMetadataCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        if (command.Error is { } error) { ReportHostInteractionFailure(error); return; }
        var captured = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        var privacy = CaptureCustomizationVoiceEligibility();
        bool Eligible() => captured() && privacy() && !IsResponseInteractionPending;
        if (!Eligible() || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        { ReportHostInteractionFailure($"Kora can't answer questions about sessions right now. Finish any open question, then type the request or start with \"{AssistantName}\" when speaking."); return; }
        if (SessionMetadataRequested is not { } route)
        { ReportHostInteractionFailure("Answering questions about sessions isn't available right now."); return; }
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin,
            () => route(command, input.Origin, Eligible)));
    }
}
