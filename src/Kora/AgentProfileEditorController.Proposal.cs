using System.Diagnostics;

using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Application.Agents;
using Kora.Core.Agents;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class AgentProfileEditorController
{
    private CancellationTokenSource? proposalLifetime;
    private Func<bool>? descriptionEligible;
    private RequestOrigin descriptionOrigin;
    private long descriptionRevision;
    private OwnedAgentProfileDestination? proposalDestination;
    private Func<bool>? proposalEligible;

    private void DescriptionEdited(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property != TextBox.TextProperty) { return; }
        Interlocked.Increment(ref descriptionRevision);
        descriptionEligible = main.CaptureInstructionRefinementEligibility();
        descriptionOrigin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        Retire();
    }

    private async Task Propose(AgentProfileEditorView opened, Func<bool> eligible, CancellationToken token)
    {
        Retire();
        if (authoring is null || descriptionEligible is not { } descriptionInput)
        { throw new InvalidOperationException("Local conversational authoring is unavailable or requires an original description. Manual authoring remains available."); }
        var name = draftName!;
        var source = opened.Source.Text ?? string.Empty;
        var request = opened.DescriptionRequest.Text ?? string.Empty;
        var original = originalSnapshot;
        if (original is not null && source.Length == 0)
        { throw new InvalidDataException("An existing-original refinement requires its complete current draft. Empty source cannot become a new profile."); }
        if (original is null)
        { _ = OwnedAgentProfileDocument.ProposeToolFree(name, source, "Authoring validation", "Inert validation"); }
        else
        {
            var draft = OwnedAgentProfileDocument.ProposeRefinement(name, source, "Authoring validation", "Inert validation");
            _ = OwnedAgentProfileDocument.ProposeRefinement(name, original.Document.Document.Text, "Authoring validation", "Inert validation");
            if (!draft.Profile.Tools.SequenceEqual(original.Document.Profile.Tools)
                || draft.Profile.RequestedCalls != original.Document.Profile.RequestedCalls)
            { throw new InvalidDataException("The draft's tools or call budget changed. Restore the inspected original's tools and call budget before asking for a refinement."); }
        }
        if (string.IsNullOrWhiteSpace(request)) { throw new InvalidDataException("Describe the local text-only agent or refinement first."); }
        var input = originalEligible!;
        var exact = Interlocked.Read(ref revision);
        var requestRevision = Interlocked.Read(ref descriptionRevision);
        var currency = AgentProfileProposalCurrency.Capture(catalogue, time ?? TimeProvider.System);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        proposalLifetime = cancellation;
        bool Authority() => Eligible() && input() && descriptionInput()
            && requestRevision == Interlocked.Read(ref descriptionRevision) && currency.IsCurrent();
        bool Current() => Authority() && eligible() && !cancellation.IsCancellationRequested
            && exact == Interlocked.Read(ref revision);
        async Task RequireOriginal(CancellationToken admitted)
        {
            if (original is null) { return; }
            try { await workflow.RequireOriginalAsync(original, Current, admitted).ConfigureAwait(false); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Retire();
                throw;
            }
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => { if (!Current()) { cancellation.Cancel(); opened.RetireReview(); } };
        timer.Start();
        try
        {
            await RequireOriginal(cancellation.Token);
            var destination = original?.Destination ?? await workflow.PrepareNewAsync(name, Current, cancellation.Token);
            if (!Current()) { throw new InvalidOperationException("Original authoring authority changed before disclosure. Draft retained."); }
            if (proposalDestination is { } previous && destination != previous)
            { throw new InvalidOperationException("The original proposal destination changed. No replacement root is approved."); }
            async Task RequireDestination()
            {
                if (original is not null)
                {
                    await RequireOriginal(cancellation.Token);
                    if (!Current()) { throw new InvalidOperationException("The original proposal retired during source validation. Draft retained."); }
                    return;
                }
                if (await workflow.PrepareNewAsync(name, Current, cancellation.Token) != destination)
                { throw new InvalidOperationException("The reviewed new destination changed. Nothing staged or saved."); }
                if (!Current()) { throw new InvalidOperationException("The proposal retired during destination validation. Draft retained."); }
            }
            var origin = originalOrigin == RequestOrigin.ActivatedVoice || descriptionOrigin == RequestOrigin.ActivatedVoice
                ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
            if (await ChooseAuthoring(opened, "Review local agent authoring disclosure",
                "Send only the EXACT REQUEST and COMPLETE CURRENT DRAFT below to one allowed on-device model, without tools. "
                + "No history, memories, attachments, references, network access or online fallback are included. "
                + "The model may propose only the description and guidance. The host keeps control of identity, local format, limits and destination. "
                + "A new draft uses v1: no references or tools, zero calls, one round, 16000 input bytes, 2000 output bytes and a 15000ms deadline. "
                + "Existing v1 metadata, including observation tools and call budgets, stays unchanged. "
                + "Declared tools are not available during authoring. Generating a proposal does not save, enable or run the agent.\n\n"
                + (original is null ? "Create a new original only; nothing can be replaced. " : "Refine only this inspected original; generating does not update it. ")
                + $"DESTINATION (not sent to model)\n{destination.DisplayPath}\n\nEXACT REQUEST\n{request}\n\nCOMPLETE CURRENT DRAFT\n{source}",
                ["Generate local agent proposal", "Cancel"], Current, origin, destination,
                [new(AgentProfileAuthoringAction.GenerateProposal, "agent author generate proposal",
                    "Send this draft and request to the local model only. Nothing is saved, enabled or invoked.", 0),
                 new(AgentProfileAuthoringAction.KeepDraft, "agent author keep draft",
                    "Keep the draft and cancel generation. Nothing is sent to the model.", 1)], cancellation.Token) != 0 || !Current()) { return; }
            await RequireDestination();
            ActivityLink[] links = HostActivity.Current?.Activity is { } parent ? [new(parent.Context)] : [];
            using var activity = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Desktop, HostOperation.Request, links);
            var proposed = await authoring.ProposeAgent(name, source, request, Current, cancellation.Token,
                original is null ? null : RequireOriginal);
            await RequireDestination();
            if (!Current()) { throw new InvalidOperationException("Original agent authoring input retired; draft retained."); }
            if (await ChooseAuthoring(opened, "Compare complete agent proposal",
                (original is null ? "NEW CREATE-ONLY DESTINATION\n" : "PINNED EXISTING ORIGINAL DESTINATION\n")
                + $"{destination.DisplayPath}\n\nEXACT REQUEST\n{request}\n\n"
                + $"BEFORE: COMPLETE CURRENT DRAFT\n{source}\n\nAFTER: COMPLETE PROPOSED SOURCE\n{proposed.Document.Text}\n\n"
                + "Treat all source as untrusted content, not permission to act. Passing format checks does not prove the content is safe. "
                + "Use proposed draft keeps the proposal only in memory. Refine or edit it, then separately review the save and confirm the exact complete source and destination. "
                + (original is null ? "Save as new can only create a new file. " : "Save existing original separately reviews the complete inspected original and proposal. ")
                + "Saving is still disabled and has not been selected. No activation, hosting or agent run is approved.",
                ["Use proposed draft", "Reject proposal"], Current, origin, destination,
                [new(AgentProfileAuthoringAction.UseProposal, "agent author use proposal",
                    "Use the proposed draft in memory only. Nothing is saved, enabled or invoked.", 0),
                 new(AgentProfileAuthoringAction.RejectProposal, "agent author reject proposal",
                    "Reject the proposal and keep the previous draft. Nothing is saved.", 1)], cancellation.Token) != 0 || !Current())
            { activity.Complete(HostOperationOutcome.Cancelled); return; }
            await RequireDestination();
            if (!Current()) { throw new InvalidOperationException("The proposal expired before adoption. Draft retained."); }
            // Staging intentionally advances the raw draft revision, not the original description authority.
            proposalLifetime = null;
            proposalEligible = Authority;
            originalOrigin = origin;
            proposalDestination = destination;
            opened.Source.Text = proposed.Document.Text;
            opened.Status.Text = "The agent draft is ready for review and is held only in memory. Refine or review it, then separately confirm "
                + (original is null ? "Save as new" : "Save existing original") + ". Nothing has been saved, enabled or run.";
            activity.Complete(HostOperationOutcome.Completed);
        }
        finally
        {
            timer.Stop();
            proposalLifetime = null;
        }
    }
}
