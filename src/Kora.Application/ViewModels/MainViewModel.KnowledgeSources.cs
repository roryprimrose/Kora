using Kora.Application.Hosting;
using Kora.Application.KnowledgeSources;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<Task>? knowledgeSourcesShutdown;
    private long knowledgeAnswerRevision;
    public long KnowledgeSourceAnswerRevision => Interlocked.Read(ref knowledgeAnswerRevision);
    public event Func<KnowledgeSourceAnswerCommand, Func<bool>, Task>? KnowledgeSourceAnswerRequested;

    public Func<bool> CaptureKnowledgeSourceAnswerEligibility(RequestOrigin origin)
    {
        var call = CallPolicyRevision;
        var revision = KnowledgeSourceAnswerRevision;
        return () => revision == KnowledgeSourceAnswerRevision && !IsProtectedCall && IsClipboardEligible(origin, call);
    }

    internal Func<bool>? CaptureKnowledgeSourceRefreshAdmission()
    {
        var privacy = privacyObservation.Current.TopologyRevision;
        var call = CallPolicyRevision;
        bool Current() => CanRevealPrivatePresentation && !IsProtectedCall
            && privacyObservation.Current.TopologyRevision == privacy && CallPolicyRevision == call;
        return Current() ? Current : null;
    }

    private async Task ExecuteKnowledgeSourceAnswer(KnowledgeSourceAnswerCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        var sourceCurrent = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        var hostCurrent = CaptureKnowledgeSourceAnswerEligibility(input.Origin);
        bool Current() => sourceCurrent() && hostCurrent();
        if (IsResponseInteractionPending)
        {
            Transcript = "Named-source answer review is unavailable while a question or approval is pending.";
            return;
        }
        if (!Current()
            || !isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        {
            ReportHostInteractionFailure($"{AssistantName} can't answer from a source right now. Finish any open question, then type the request or start with \"{AssistantName}\" when speaking.");
            return;
        }
        if (command.Invalid || KnowledgeSourceAnswerRequested is not { } route)
        {
            ReportHostInteractionFailure(command.Invalid
                ? $"{AssistantName} didn't recognise that. Use: answer using source \"Source name\": your question. Nothing was sent."
                : "Answering from a source isn't available right now. Nothing was sent.");
            return;
        }
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin, () => route(command, Current)));
    }

    public void BindKnowledgeSourcesShutdown(Func<Task>? shutdown) => knowledgeSourcesShutdown = shutdown;

    private async Task JoinKnowledgeSourcesAsync()
    {
        if (knowledgeSourcesShutdown is { } shutdown) { await shutdown().ConfigureAwait(false); }
    }
}
