using Kora.Core.Customizations;

namespace Kora;

internal sealed partial class CustomizationWindowController
{
    private async Task Delete(Func<bool> current, CancellationToken token)
    {
        if (source is null || baseline is null)
        { throw new InvalidOperationException("Inspect the exact saved Kora-owned definition before deletion."); }
        CustomizationDeletion.Validate(baseline);
        var selected = source;
        var reviewed = baseline;
        var revision = draftRevision;
        bool Exact() => current() && ReferenceEquals(source, selected) && ReferenceEquals(baseline, reviewed)
            && draftRevision == revision;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        var text = "Delete only this Kora-owned single-file definition, not its directory or another source.\n"
            + selected.Kind + " / " + selected.Name + "\n" + selected.Location
            + "\n\nCOMPLETE REVIEWED DISK SOURCE\n" + reviewed.Files.Single().Text
            + "\n\nUnsaved editor text is kept; it is neither saved nor deleted. Finish source recovery first."
            + "\nThe source is blocked from future use before deletion. Existing reviews and selections become invalid through the same use policy and catalogue reload."
            + "\nAlready accepted work is not physically cancelled. Separate grants, history and audit stay unchanged; related records and external references are not rewritten or removed."
            + "\nOther applications, sync and external references have not all been inventoried. Restoring file bytes does not enable their use."
            + "\nNo backup, archive, automatic undo or repeat is provided.";
        var deleted = false;
        try
        {
            var outcome = await management.Delete(reviewed, async admitted =>
            {
                if (await ReviewWrite("Review exact owned definition deletion", text, selected, reviewed.Files,
                    "Deletes only this file, not its folder. No backup or automatic rollback. Unsaved text is kept. This step does not delete it.",
                    "Continue deletion", Exact, reviewed, admitted) is not "Continue deletion") { return false; }
                RequireCurrent(Exact, admitted);
                return await ReviewWrite("Confirm exact owned definition deletion",
                    text + "\n\nThis confirmation authorizes only the unchanged reviewed kind, source, root, revision and complete bytes.",
                    selected, reviewed.Files, "Deletes only this file, not its folder. No backup or automatic rollback. Unsaved text is kept."
                    + " Existing captured work, grants and history remain.",
                    "Delete exact owned file", Exact, reviewed, admitted) is "Delete exact owned file";
            }, Exact, deadline.Token);
            if (outcome is CustomizationDeletionOutcome.Cancelled)
            { window!.Status.Text = "Deletion cancelled. Source and editor draft unchanged."; return; }
            deleted = true;
            if (ReferenceEquals(source, selected)) { deletionRecoverySource = selected; }
            var reloaded = reload.ReloadNow();
            RequireCurrent(Exact, token);
            // Keep the raw draft and its baseline visible for explicit recovery, never a new-file Save.
            await Refresh(current, token);
            RequireCurrent(Exact, token);
            window!.Status.Text = reloaded
                ? "The exact owned source was deleted and the catalogue reloaded. Your draft is kept. Save cannot recreate the deleted original; use a distinct Kora copy to recover it. No unrelated definition or grant was removed."
                : "The exact owned source was deleted, but the catalogue could not reload. The source stays blocked and your draft is kept. Resolve that reload failure before further use. Undo is not confirmed; no automatic recreation or repeat is available.";
        }
        catch (Exception exception) when ((deleted || exception is CustomizationDeletionUnconfirmedException)
            && exception is not OutOfMemoryException)
        {
            if (ReferenceEquals(source, selected)) { deletionRecoverySource = selected; }
            reload.ReloadNow();
            throw new CustomizationDeletionUnconfirmedException(exception);
        }
    }
}
