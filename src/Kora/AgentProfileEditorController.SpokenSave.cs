using Kora.Application.Agents;
using Kora.Core.Agents;

namespace Kora;

internal sealed partial class AgentProfileEditorController
{
    private async Task<AgentProfileWriteResult> CommitSpoken(AgentProfileEditorView opened, AgentProfileSaveReview pending,
        Func<bool> current, CancellationToken token)
    {
        var questions = saveQuestions ?? throw new InvalidOperationException("The exact Save question owner is unavailable. Use native Save confirmation.");
        var voice = main.CaptureInstructionSaveVoiceEligibility()
            ?? throw new InvalidOperationException("Voice readiness is unavailable. Use native Save confirmation.");
        var captured = Interlocked.Read(ref revision);
        var presentation = opened.CapturePresentation();
        bool Exact() => current() && presentation() && captured == Interlocked.Read(ref revision)
            && originalEligible?.Invoke() == true && (proposalEligible?.Invoke() ?? true);
        bool Voice() => Exact() && voice() && !main.IsProtectedCall;
        return await workflow.SaveWithConfirmationAsync(pending,
            admitted => questions.ConfirmAgentSaveAsync(opened.Owner, pending,
                (time ?? TimeProvider.System).GetUtcNow().AddMinutes(2), Exact, admitted),
            Exact, token, Voice);
    }
}
