using System.Globalization;
using Kora.Application.Hosting;
using Kora.Application.Memory;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private sealed record MemoryNumberedSnapshot(SessionSelectedTarget Selection, long ControlRevision,
        IReadOnlyList<MemoryManagementService.SelectedVoiceRow> Rows, Func<bool> IsCurrent);

    private sealed record SelectedMemoryChoice(MemoryCommand Command, RequestOrigin Origin,
        MemoryNumberedSnapshot? Snapshot, string Readback, Func<bool> IsCurrent, DateTimeOffset ExpiresUtc,
        MemoryProfileCopyVoice? ProfileCopy, MemoryContextVoiceCapture? Context = null,
        MemoryBatchVoiceChoice? Batch = null);

    private sealed record MemoryBatchVoiceChoice(MemoryBatchWorkflow Workflow, MemoryBatchReview Review, Guid DecisionId);

    private MemoryNumberedSnapshot? memoryNumberedSnapshot;
    private SelectedMemoryChoice? selectedMemoryChoice;
    private MemoryBatchWorkflow? selectedMemoryBatch;
    private bool memorySelectedBusy;
    private long memorySelectedRevision;

    private void ClearSelectedMemoryChoice()
    {
        Interlocked.Increment(ref memorySelectedRevision);
        memoryNumberedSnapshot = null;
        selectedMemoryChoice = null;
        selectedMemoryBatch?.Dispose();
        selectedMemoryBatch = null;
        ClearMemoryContextVoice();
        ClearMemoryProfileCopy();
        inspectedSelectedMemory = null;
    }

    private Func<bool> CaptureSelectedMemoryAdmission(MemoryCommand command, RequestOrigin origin)
    {
        var privacy = privacyObservation.Current.TopologyRevision;
        var recovery = Volatile.Read(ref voiceRecoveryRevision);
        var call = CallPolicyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        var service = memoryCommands;
        var revision = Volatile.Read(ref memorySelectedRevision);
        var activationPrefixed = command.ActivationPrefixed;
        // Listening for the owned confirmation does not revoke the memory source's speech permission.
        return () => !disposed && ReferenceEquals(service, memoryCommands)
            && revision == Volatile.Read(ref memorySelectedRevision)
            && IsHostInputEligible && CanRevealPrivatePresentation && !IsProtectedCall
            && !IsResponseInteractionPending && composerDictation?.IsActive != true
            && promptInputVoice?.IsActive != true && questionVoiceReplies?.IsActive != true
            && activeCustomizationVoice is null && privacyObservation.Current.TopologyRevision == privacy
            && Volatile.Read(ref voiceRecoveryRevision) == recovery && CallPolicyRevision == call
            && assistantNameConfiguration.Get().Revision == name && auditImpactOwnerRevision() == owner
            && (origin == RequestOrigin.LocalUi || origin == RequestOrigin.ActivatedVoice
                && activationPrefixed && IsVoiceEnabled && HasVoiceConsent
                && CallObservation.AllowActivation && voiceOwnershipEligible() && IsPrivateSpeechPresentationEligible && IsSpeechOutputAvailable
                && EffectiveResponseMode != ResponseOutputMode.VisualOnly && !IsCallVisualOverrideActive);
    }

    private async Task ExecuteSelectedMemoryChoiceAsync(MemoryCommand command, SecurityAuditInitiator initiator)
    {
        if (memorySelectedBusy)
        {
            ClearSelectedMemoryChoice();
            ShowFailure("Memory choice not confirmed.", "Wait for the current memory readback to finish, then request memory list selected again.");
            return;
        }
        memorySelectedBusy = true;
        try
        {
            var service = memoryCommands!;
            var origin = OriginalOrigin(initiator);
            var admitted = CaptureSelectedMemoryAdmission(command, origin);
            if (!admitted() || origin == RequestOrigin.ActivatedVoice && !IsSpeechResponseEnabled)
            { throw new InvalidOperationException("Memory choices require current private original-user admission."); }
            if (command.CancelChoice)
            {
                if (selectedMemoryChoice is { Batch: { } batch } pending)
                {
                    DecisionAnswer.Capture(batch.DecisionId, batch.Review.Session, pending.Snapshot!.ControlRevision,
                        pending.Origin, false);
                    batch.Workflow.Dispose();
                    selectedMemoryBatch = null;
                }
                selectedMemoryChoice = null;
                ClearMemoryContextVoice();
                ClearMemoryProfileCopy();
                ShowInformation("Memory choice cancelled.", "No pending memory choice will run.");
                return;
            }
            if (command.ConfirmChoice)
            {
                var choice = selectedMemoryChoice;
                selectedMemoryChoice = null;
                if (choice is null || choice.Batch is null && choice.Origin != origin || !choice.IsCurrent()
                    || DateTimeOffset.UtcNow >= choice.ExpiresUtc)
                { throw new InvalidOperationException("Request a fresh memory choice and complete its readback first."); }
                bool Current() => admitted() && choice.IsCurrent() && DateTimeOffset.UtcNow < choice.ExpiresUtc;
                if (choice.Batch is not null)
                {
                    await CompleteSelectedMemoryBatchAsync(choice, Current);
                    return;
                }
                if (choice.Context is { } context)
                {
                    await CompleteMemoryContextVoiceAsync(context, Current);
                    return;
                }
                if (choice.ProfileCopy is { } copy)
                {
                    await CompleteMemoryProfileCopyChoiceAsync(copy, choice.Command, origin, Current);
                    return;
                }
                var result = await service.ExecuteAsync(choice.Command, origin, Current, CancellationToken.None,
                    exactSnapshot: choice.Snapshot?.Rows.Select(row => row.Summary).ToArray());
                var present = admitted();
                ClearSelectedMemoryChoice();
                if (!present) { return; }
                ShowSelectedMemoryResult(result, choice.Readback);
                return;
            }

            selectedMemoryChoice = null;
            selectedMemoryBatch?.Dispose();
            selectedMemoryBatch = null;
            ClearMemoryContextVoice();
            if (command.Question is not null)
            {
                await ReviewMemoryContextVoiceAsync(command, origin, admitted);
                return;
            }
            if (command.ProfileCopy)
            {
                await ExecuteMemoryProfileCopyChoiceAsync(command, origin, admitted);
                return;
            }
            ClearMemoryProfileCopy();
            if (command.UseSelectedTarget)
            {
                var selection = CaptureSessionSelectedTarget(admitted);
                var control = service.ControlRevision;
                bool Current() => admitted() && selection.IsCurrent() && service.ControlRevision == control;
                var exact = command with { SessionId = selection.Target.Authority.SessionId.Value, UseSelectedTarget = false };
                if (command.Operation == MemoryCommandOperation.List)
                {
                    memoryNumberedSnapshot = null;
                    inspectedSelectedMemory = null;
                    if (origin == RequestOrigin.ActivatedVoice)
                    { await SpeakExactQuestionAsync(selection.Readback, Current, CancellationToken.None); }
                    IReadOnlyList<MemoryManagementService.SelectedVoiceRow> rows = [];
                    await service.ExecuteAsync(exact, origin, Current, CancellationToken.None,
                        selectedVoiceRows: observed => rows = observed);
                    var readback = selection.Readback + " Memory list. "
                        + (rows.Count == 0 ? "No memory entries." : string.Join(" ", rows.Select((row, index) => MemoryRowReadback(row, index + 1))));
                    if (origin == RequestOrigin.ActivatedVoice)
                    { await SpeakExactQuestionAsync(readback, Current, CancellationToken.None); }
                    if (!Current()) { throw new OperationCanceledException("The selected conversation changed."); }
                    memoryNumberedSnapshot = new(selection, control, rows, Current);
                    Transcript = "Original-user memory management; no model turn.";
                    ShowInformation("Memory list ready.", readback + " Inspect a number before review. Memory values are never spoken.");
                    sessionPresentationSources.Add(exact.SessionId!.Value);
                    return;
                }
                var proposalReadback = selection.Readback + " Memory propose. Classification "
                    + command.Candidate!.ContentClass + ". New proposed candidate; revision not yet assigned. The value is not spoken.";
                await ReviewSelectedMemoryChoiceAsync(exact, origin, null, proposalReadback, Current);
                return;
            }

            var snapshot = memoryNumberedSnapshot;
            if (command.BatchRows.Count > 0)
            {
                if (snapshot is null || !snapshot.IsCurrent() || service.ControlRevision != snapshot.ControlRevision
                    || command.BatchRows.Any(selectedNumber => selectedNumber < 1 || selectedNumber > snapshot.Rows.Count))
                { throw new InvalidOperationException("The memory numbers have no current selected-conversation list."); }
                bool BatchCurrent() => admitted() && ReferenceEquals(snapshot, memoryNumberedSnapshot)
                    && snapshot.IsCurrent() && service.ControlRevision == snapshot.ControlRevision;
                await service.ExecuteAsync(new(MemoryCommandOperation.List, snapshot.Selection.Target.Authority.SessionId.Value),
                    origin, BatchCurrent, CancellationToken.None, exactSnapshot: snapshot.Rows.Select(item => item.Summary).ToArray());
                var workflow = selectedMemoryBatch = new(service);
                var operation = command.Operation == MemoryCommandOperation.Disable ? MemoryBatchOperation.Disable : MemoryBatchOperation.Forget;
                var review = await workflow.ReviewAsync(origin, operation, snapshot.Selection.Target.Authority.SessionId,
                    command.BatchRows.Select(selectedNumber => snapshot.Rows[selectedNumber - 1].Summary).ToArray(), BatchCurrent, CancellationToken.None);
                var readback = snapshot.Selection.Readback + " " + operation + " "
                    + command.BatchRows.Count.ToString(CultureInfo.InvariantCulture) + " selected Session memories."
                    + " Applied in the requested order; stops at the first failure. Earlier changes stay applied. "
                    + MemoryBatchPolicy.Disclosure(operation);
                await ReviewSelectedMemoryChoiceAsync(command, origin, snapshot, readback, BatchCurrent,
                    batch: new(workflow, review, Guid.NewGuid()));
                return;
            }
            var number = command.RowNumber!.Value;
            if (snapshot is null || !snapshot.IsCurrent() || service.ControlRevision != snapshot.ControlRevision
                || number < 1 || number > snapshot.Rows.Count)
            { throw new InvalidOperationException("The memory number has no current selected-conversation list."); }
            bool SnapshotCurrent() => admitted() && ReferenceEquals(snapshot, memoryNumberedSnapshot)
                && snapshot.IsCurrent() && service.ControlRevision == snapshot.ControlRevision;
            var row = snapshot.Rows[number - 1];
            var resolved = command with
            {
                SessionId = snapshot.Selection.Target.Authority.SessionId.Value, MemoryId = row.Summary.Id,
                Revision = row.Summary.Revision, RowNumber = null,
            };
            var text = snapshot.Selection.Readback + " Memory " + command.Operation.ToString().ToLowerInvariant()
                + (command.Operation == MemoryCommandOperation.Review ? command.Accept ? " accept. " : " reject. " : ". ")
                + MemoryRowReadback(row, number)
                + (command.Operation == MemoryCommandOperation.Edit
                    ? " Replacement classification " + command.Candidate!.ContentClass + ". The value is not spoken." : "");
            await service.ExecuteAsync(new(MemoryCommandOperation.List, resolved.SessionId), origin,
                SnapshotCurrent, CancellationToken.None, exactSnapshot: snapshot.Rows.Select(item => item.Summary).ToArray());
            if (command.Operation == MemoryCommandOperation.Inspect)
            {
                if (origin == RequestOrigin.ActivatedVoice)
                { await SpeakExactQuestionAsync(text, SnapshotCurrent, CancellationToken.None); }
                var result = await service.ExecuteAsync(resolved, origin, SnapshotCurrent, CancellationToken.None,
                    exactSnapshot: snapshot.Rows.Select(item => item.Summary).ToArray());
                if (!SnapshotCurrent()) { return; }
                inspectedSelectedMemory = new(snapshot, number, result.Inspected!);
                // Inspection stays in the original-user visual path, never in speech or model history.
                ShowSelectedMemoryResult(result, text);
                return;
            }
            await ReviewSelectedMemoryChoiceAsync(resolved, origin, snapshot, text, SnapshotCurrent);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ClearSelectedMemoryChoice();
            MemoryCommandFailed(logger, exception.GetType().Name);
            if (disposed || !IsHostInputEligible) { return; }
            ShowFailure("Memory choice not confirmed.",
                $"{AssistantName} couldn't confirm the memory choice. Choose one conversation in Sessions and request memory list selected again."
                + " Restore private speech outside a protected call for voice choices. No automatic retry or rollback is claimed.");
        }
        finally { memorySelectedBusy = false; }
    }

    private async Task ReviewSelectedMemoryChoiceAsync(MemoryCommand exact, RequestOrigin origin,
        MemoryNumberedSnapshot? snapshot, string readback, Func<bool> current, MemoryContextVoiceCapture? context = null,
        MemoryBatchVoiceChoice? batch = null)
    {
        var choice = new SelectedMemoryChoice(exact, origin, snapshot, readback, current, DateTimeOffset.UtcNow.AddMinutes(2),
            exact.ProfileCopy ? memoryProfileCopyVoice : null, context, batch);
        bool Current() => current() && DateTimeOffset.UtcNow < choice.ExpiresUtc;
        var text = readback + " Nothing has changed yet. Separately say confirm memory choice or cancel memory choice"
            + (exact.ProfileCopy ? " before the sixty-second copy review expires." : " within two minutes.");
        bool? reply = null;
        if (origin == RequestOrigin.ActivatedVoice)
        {
            reply = await SpeakExactQuestionAsync(text, Current,
                new("confirm memory choice", "cancel memory choice"), CancellationToken.None);
        }
        if (!Current()) { throw new OperationCanceledException("Memory choice changed during readback."); }
        selectedMemoryChoice = reply == false ? null : choice;
        if (reply == false && batch is not null)
        {
            DecisionAnswer.Capture(batch.DecisionId, batch.Review.Session, snapshot!.ControlRevision, origin, false);
            batch.Workflow.Dispose();
            selectedMemoryBatch = null;
        }
        if (reply == false && exact.ProfileCopy) { ClearMemoryProfileCopy(); }
        if (reply == false && context is not null) { ClearMemoryContextVoice(); }
        Transcript = "Original-user memory choice; no model turn.";
        ShowInformation(reply == false ? "Memory choice cancelled." : "Memory choice ready.", text);
        if (reply == true)
        {
            // The exact reply is a separate admitted voice input, not a local-UI replay.
            await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, async () =>
            {
                selectedMemoryChoice = null;
                if (batch is not null)
                {
                    await CompleteSelectedMemoryBatchAsync(choice, Current);
                    return;
                }
                if (context is not null)
                {
                    await CompleteMemoryContextVoiceAsync(context, Current);
                    return;
                }
                if (choice.ProfileCopy is { } copy)
                {
                    await CompleteMemoryProfileCopyChoiceAsync(copy, exact, RequestOrigin.ActivatedVoice, Current);
                    return;
                }
                var result = await memoryCommands!.ExecuteAsync(exact, RequestOrigin.ActivatedVoice, Current,
                    CancellationToken.None, exactSnapshot: snapshot?.Rows.Select(row => row.Summary).ToArray());
                var present = Current();
                ClearSelectedMemoryChoice();
                if (present) { ShowSelectedMemoryResult(result, readback); }
            });
        }
    }

    private async Task CompleteSelectedMemoryBatchAsync(SelectedMemoryChoice choice, Func<bool> current)
    {
        var batch = choice.Batch!;
        var snapshot = choice.Snapshot!;
        var answer = DecisionAnswer.Capture(batch.DecisionId, batch.Review.Session, snapshot.ControlRevision, choice.Origin, true);
        using var commit = HostActivity.BeginRoot(
            new(new(Guid.NewGuid()), answer.SessionId, new(Guid.NewGuid()), answer.AnswerChannel),
            HostActivityLayer.Application, HostOperation.Request, answer.Causes);
        try
        {
            await memoryCommands!.ExecuteAsync(new(MemoryCommandOperation.List, answer.SessionId.Value), answer.AnswerChannel,
                current, CancellationToken.None, exactSnapshot: snapshot.Rows.Select(row => row.Summary).ToArray());
            var outcome = await batch.Workflow.ConfirmAsync(answer.AnswerChannel, batch.Review, current, CancellationToken.None);
            commit.Complete(outcome.StoppedBy is null ? HostOperationOutcome.Completed : HostOperationOutcome.Unknown);
            var present = current();
            ClearSelectedMemoryChoice();
            if (!present) { return; }
            Transcript = "Original-user memory management; no model turn.";
            ShowInformation("Memory sequence " + (outcome.StoppedBy is null ? "completed." : "stopped."),
                choice.Readback + "\n" + string.Join("\n", outcome.Items.Select((item, index) =>
                    "Selected item " + (index + 1).ToString(CultureInfo.InvariantCulture) + ": " + item.State + "."))
                + (outcome.StoppedBy is { } stopped ? "\nSequence stopped: " + stopped + "." : ""));
        }
        catch (Exception exception)
        {
            commit.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            throw;
        }
    }

    private static string MemoryRowReadback(MemoryManagementService.SelectedVoiceRow row, int number) =>
        "Row " + number.ToString(CultureInfo.InvariantCulture) + ". Classification " + row.ContentClass
        + ". Review state " + row.Summary.Review + ". Revision " + row.Summary.Revision.ToString(CultureInfo.InvariantCulture) + ".";

    private void ShowSelectedMemoryResult(MemoryCommandResult result, string readback)
    {
        Transcript = "Original-user memory management; no model turn.";
        ShowInformation("Memory command " + result.Outcome + ".",
            readback + "\n" + System.Text.Encoding.UTF8.GetString(MemoryCommandResult.Serialize(result)));
        foreach (var row in result.Memories) { sessionPresentationSources.Add(row.Scope.Identity); }
    }
}
