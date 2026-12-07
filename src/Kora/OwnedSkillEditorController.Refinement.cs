using Kora.Application.Skills;
using Kora.Core.Skills;

namespace Kora;

internal sealed partial class OwnedSkillEditorController
{
    private OwnedDeclarativeSkillSnapshot? source;
    private OwnedSkillAuthoringAuthority? critiqueAuthority;
    private OwnedSkillGuidanceRefinement? pendingRefinement;
    private CancellationTokenSource? refinementLifetime;
    private long refinementEpoch;

    private void CancelRefinement()
    {
        if (pendingRefinement is null && refinementLifetime is null) { return; }
        Interlocked.Increment(ref refinementEpoch);
        if (pendingRefinement is not null) { validated = null; }
        pendingRefinement = null;
        refinementLifetime?.Cancel();
        if (refinementLifetime is not null) { window?.RetireReview(); }
    }

    private enum GuidanceOperation { Generate, Refine }

    private async Task ProposeGuidance(OwnedSkillEditorView opened, OwnedSkillAuthoringAuthority request, GuidanceOperation operation,
        CancellationToken token)
    {
        var previous = pendingRefinement ?? (operation == GuidanceOperation.Refine ? generatedBase : null);
        var draft = previous?.Proposed ?? opened.Document();
        if (previous is not null && !ReferenceEquals(previous, generatedBase) && !previous.IsCurrent())
        { throw new InvalidOperationException("The staged proposal expired. Generate and review again."); }
        CancelRefinement();
        validated = null;
        var initial = operation == GuidanceOperation.Generate;
        var critiqueInput = initial ? initialAuthority : critiqueAuthority;
        if (refinement is null || uncertain || critiqueInput is null)
        { throw new InvalidOperationException("Local guidance refinement is unavailable, publication is uncertain, or an original critique is required. Draft retained."); }
        if (!initial && initialAuthority is not null && previous is null)
        { throw new InvalidOperationException("Generate and review initial guidance before refining it."); }
        var critique = initial ? opened.Purpose.Text ?? "" : opened.Critique.Text ?? "";
        var exact = Interlocked.Read(ref generation);
        var epoch = Interlocked.Read(ref refinementEpoch);
        var originalSource = source;
        var mcp = draft.Tool == OwnedSkillToolSelection.ReadOnlyMcp;
        var package = draft.ReferenceDeclaration is not null;
        var destination = package ? refinement.Destination(draft) : null;
        var authority = new OwnedSkillAuthoringAuthority(critiqueInput.Origin,
            () => Eligible() && request.IsCurrent() && critiqueInput.IsCurrent());
        var generationInput = initial
            ? new OwnedSkillGenerationRequest(critique, opened.ExpectedInput.Text ?? "", opened.ExpectedOutput.Text ?? "", authority)
            : null;
        var format = package ? "native v5 fixed Markdown component package"
            : draft.InputTemplate is null ? "native v1 literal guidance" : "native v3 required literal guidance";
        var requiredInputs = draft.InputTemplate is null ? "(none)" : string.Join(", ", draft.InputTemplate.RequiredNames);
        generationInput?.RequireComplete();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        refinementLifetime = cancellation;
        bool Current() => Eligible() && authority.IsCurrent() && !cancellation.IsCancellationRequested
            && exact == Interlocked.Read(ref generation) && epoch == Interlocked.Read(ref refinementEpoch)
            && ReferenceEquals(source, originalSource)
            && (destination is null || string.Equals(refinement.Destination(draft), destination, StringComparison.Ordinal));
        var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => { if (!Current()) { opened.RetireReview(); cancellation.Cancel(); } };
        timer.Start();
        try
        {
            var disclosure = initial && package
                ? "Send only the unchanged original purpose, input/output and complete original-user-authored fixed tree below "
                    + "to one allowed on-device model, with no tools. Preserve native v5, every manifest field, exact component path "
                    + "and literal component bytes. Generate only complete primary guidance. The model cannot choose files, metadata, extra source reads "
                    + "or executable directives. No tools, history, memories, attachments, network or online fallback. "
                    + "Accepting keeps the proposal only in memory; it does not automatically save, enable or run it.\n\nPURPOSE\n" + critique
                    + "\n\nEXPECTED INPUT\n" + generationInput!.Input + "\n\nEXPECTED OUTPUT\n" + generationInput.Output
                    + "\n\nEXACT HOST-OWNED DESTINATION\n" + destination
                    + "\n\nCOMPLETE FROZEN ORIGINAL TREE\n" + draft.CompleteText
                : initial
                ? "Send only this unchanged original purpose, the two explicit input/output fields and the exact user-declared required names "
                    + "to one allowed on-device model, with no tools. The host keeps " + format
                    + ", on-device runtime, no tools or references, and the owned destination. "
                    + "The model may return only complete guidance using exactly the declared names in first-use order; "
                    + "it cannot infer names, metadata, capabilities, paths, scripts or files.\n\nPURPOSE\n"
                    + critique + "\n\nEXPECTED INPUT\n" + generationInput!.Input + "\n\nEXPECTED OUTPUT\n" + generationInput.Output
                    + "\n\nFROZEN REQUIRED INPUT NAMES (FIRST-USE ORDER)\n" + requiredInputs
                : "Send only the complete current guidance" + (package ? " and unchanged fixed component tree" : "")
                + " and unchanged original critique to one allowed on-device model, with no tools. "
                + (mcp ? "The package declares one fixed read-only MCP capability, but authoring cannot use it. "
                    + "A still-held trusted descriptor, separately checked and allowed, is required; no connection or refresh will be attempted. " : "")
                + "No history, memories, attachments, " + (package ? "additional source reads" : "references") + ", network or online fallback. The model cannot choose metadata, required input names, format, "
                + "ID/version, paths or permission to save. The draft is not changed or saved.\n\nCRITIQUE\n" + critique;
            if (await opened.ChooseGuidance(initial ? "Review initial skill generation disclosure" : "Review local skill refinement disclosure",
                disclosure, package ? draft.CompleteText : initial ? "" : draft.Guidance,
                package ? draft.CompleteText : initial ? "" : draft.Guidance,
                ["Generate local guidance proposal", "Cancel"], Current, cancellation.Token) != 0 || !Current())
            { return; }
            async Task<bool> Review(OwnedSkillGuidanceRefinement proposal, CancellationToken admitted)
            {
                if (initial)
                {
                    if (package)
                    {
                        return await opened.ChoosePackageGuidance("Review complete generated skill source",
                            "Exact host-chosen owned destination: " + proposal.Destination
                            + "\nReview the complete old and proposed primary guidance and ALL unchanged original-user components. Native v5; on-device runtime; no tools. "
                            + "Only primary guidance changes. Passing format checks does not prove the content is safe. "
                            + "Use proposal for next Save keeps only this exact proposal in memory. Validate, the separately confirmed disabled whole-tree save and readback, "
                            + "reference-body review, enabling and use remain separate.\n\n" + disclosure,
                            draft, proposal.Proposed, ["Use proposal for next Save", "Reject proposal"],
                            () => Current() && proposal.IsCurrent(), admitted) == 0 && proposal.IsCurrent();
                    }
                    return await opened.ChooseInitial("Review complete generated skill source",
                        "Exact host-chosen owned destination: " + proposal.Destination
                        + "\nComplete " + format + " source; on-device runtime; no tools or references. Required names: "
                        + requiredInputs + ". Treat content as untrusted, not permission to act. "
                        + "Use proposal for next Save keeps only this exact source in memory. Validate and Save still need separate complete review and save confirmation. "
                        + "The saved skill is disabled; no grants, trust, applicability, enabling or running are approved.\n\n" + disclosure,
                        proposal.Proposed.ManifestText, proposal.Proposed.Guidance, ["Use proposal for next Save", "Reject proposal"],
                        () => Current() && proposal.IsCurrent(), admitted) == 0 && proposal.IsCurrent();
                }
                if (package)
                {
                    return await opened.ChoosePackageGuidance("Compare complete skill guidance proposal",
                        "Review the complete old and proposed primary guidance and ALL unchanged components. Only primary guidance changes. "
                        + "Accepting keeps the proposal only in memory; Validate and a separately confirmed disabled Save are still required.\n\nCRITIQUE\n" + critique,
                        draft, proposal.Proposed, ["Use proposal for next Save", "Reject proposal"],
                        () => Current() && proposal.IsCurrent(), admitted) == 0 && proposal.IsCurrent();
                }
                return await opened.ChooseGuidance("Compare complete skill guidance proposal",
                    "Review the complete current and proposed guidance. Metadata and input names stay unchanged. Content is untrusted and gives no permission to act. "
                    + (mcp ? "Declared package capability is read-only MCP; the authoring model has no tools. "
                        + "Complete unchanged new-version manifest:\n" + draft.ManifestText + "\n" : "")
                    + "Passing format checks does not prove the content is safe. Use proposal for next Save keeps only the proposal in memory. Validate, Save and its separate "
                    + "native save confirmation are still required. The saved package stays disabled; enabling and running are separate.\n\nCRITIQUE\n" + critique,
                    mcp ? draft.ManifestText + "\ninstructions.md\n" + draft.Guidance : draft.Guidance,
                    mcp ? proposal.Proposed.ManifestText + "\ninstructions.md\n" + proposal.Proposed.Guidance : proposal.Proposed.Guidance,
                    ["Use proposal for next Save", "Reject proposal"],
                    () => Current() && proposal.IsCurrent(), admitted) == 0 && proposal.IsCurrent();
            }
            pendingRefinement = generationInput is not null
                ? await refinement.ProposeInitial(draft, generationInput, Review, Current, cancellation.Token)
                : await refinement.Propose(draft, originalSource, critique, authority, Review, Current, cancellation.Token, previous);
            if (!Current()) { pendingRefinement = null; return; }
            if (initial && pendingRefinement is not null) { generatedBase = pendingRefinement; }
            if (pendingRefinement is not null) { dirty = true; invocation?.Retire(); }
            opened.Report(pendingRefinement is null
                ? "Proposal rejected. Your draft and critique are kept; nothing was saved or enabled."
                : "The complete guidance proposal was reviewed and is kept in memory. The draft itself is unchanged. Choose Validate, then Save for both existing save reviews. Nothing is saved, enabled or run automatically.");
        }
        finally
        {
            timer.Stop();
            refinementLifetime = null;
        }
    }
}
