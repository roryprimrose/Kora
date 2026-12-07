using System.Text;
using Kora.Application.Definitions;

using Kora.Core.Customizations;

namespace Kora;

internal sealed partial class CustomizationWindowController
{
    private async Task AdaptSkill(Func<bool> current, CancellationToken token)
    {
        if (source is not { Kind: CustomizationKind.Skill, Scope: CustomizationScope.User } || baseline is null)
        { throw new InvalidOperationException("Inspect one read-consented shared declarative skill first. Current bundled packages require protected executable implementations and cannot be faithfully adapted; nothing is copied."); }
        if (Dirty())
        { throw new InvalidOperationException("Reload the inspected shared source before adapting it. This operation never saves or copies edits to the original."); }
        var original = baseline;
        var name = window!.NewName.Text?.Trim() ?? string.Empty;
        var revision = draftRevision;
        var observed = catalogue.SourceCandidates;
        var failure = catalogue.ReloadFailureRevision;
        bool Exact() => current() && revision == draftRevision && ReferenceEquals(baseline, original)
            && ReferenceEquals(catalogue.SourceCandidates, observed) && catalogue.ReloadFailureRevision == failure;
        var proposal = await management.PrepareSkillAdaptation(original, name, Exact, token);
        RequireCurrent(Exact, token);
        skillAdaptation = proposal;
        adaptationCatalogue = observed;
        adaptationReloadFailure = failure;
        adaptationUnconfirmed = false;
        source = proposal.Destination;
        baseline = null;
        draft = [proposal.Proposed];
        selectedFile = null;
        draftRevision++;
        ShowDraft();
        window.Status.Text = "Kora adaptation draft only. The original is unchanged and its attribution is fixed. You can edit the guidance, then choose Review and save to review the complete original and proposal. Separately confirm saving the adaptation; its switch is on after saving. No model or runtime use is approved.";
    }

    private async Task<bool> SaveAdaptation(Func<bool> current, CancellationToken token)
    {
        var proposal = skillAdaptation!;
        if (adaptationUnconfirmed)
        { throw new InvalidOperationException("Adaptation publication is unconfirmed. Do not retry. Explicitly inspect the exact destination to reconcile any saved disabled file, or re-inspect the original before preparing a new adaptation."); }
        FlushBuffer();
        var revision = draftRevision;
        var files = draft.ToArray();
        bool Exact() => current() && revision == draftRevision && ReferenceEquals(skillAdaptation, proposal)
            && source == proposal.Destination && ReferenceEquals(catalogue.SourceCandidates, adaptationCatalogue)
            && catalogue.ReloadFailureRevision == adaptationReloadFailure;
        var review = new StringBuilder("CREATE A NEW KORA SKILL. ITS SWITCH IS ON AFTER SAVING.\nOriginal remains untouched. No model disclosure, tools, grants, dependency authority or activation are inherited.\n"
            + "\nORIGINAL SOURCE\n" + proposal.Original.Source.Location
            + "\n\nHOST-CHOSEN OWNED DESTINATION\n" + proposal.Destination.Location);
        foreach (var file in proposal.Original.Files)
        { review.Append("\n\nCOMPLETE ORIGINAL ").Append(file.Name).Append('\n').Append(file.Text); }
        foreach (var file in files)
        { review.Append("\n\nCOMPLETE PROPOSED ").Append(file.Name).Append('\n').Append(file.Text); }
        try
        {
            async Task<IInstructionMutationReview.Answer> Confirm(CancellationToken admitted)
            {
                var accepted = await ReviewWrite("Confirm skill adaptation", review.ToString()
                    + "\n\nSave this adaptation as a new skill? An existing skill is never overwritten.",
                    proposal.Destination, files, "Creates a new skill with credit to " + proposal.Original.Source.Name
                    + " at " + proposal.Original.Source.Location
                    + ". The original stays unchanged. No existing skill is overwritten. Its switch is on. Saving does not run it or grant tools.",
                    "Save new skill", Exact, null, admitted,
                    decisionEffect: "Creates a new skill with credit to " + proposal.Original.Source.Name
                        + ". The original stays unchanged. No existing skill is overwritten. Its switch is on. Saving does not run it or grant tools.") is "Save new skill";
                return writeAnswer ?? IInstructionMutationReview.Answer.Capture(accepted, Exact);
            }
            var saved = await management.SaveSkillAdaptation(proposal, files,
                async admitted => await ReviewWrite("Review complete skill adaptation", review.ToString(), proposal.Destination, files,
                    "Creates a new skill with credit to " + proposal.Original.Source.Name + " at " + proposal.Original.Source.Location
                    + ". The original stays unchanged. No tools or grants are inherited. This step does not save it.",
                    "Continue to separate save confirmation", Exact, null, admitted,
                    decisionEffect: "Creates a new skill with credit to " + proposal.Original.Source.Name
                        + ". The original stays unchanged. No tools or grants are inherited. This step does not save it. Its switch is on after saving.") is "Continue to separate save confirmation",
                async admitted => (await Confirm(admitted)).Accepted,
                Exact, TimeProvider.System, token, Confirm);
            if (saved is null) { return false; }
            RequireCurrent(Exact, token);
            skillAdaptation = null;
            adaptationCatalogue = null;
            baseline = saved;
            draft = saved.Files.ToList();
            var reloaded = reload.ReloadNow();
            await Refresh(current, token);
            RequireCurrent(current, token);
            // Reopen the exact published bytes, never a newer same-name revision.
            await management.RequireUnchangedSource(saved.Source, saved, current, token);
            var reopened = await management.Read(saved.Source, false, current, token);
            if (!string.Equals(reopened.Revision, saved.Revision, StringComparison.Ordinal))
            { throw new InvalidOperationException("The saved adaptation changed before reopen. Inspect it explicitly; no current success is claimed."); }
            baseline = reopened;
            draft = reopened.Files.ToList();
            ShowDraft();
            window!.Status.Text = reloaded
                ? "Saved the adapted skill and opened it, with credit to the original. The original is unchanged."
                : $"Saved the adapted skill, but {AssistantNameDisplay.Current.Name} couldn't read its definitions again, so none from your folders can be used until the file problem is fixed.";
            return true;
        }
        catch
        {
            adaptationUnconfirmed = true;
            throw;
        }
    }
}
