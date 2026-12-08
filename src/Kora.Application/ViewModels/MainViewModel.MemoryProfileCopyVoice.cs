using Kora.Application.Memory;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Memory;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private sealed record InspectedSelectedMemory(MemoryNumberedSnapshot Snapshot, int Number, MemoryRecord Source);
    private sealed record MemoryProfileCopyVoice(SessionMemoryCopyReview Review, InspectedSelectedMemory Inspected,
        RequestOrigin Origin, MemoryContentClass Classification);

    private InspectedSelectedMemory? inspectedSelectedMemory;
    private MemoryProfileCopyVoice? memoryProfileCopyVoice;

    private void ClearMemoryProfileCopy()
    {
        memoryProfileCopyVoice?.Review.Dispose();
        memoryProfileCopyVoice = null;
    }

    private async Task ExecuteMemoryProfileCopyChoiceAsync(MemoryCommand command, RequestOrigin origin, Func<bool> admitted)
    {
        if (command.CancelProfileCopy)
        {
            ClearMemoryProfileCopy();
            ShowInformation("Memory copy cancelled.", "No pending profile copy will run. Check device memories if an admission outcome was uncertain.");
            return;
        }
        var service = memoryCommands!;
        if (command.Operation == MemoryCommandOperation.Propose)
        {
            ClearMemoryProfileCopy();
            var inspected = inspectedSelectedMemory;
            if (inspected is null || command.RowNumber != inspected.Number
                || !ReferenceEquals(inspected.Snapshot, memoryNumberedSnapshot))
            { throw new InvalidOperationException("Inspect this exact number in the current memory list first."); }
            bool Current() => admitted() && ReferenceEquals(inspected.Snapshot, memoryNumberedSnapshot)
                && inspected.Snapshot.IsCurrent() && service.ControlRevision == inspected.Snapshot.ControlRevision;
            await ValidateMemoryCopySnapshotAsync(inspected.Snapshot, origin, Current);
            SessionMemoryCopyReview? review = null;
            try
            {
                await service.RunSelectedSessionCopyInputAsync(inspected.Snapshot.Selection.Target, origin, Current, async () =>
                {
                    review = await service.InspectSessionCopyAsync(inspected.Snapshot.Selection.Target,
                        inspected.Source, Current, CancellationToken.None);
                    return new("observed", "Source-bound copy inspection; no candidate created.");
                }, CancellationToken.None);
                if (!Current()) { throw new OperationCanceledException("The selected memory changed."); }
                memoryProfileCopyVoice = new(review!, inspected, origin, command.CopyClassification!.Value);
            }
            catch
            {
                review?.Dispose();
                throw;
            }
        }
        var copy = memoryProfileCopyVoice;
        if (copy is null || copy.Origin != origin || !copy.Review.Current
            || !(command.Operation == MemoryCommandOperation.Propose ? copy.Review.CanPropose
                : command.Operation == MemoryCommandOperation.Review ? copy.Review.CanAccept : copy.Review.CanAdmit))
        { throw new InvalidOperationException("Start a fresh current Session-to-profile copy review."); }
        bool CopyCurrent() => admitted() && ReferenceEquals(copy, memoryProfileCopyVoice) && copy.Review.Current
            && ReferenceEquals(copy.Inspected.Snapshot, memoryNumberedSnapshot) && copy.Inspected.Snapshot.IsCurrent();
        await ValidateMemoryCopySnapshotAsync(copy.Inspected.Snapshot, origin, CopyCurrent);
        await ReviewSelectedMemoryChoiceAsync(command, origin, copy.Inspected.Snapshot,
            MemoryProfileCopyReadback(copy, command.Operation), CopyCurrent);
    }

    private Task<MemoryCommandResult> ValidateMemoryCopySnapshotAsync(MemoryNumberedSnapshot snapshot,
        RequestOrigin origin, Func<bool> current) =>
        memoryCommands!.ExecuteAsync(new(MemoryCommandOperation.List, snapshot.Selection.Target.Authority.SessionId.Value),
            origin, current, CancellationToken.None, exactSnapshot: snapshot.Rows.Select(row => row.Summary).ToArray());

    private async Task CompleteMemoryProfileCopyChoiceAsync(MemoryProfileCopyVoice copy, MemoryCommand command,
        RequestOrigin origin, Func<bool> current)
    {
        await ValidateMemoryCopySnapshotAsync(copy.Inspected.Snapshot, origin, current);
        var service = memoryCommands!;
        var admitted = CaptureSelectedMemoryAdmission(command, origin);
        bool Present() => admitted() && ReferenceEquals(copy, memoryProfileCopyVoice) && copy.Inspected.Snapshot.IsCurrent();
        var result = await service.RunSelectedSessionCopyInputAsync(copy.Inspected.Snapshot.Selection.Target, origin, Present, async () =>
        {
            var changed = command.Operation switch
            {
                MemoryCommandOperation.Propose => await service.ProposeSessionCopyAsync(copy.Review, copy.Classification, CancellationToken.None),
                MemoryCommandOperation.Review => await service.ReviewSessionCopyAsync(copy.Review, true, CancellationToken.None),
                _ => await service.AdmitSessionCopyAsync(copy.Review, CancellationToken.None),
            };
            return new(changed.Outcome.ToString(), changed.Reason.ToString());
        }, CancellationToken.None);
        var present = Present();
        if (result.Outcome is not nameof(MemoryOutcome.Succeeded) || command.Operation == MemoryCommandOperation.Admit)
        { ClearSelectedMemoryChoice(); }
        if (!present) { return; }
        Transcript = "Original-user memory management; no model turn.";
        ShowInformation("Memory copy " + result.Outcome + ".", MemoryProfileCopyReadback(copy, command.Operation)
            + "\n" + result.Message + (result.Outcome is not nameof(MemoryOutcome.Succeeded)
                ? " Check device memories before a fresh request; no rollback or automatic retry is claimed."
                : command.Operation == MemoryCommandOperation.Propose
                    ? " Proposed, not saved. Request memory copy accept next."
                    : command.Operation == MemoryCommandOperation.Review
                        ? " Accepted, not saved. Request memory copy admit next."
                        : " Admission completed. Inspect the new device memory separately."));
    }

    private static string MemoryProfileCopyReadback(MemoryProfileCopyVoice copy, MemoryCommandOperation operation) =>
        copy.Inspected.Snapshot.Selection.Readback + " Memory copy "
        + (operation == MemoryCommandOperation.Propose ? "propose" : operation == MemoryCommandOperation.Review ? "accept" : "admit")
        + ". " + MemoryRowReadback(copy.Inspected.Snapshot.Rows[copy.Inspected.Number - 1], copy.Inspected.Number)
        + " Fresh classification " + copy.Classification + ". NEW DeviceProfile scope on this same device profile."
        + " After separate admission, this copy has an independent lifetime: deleting the conversation or forgetting"
        + " the original does not delete the profile copy. Disable or forget the copy separately."
        + " Acceptance alone saves nothing. The original Session memory is unchanged."
        + " No receipt, grant, review, retention deadline or use authority is inherited. No automatic use or model read."
        + " The value is not spoken. This copy review expires sixty seconds after it was opened.";
}
