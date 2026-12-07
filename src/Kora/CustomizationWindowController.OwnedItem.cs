using Avalonia.Threading;

using Kora.Application.Definitions;
using Kora.Core.Artifacts;
using Kora.Core.Customizations;
using InstructionMutationAnswer = Kora.Application.Definitions.IInstructionMutationReview.Answer;

namespace Kora;

// The ⋯ menu actions for Kora-owned instructions and prompts: Rename, Finish rename, Restore previous version,
// Check for problems, Compare with saved and Update from saved file. Each works on the exact saved file shown.
internal sealed partial class CustomizationWindowController
{
    private OwnedInstructionSnapshot? ownedBaseline;
    private OwnedInstructionRestorePoint? lastConfirmedSave;
    private CancellationTokenSource? ownedReviewLifetime;
    private Func<bool>? ownedConfigurationCurrent;
    private readonly HashSet<CustomizationKind> unfinishedRenames = [];

    private OwnedInstructionEditorActions? OwnedActions(CustomizationSource? item) => item switch
    {
        { Scope: CustomizationScope.Kora, Kind: CustomizationKind.Instruction } => ownedInstructions,
        { Scope: CustomizationScope.Kora, Kind: CustomizationKind.Prompt } => ownedPrompts,
        _ => null,
    };

    private OwnedInstructionEditorActions? OwnedActions(CustomizationKind kind) => kind switch
    {
        CustomizationKind.Instruction => ownedInstructions,
        CustomizationKind.Prompt => ownedPrompts,
        _ => null,
    };

    private bool IsOwned(CustomizationSource? item) => OwnedActions(item) is not null;

    private async Task<CustomizationSnapshot?> ReadSelected(CustomizationSource selected, bool recovery,
        Func<bool> current, CancellationToken token)
    {
        try { return await management.Read(selected, recovery, current, token); }
        catch (InvalidOperationException) when (OwnedActions(selected) is { } actions)
        {
            // An unfinished rename blocks reading this kind; show Finish rename instead of a dead end.
            RequireCurrent(current, token);
            if (await actions.ReviewRenameRecovery(current, token) is null) { throw; }
            RequireCurrent(current, token);
            unfinishedRenames.Add(selected.Kind);
            source = null;
            ShowDraft();
            ShowRenameRecovery();
            window!.Status.Text = "A rename didn't finish. Choose Finish rename, then select the item again.";
            return null;
        }
    }

    private async Task<OwnedInstructionSnapshot?> InspectOwned(CustomizationSource selected, CustomizationSnapshot snapshot,
        Func<bool> current, CancellationToken token)
    {
        if (OwnedActions(selected) is not { } actions) { return null; }
        OwnedInstructionSnapshot? owned;
        // A file Kora can't read as an instruction or prompt can still be opened and fixed; only the menu actions need this.
        try { owned = await actions.Inspect(selected.Name, current, token); }
        catch (InvalidDataException) { return null; }
        RequireCurrent(current, token);
        var primary = snapshot.Files.SingleOrDefault(file => string.Equals(file.Name, selected.PrimaryFile, StringComparison.Ordinal));
        // The menu actions use this only while it is the same file as the one shown.
        return owned is not null && primary is not null && owned.Document.CopyBytes().AsSpan().SequenceEqual(primary.CopyBytes())
            ? owned : null;
    }

    private void RequireCommandItem(CustomizationCommand command)
    {
        if (command.Kind is { } kind && source?.Kind != kind)
        {
            throw new InvalidOperationException("Select the " + (kind == CustomizationKind.Prompt ? "prompt" : "instruction")
                + " first, then try again.");
        }
    }

    private async Task RouteItemCommand(CustomizationCommand command, Func<bool> current, CancellationToken token)
    {
        var opened = window!;
        if (command.Operation is "Finish rename")
        {
            if (command.Kind is { } kind) { opened.Kind = kind; }
            await RenameOwned(recover: true, current, token);
            return;
        }
        if (command.Operation is "Cancel")
        {
            opened.CancelReview();
            RetirePromptAuthoring();
            opened.Status.Text = "This item operation was cancelled. Inspect the selected item before another edit or save; no new result is confirmed.";
            return;
        }
        RequireCommandItem(command);
        switch (command.Operation)
        {
            case "Save": await Save(current, token); break;
            case "Reload":
                if (source is not null && await LeaveDraft(current, token)) { await Inspect(source, false, current, token); }
                break;
            case "Save as copy": opened.NewName.Text = command.Name; await Copy(current, token); break;
            case "Rename": opened.RenameInput.Text = command.Name; await RenameOwned(recover: false, current, token); break;
            case "Check for problems": await CheckOwned(compare: false, current, token); break;
            case "Compare with saved": await CheckOwned(compare: true, current, token); break;
            case "Update from saved file": await UpdateFromSaved(current, token); break;
            default: await RestorePrevious(current, token); break;
        }
    }

