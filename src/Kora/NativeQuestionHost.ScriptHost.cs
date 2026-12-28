using Kora.Application.Scripts;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora;

internal sealed partial class NativeQuestionHost
{
    /// <summary>
    /// Publishes one script permission proposal for its own invocation, lets retained grants decide it, or shows
    /// the native question and waits for its answer. Voice uses a bound interpretation; the complete script stays on screen.
    /// </summary>
    internal Task<ScriptPermissionPresentation> RequestScriptPermissionAsync(ScriptPermissionReview review,
        HostRevision generation, Func<bool> admitted, Func<NativeQuestionViewModel, Task> present, CancellationToken token) =>
        authorization.PresentScriptAsync(review, (live, current, cancellation) =>
            RequestScriptPermissionCoreAsync(live, generation, current, present, cancellation), admitted, token);

    private async Task<ScriptPermissionPresentation> RequestScriptPermissionCoreAsync(ScriptPermissionReview review,
        HostRevision generation, Func<bool> admitted, Func<NativeQuestionViewModel, Task> present, CancellationToken token)
    {
        var request = review.Proposal.Request;
        if (disposed || !canInteract() || !admitted() || HostActivity.RequireCurrent().Request != request
            || request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice or RequestOrigin.Scheduled) || callObservation is null
            || Interlocked.CompareExchange(ref waiting, 1, 0) != 0)
        { throw new InvalidOperationException($"{AssistantNameDisplay.Current.Name} can't ask about this script right now."); }
        var ownership = admissionRevision?.Invoke();
        var privacy = privateRevision?.Invoke();
        bool Eligible() => !disposed && canInteract() && admitted() && !token.IsCancellationRequested
            && ownership == admissionRevision?.Invoke() && privacy == privateRevision?.Invoke();
        currentAdmission = Eligible;
        NativeQuestionViewModel? opened = null;
        try
        {
            var task = await store.ReadTaskAsync(request.SessionId, request.TaskId, token);
            if (!Eligible() || task is not { CurrentSource: true, Task.IsTerminal: false }
                || !request.IsWithinIntent(task.Task.Request) || task.Generation != generation)
            { throw new InvalidOperationException("The script run is no longer current."); }
            await store.PublishTrustedSnapshotAsync(request, callObservation().Authorization(Eligible(), mandatoryGatesSatisfied: true),
                review.Proposal, expectedObservationRevision: 0, token);
            var decision = await authorization.RequestScriptPermissionAsync(review, token);
            if (decision.Outcome != HostInteractionOutcome.Presented) { return new(null, decision); }
            if (decision.Question is not { } initial || initial.SessionGeneration != generation || !Eligible())
            { throw new InvalidOperationException("The script permission question couldn't be shown."); }
            opened = new(initial, questions, authorization, reviews, Eligible, time, logger);
            opened.BindReviewText(review.ReviewText);
            var readback = review.ScriptDigest is not null
                ? opened.BindScriptReadback(review, callObservation().Settings.AllowSpokenAlwaysApprovalsDuringCalls) : null;
            current = opened;
            Interlocked.Exchange(ref currentFocusRevision, Interlocked.Read(ref focusRevision));
            await present(opened);
            return new(initial, await opened.Completion.WaitAsync(token), readback);
        }
        finally
        {
            opened?.Close("Script permission question closed. Its answer can't be reused for another request.");
#pragma warning disable VSTHRD003 // Joins this native owner's existing question retirement.
            if (opened is not null) { await opened.OperationQuiescence; }
#pragma warning restore VSTHRD003
            current = null;
            currentAdmission = null;
            Volatile.Write(ref waiting, 0);
        }
    }
}
