using Kora.Application.Screen;
using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Tools;

namespace Kora;

internal sealed partial class NativeQuestionHost
{
    internal static QuestionSpec ScreenToolPermissionSpec(string toolId, ModelProviderIdentity destination)
    {
        var action = toolId switch
        {
            ScreenTools.Capture => "capture screenshots of your screen (all monitors, one monitor or one window, as the model requested)",
            ScreenTools.Monitors => "read your monitor configuration",
            ScreenTools.Applications => "list your open application windows and their titles",
            ScreenTools.Processes => "list running processes (names, descriptions, window titles, memory and start time)",
            _ => "list Windows services and their status",
        };
        var target = destination switch
        {
            ModelProviderIdentity.Ollama => "your local model",
            ModelProviderIdentity.Copilot => "GitHub Copilot (hosted)",
            ModelProviderIdentity.Claude => "Claude (hosted)",
            _ => "the selected model service",
        };
        var retention = string.Equals(toolId, ScreenTools.Capture, StringComparison.Ordinal)
            ? " Screenshots are kept with this session and deleted with it." : string.Empty;
        return new(
            $"Allow {AssistantNameDisplay.Current.Name} to {action} and send the result to {target}?{retention} "
            + "Once permits this request; This session and Always permit later requests for this tool and destination. "
            + "Cancel question denies this request without reading anything or creating a grant. "
            + "Window titles and on-screen text may contain sensitive information.",
            QuestionKind.SingleChoice, [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")],
            purpose: "authorization", sourceId: ScreenToolPermissionPolicy.QuestionSourceId(toolId));
    }

    /// <summary>Blocking screen tool permission; its until-answered proposal ends only on answer, cancellation or lost ownership.</summary>
    internal async Task<HostInteractionDecision> RequestScreenToolPermissionAsync(
        HostOperationProposal proposal, HostRevision generation, Func<bool> admitted,
        Func<NativeQuestionViewModel, Task> present, CancellationToken token)
    {
        var request = proposal.Request;
        if (disposed || !canInteract() || !admitted() || HostActivity.RequireCurrent().Request != request
            || !Kora.Core.Context.ClipboardCommand.IsDeliberateOrigin(request.Origin)
            || !ScreenToolPermissionPolicy.TryDescribe(proposal.Binding, out var toolId, out var destination)
            || proposal.Effect != HostOperationEffect.BoundedRead || callObservation is null
            || admissionRevision is null || privateRevision is null
            || Interlocked.CompareExchange(ref waiting, 1, 0) != 0)
        { throw new InvalidOperationException("The exact native screen tool permission source, ownership or privacy authority cannot be established."); }
        var ownership = admissionRevision();
        var privacy = privateRevision();
        bool Eligible() => !disposed && canInteract() && admitted() && !token.IsCancellationRequested
            && time.GetUtcNow() < proposal.ExpiresAt
            && ownership == admissionRevision() && privacy == privateRevision();
        currentAdmission = Eligible;
        NativeQuestionViewModel? opened = null;
        try
        {
            var task = await store.ReadTaskAsync(request.SessionId, request.TaskId, token);
            if (!Eligible() || task is not { CurrentSource: true, Task.IsTerminal: false }
                || !request.IsWithinIntent(task.Task.Request) || task.Generation != generation)
            { throw new InvalidOperationException("The exact screen tool permission task is no longer current."); }
            await store.PublishTrustedSnapshotAsync(request,
                callObservation().Authorization(Eligible(), mandatoryGatesSatisfied: true),
                proposal, expectedObservationRevision: 0, token);
            var decision = await authorization.RequestGrantAsync(request, ScreenToolPermissionSpec(toolId, destination), token);
            if (decision.Outcome != HostInteractionOutcome.Presented) { return decision; }
            if (decision.Question is not { } initial || initial.SessionGeneration != generation || !Eligible())
            { throw new InvalidOperationException("The screen tool permission question was not durably presented."); }
            opened = new(initial, questions, authorization, reviews, Eligible, time, logger);
            // Spoken once/session approval reads back the exact tool and destination first; Always stays click-only.
            opened.BindScreenToolReadback();
            current = opened;
            Interlocked.Exchange(ref currentFocusRevision, Interlocked.Read(ref focusRevision));
            await present(opened);
            var completed = await WaitForPermissionAnswerAsync(opened, proposal, token);
            if (!Eligible() || completed is not { Outcome: HostInteractionOutcome.Approved, Grant: { } grant })
            { return new(HostInteractionOutcome.Denied, "screen-tool-permission-not-approved"); }
            return await authorization.ConsumeAsync(request, grant.Id, grant.Revision, token);
        }
        finally
        {
            opened?.Close("Screen tool permission review ended. No retained question can replay this request.");
#pragma warning disable VSTHRD003 // Joins this native owner's existing reply retirement.
            if (opened is not null) { await opened.OperationQuiescence; }
#pragma warning restore VSTHRD003
            current = null;
            currentAdmission = null;
            Volatile.Write(ref waiting, 0);
        }
    }
}