    private void ShowItemState(CustomizationView opened)
    {
        opened.SetRestoreAvailable(lastConfirmedSave is not null && ReferenceEquals(lastConfirmedSave.Current, ownedBaseline)
            && baseline?.RecoveryDetails is null);
        ShowRenameRecovery();
        ShowBuiltInSkillRun();
    }

    private void ShowRenameRecovery() =>
        window?.SetRenameRecovery(OwnedActions(window.Kind) is not null && unfinishedRenames.Contains(window.Kind));

    private void CancelOwnedReviews()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(CancelOwnedReviews); return; }
        ownedReviewLifetime?.Cancel();
        window?.CloseComparison();
    }

    private void ClearRestore()
    {
        lastConfirmedSave = null;
        window?.SetRestoreAvailable(false);
    }

    private void ClearOwnedState()
    {
        ownedReviewLifetime?.Cancel();
        ownedBaseline = null;
        lastConfirmedSave = null;
        bodyDictation?.Dispose();
        bodyDictation = null;
    }

    // A save made here can be undone once with Restore previous version. Only instructions in the current format support it.
    private void RememberConfirmedSave(OwnedInstructionSnapshot? previous, OwnedInstructionSnapshot? saved)
    {
        ClearRestore();
        if (previous is null || saved is null || ownedInstructions is not { } actions
            || source is not { Scope: CustomizationScope.Kora, Kind: CustomizationKind.Instruction }
            || !actions.IsRefinementSourceObserved(saved))
        { return; }
        var point = new OwnedInstructionRestorePoint(previous, saved);
        try { _ = actions.PrepareRestore(point); }
        catch (InvalidDataException) { return; }
        lastConfirmedSave = point;
        window?.SetRestoreAvailable(true);
    }

    private (CustomizationView Window, CustomizationSource Source, OwnedInstructionEditorActions Actions) RequireOwnedItem()
    {
        if (window is not { } opened || source is not { } selected || OwnedActions(selected) is not { } actions)
        { throw new InvalidOperationException("Select a Kora instruction or prompt first."); }
        if (baseline?.RecoveryDetails is not null)
        { throw new InvalidOperationException("Finish recovering this item first."); }
        return (opened, selected, actions);
    }

    private async Task CheckOwned(bool compare, Func<bool> current, CancellationToken token)
    {
        var (opened, selected, actions) = RequireOwnedItem();
        opened.ValidationStatus.Text = string.Empty;
        opened.CloseComparison();
        var original = ownedBaseline;
        var saved = original?.Document.Text ?? baseline?.Files
            .SingleOrDefault(file => string.Equals(file.Name, selected.PrimaryFile, StringComparison.Ordinal))?.Text;
        var text = opened.Editor.Text ?? string.Empty;
        var revision = draftRevision;
        var input = main.CaptureDefinitionObservationEligibility();
        bool Exact() => current() && input() && ReferenceEquals(source, selected) && ReferenceEquals(ownedBaseline, original)
            && draftRevision == revision;
        OwnedDraftComparison? comparison = null;
        var observation = compare
            ? (comparison = await actions.CompareDraft(selected.Name, original, text, logger, Exact, token)).Validation
            : await actions.ValidateDraft(selected.Name, original, text, logger, Exact, token);
        if (!Exact() || !actions.IsDraftValidationCurrent(observation)) { return; }
        opened.ValidationStatus.Text = observation.Supported
            ? "No problems found. Nothing was saved."
            : "Problem found: " + observation.Failure + " Nothing was saved.";
        if (comparison is null) { return; }
        opened.ShowComparison("Compare with saved",
            (saved is null ? "This item hasn't been saved yet."
                : comparison.ExactBytes ? "Your text is the same as the saved file."
                : "Changed: " + comparison.ChangedFields + ".")
            + " The saved file is on the left and your changes are on the right. Nothing is saved.",
            saved, text, () => Exact() && actions.IsDraftValidationCurrent(observation));
    }

    private async Task UpdateFromSaved(Func<bool> current, CancellationToken token)
    {
        var (opened, selected, actions) = RequireOwnedItem();
        if (ownedBaseline is not { } original || baseline is null || opened.Editor.IsReadOnly)
        { throw new InvalidOperationException("Save this item first. There's no saved file to update from."); }
        var text = opened.Editor.Text ?? string.Empty;
        var revision = draftRevision;
        var input = main.CaptureCustomizationItemObservation();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        ownedReviewLifetime = cancellation;
        var configuration = main.CaptureCustomizationHostedConfiguration();
        ownedConfigurationCurrent = configuration;
        bool Exact() => !cancellation.IsCancellationRequested && current() && input() && configuration()
            && ReferenceEquals(source, selected) && ReferenceEquals(ownedBaseline, original) && draftRevision == revision;
        try
        {
            var result = await actions.RebaseDraft(selected.Name, original, text, (proposal, admitted) =>
                opened.ReviewRebase(proposal, RebaseDetails(proposal),
                    () => Exact() && actions.IsDraftValidationCurrent(proposal.Draft.Validation), admitted,
                    ItemDecision("Update from saved file", RebaseDetails(proposal),
                        () => Exact() && actions.IsDraftValidationCurrent(proposal.Draft.Validation))),
                logger, Exact, cancellation.Token);
            if (!Exact()) { return; }
            if (result is null) { opened.Status.Text = "Update cancelled. Nothing changed."; return; }
            var latest = await management.Read(selected, false, Exact, cancellation.Token);
            RequireCurrent(Exact, cancellation.Token);
            if (await InspectOwned(selected, latest, Exact, cancellation.Token) is not { } observed
                || !string.Equals(observed.Revision, result.Latest.Revision, StringComparison.Ordinal))
            { throw new InvalidOperationException("The saved file changed again. Choose Update from saved file again."); }
            FlushBuffer();
            baseline = latest;
            ownedBaseline = observed;
            draft = latest.Files.Select(file => string.Equals(file.Name, selectedFile, StringComparison.Ordinal)
                ? draft.Single(edited => string.Equals(edited.Name, selectedFile, StringComparison.Ordinal)) : file).ToList();
            ClearRestore();
            draftRevision++;
            ShowDraft(text);
            opened.Status.Text = "Your changes now build on the saved file. They are kept as they are and aren't saved yet.";
        }
        finally
        {
            if (ReferenceEquals(ownedReviewLifetime, cancellation))
            { ownedReviewLifetime = null; ownedConfigurationCurrent = null; }
        }
    }

    private static string RebaseDetails(OwnedDraftRebase proposal) =>
        (proposal.SameRevision ? "The saved file hasn't changed since you opened it."
            : proposal.SameSourceBytes ? "The saved file was written again but its text is the same."
            : "The saved file changed since you opened it. Changed: " + proposal.ChangedFields + ".")
        + "\nUpdating keeps your changes exactly as they are and doesn't merge anything. "
        + "Your next save is compared with the saved file shown in the middle.";

    private async Task RenameOwned(bool recover, Func<bool> current, CancellationToken token)
    {
        var opened = window!;
        var kind = recover ? opened.Kind : source?.Kind ?? opened.Kind;
        CustomizationSource? selected = null;
        OwnedInstructionEditorActions actions;
        if (recover)
        {
            actions = OwnedActions(kind) ?? throw new InvalidOperationException("Finish rename is for Kora instructions and prompts.");
            if (Dirty()) { throw new InvalidOperationException("Save or reload your changes first."); }
        }
        else
        {
            (opened, selected, actions) = RequireOwnedItem();
            if (Dirty()) { throw new InvalidOperationException("Save or reload your changes before renaming."); }
            if (ownedBaseline is null) { throw new InvalidOperationException("Save this item before renaming it."); }
        }
        var original = ownedBaseline;
        var revision = draftRevision;
        var channel = main.CaptureCustomizationItemObservation();
        var expires = DateTimeOffset.UtcNow.AddMinutes(2);
        bool Exact() => current() && channel() && (selected is null || ReferenceEquals(source, selected)) && ReferenceEquals(ownedBaseline, original)
            && draftRevision == revision && DateTimeOffset.UtcNow < expires;
        async Task<OwnedInstructionRenameReview?> Review() => recover ? await actions.ReviewRenameRecovery(Exact, token)
            : await actions.ReviewRename(original!, opened.RenameInput.Text?.Trim() ?? string.Empty, Exact, token);
        var review = await Review();
        if (review is null)
        {
            unfinishedRenames.Remove(kind);
            ShowRenameRecovery();
            opened.Status.Text = "There's no unfinished rename.";
            return;
        }
        var renaming = selected ?? sources.FirstOrDefault(item => item.Kind == kind && item.Scope == CustomizationScope.Kora
            && string.Equals(item.Name, review.Proposal.Source.Name, StringComparison.Ordinal));
        var wasOff = renaming is not null && management.IsDisabled(renaming);
        if (wasOff)
        {
            // An item that was switched off stays off under its new name. The new name is switched off before the rename
            // is reviewed, so the renamed item is never usable. If the rename doesn't happen, the unused name stays off.
            var destination = Path.Combine(Path.GetDirectoryName(renaming!.Location)!,
                review.Proposal.DestinationName + OwnedDefinitionKind.Extension(CustomizationLayout.ArtifactKind(kind)));
            var renamedUse = renaming with
            {
                Id = ArtifactUseIdentity.File(destination), Name = review.Proposal.DestinationName,
                Location = destination, PrimaryFile = Path.GetFileName(destination),
            };
            if (!management.IsDisabled(renamedUse))
            {
                await management.SetDisabled(renamedUse, true, static (_, _) => Task.FromResult(true), Exact, token);
                review = await Review() ?? throw new InvalidOperationException("The unfinished rename was completed elsewhere. Select the item again.");
            }
        }
        OwnedInstructionSnapshot? saved;
        try
        {
            saved = await actions.Rename(review,
                (_, _) => throw new InvalidOperationException("Use the admitted rename answer."),
                reload.ReconcileRenamedInstruction, Exact, token,
                (exact, admitted) => ConfirmRename(opened, exact, Exact, admitted));
        }
        catch (InstructionRenameUnconfirmedException exception)
        {
            unfinishedRenames.Add(kind);
            ShowRenameRecovery();
            throw new InvalidOperationException("The rename didn't finish. Choose Finish rename to complete it.", exception);
        }
        if (!Exact()) { return; }
        if (saved is null) { opened.Status.Text = "Rename cancelled. Nothing changed."; return; }
        unfinishedRenames.Remove(kind);
        opened.HideRename();
        reload.ReloadNow();
        await Refresh(current, token);
        RequireCurrent(current, token);
        var renamed = sources.FirstOrDefault(item => item.Kind == kind && item.Scope == CustomizationScope.Kora
            && string.Equals(item.Name, saved.Name, StringComparison.Ordinal));
        if (renamed is null)
        {
            source = null; baseline = null; ownedBaseline = null; draft = []; ClearRestore(); ShowDraft();
            opened.Status.Text = $"Renamed to {saved.Name}. Select it to keep editing.";
            return;
        }
        ClearRestore();
        await Inspect(renamed, false, current, token);
        RenderSources();
        opened.Status.Text = $"Renamed {review.Proposal.Source.Name} to {saved.Name}."
            + (wasOff ? " It stays switched off." : string.Empty);
    }

    private async Task<InstructionMutationAnswer> ConfirmRename(CustomizationView opened, OwnedInstructionRenameReview review,
        Func<bool> current, CancellationToken token)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        { return await Dispatcher.UIThread.InvokeAsync(() => ConfirmRename(opened, review, current, token)); }
        if (!current()) { throw new OperationCanceledException("The rename decision is no longer current."); }
        var proposal = review.Proposal;
        var label = proposal.Source.Document.Definition.Kind == ArtifactKind.Prompt ? "prompt" : "instruction";
        var details = (review.Recovery is null
                ? $"Rename the {label} {proposal.Source.Name} to {proposal.DestinationName}?"
                : $"Finish renaming the {label} {proposal.Source.Name} to {proposal.DestinationName}?")
            + "\nOnly the file name and the name inside the file change. Left is the file now and right is the renamed file."
            + (review.Dependents.Count == 0 ? string.Empty
                : "\nThese agents still refer to the old name and won't be changed: "
                    + string.Join(", ", review.Dependents.Select(item => item.Name)) + ".")
            + "\nIf the rename is interrupted, choose Finish rename to complete it. Nothing is undone automatically.";
        var decision = ItemDecision(review.Recovery is null ? "Rename" : "Finish rename",
            $"Rename the {label} {proposal.Source.Name} to {proposal.DestinationName}. "
            + "Only the file name and the name inside the file change. "
            + "If the rename is interrupted, choose Finish rename to complete it. Nothing is undone automatically.", current);
        var accepted = await opened.Choose(review.Recovery is null ? "Rename " + label : "Finish rename",
            details, proposal.Source.Document.Text, proposal.Proposed.Text,
            [review.Recovery is null ? "Rename" : "Finish rename", "Cancel"], token, decision) == 0 && current();
        return decision.Answer ?? InstructionMutationAnswer.Capture(accepted, current);
    }

    private async Task RestorePrevious(Func<bool> current, CancellationToken token)
    {
        var (opened, selected, _) = RequireOwnedItem();
        if (lastConfirmedSave is not { } point || ownedInstructions is not { } actions
            || selected.Kind != CustomizationKind.Instruction || !ReferenceEquals(ownedBaseline, point.Current) || opened.Editor.IsReadOnly)
        { throw new InvalidOperationException("There's no previous version to restore. Restore is available after you save in this window."); }
        if (Dirty())
        {
            var decision = ItemDecision("Unsaved changes",
                "Restoring the previous version replaces your unsaved changes. Save them first, discard them, or cancel.", current);
            var choice = await opened.Choose("Unsaved changes",
                "Restoring the previous version replaces your unsaved changes. Save them first, discard them, or cancel.",
                point.Current.Document.Text, opened.Editor.Text, ["Save my changes", "Discard my changes", "Cancel"], token, decision);
            if (!current() || !ReferenceEquals(lastConfirmedSave, point)) { return; }
            if (choice == 0)
            {
                await Save(current, token);
                opened.Status.Text = "Your changes are saved. Choose Restore previous version again to go back to the version before.";
                return;
            }
            if (choice != 1) { return; }
            draft = baseline!.Files.ToList();
            draftRevision++;
            ShowDraft();
        }
        var revision = draftRevision;
        var input = main.CaptureCustomizationItemObservation();
        var clock = restoreTime ?? TimeProvider.System;
        var expiresAt = clock.GetUtcNow().AddMinutes(2);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        ownedReviewLifetime = cancellation;
        var configuration = main.CaptureCustomizationHostedConfiguration();
        ownedConfigurationCurrent = configuration;
        bool Exact() => !cancellation.IsCancellationRequested && current() && input() && configuration()
            && ReferenceEquals(lastConfirmedSave, point) && ReferenceEquals(ownedBaseline, point.Current)
            && ReferenceEquals(source, selected) && draftRevision == revision && clock.GetUtcNow() < expiresAt;
        try
        {
            var result = await actions.Restore(point, async (proposed, admitted) =>
                await Dispatcher.UIThread.InvokeAsync(async () => Exact() && await opened.Choose("Restore previous version",
                    $"Go back to the version of {selected.Name} saved before your last save in this window?\n"
                    + "Left is the saved file now and right is the previous version. You'll confirm the save next.",
                    point.Current.Document.Text, proposed.Text, ["Continue", "Cancel"], admitted,
                    ItemDecision("Restore previous version",
                        $"Go back to the version of {selected.Name} saved before your last save in this window? "
                        + "Left is the saved file now and right is the previous version. You'll confirm the save next.", Exact)) == 0 && Exact()),
                new NativeInstructionMutationReview(opened, selected.Location, Exact, main: main), Exact, cancellation.Token);
            if (!Exact()) { return; }
            if (!result.Published) { opened.Status.Text = "Restore cancelled. Nothing changed."; return; }
            ClearRestore();
            if (!reload.ReloadNow() || result.Current is not { } restored || !actions.IsRefinementSourceObserved(restored))
            { throw new InstructionPublicationUnconfirmedException(token.IsCancellationRequested,
                new IOException("The restored version was saved, but Kora couldn't read its definitions again.")); }
            var snapshot = await management.Read(selected, false, current, token);
            RequireCurrent(current, token);
            baseline = snapshot; draft = snapshot.Files.ToList(); draftRevision++;
            ownedBaseline = await InspectOwned(selected, snapshot, current, token);
            RememberConfirmedSave(point.Current, ownedBaseline);
            ShowDraft();
            RenderSources();
            opened.Status.Text = "Restored the previous version and saved it.";
        }
        catch
        {
            ClearRestore();
            throw;
        }
        finally
        {
            if (ReferenceEquals(ownedReviewLifetime, cancellation))
            { ownedReviewLifetime = null; ownedConfigurationCurrent = null; }
        }
    }
}
