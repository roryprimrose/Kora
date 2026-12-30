using System.Globalization;

using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private sealed record SelectedWorkSnapshot(SessionSelectedTarget Selection,
        IReadOnlyList<HostTaskObservation> Tasks, Func<bool> IsCurrent);

    private sealed record SelectedQueueSnapshot(SessionSelectedTarget Selection, SessionWorkSnapshot Work,
        IReadOnlyList<SessionQueueEntry> Entries, Func<bool> IsCurrent);

    private sealed record NumberedQueueChoice(SelectedQueueSnapshot Snapshot, int Number,
        SessionCommandOperation Operation, RequestOrigin Origin, Func<bool> IsCurrent, DateTimeOffset ExpiresUtc);

    private sealed record SelectedWorkReview(SessionSelectedTarget Selection, RequestOrigin Origin,
        string Readback, Func<bool> IsCurrent, Guid? RetentionId = null, SessionPermissionPolicy? PermissionPolicy = null);

    private sealed record NumberedTaskCancellation(SelectedWorkSnapshot Snapshot, int Number,
        RequestOrigin Origin, string Readback, Func<bool> IsCurrent, DateTimeOffset ExpiresUtc);

    private sealed record SelectedLifecycleReview(SessionSelectedTarget Selection, SessionCommand Command,
        RequestOrigin Origin, Func<bool> IsCurrent, DateTimeOffset ExpiresUtc);

    private sealed record SelectedHistorySnapshot(SessionSelectedTarget Selection, SessionCommand Command,
        IReadOnlyList<SessionHistoryEvent> Events, long Ceiling, SessionHistoryCursor? Next,
        SessionHistorySearchCursor? SearchNext, Func<bool> IsCurrent);

    private SelectedLifecycleReview? selectedLifecycleReview;
    private SelectedHistorySnapshot? selectedHistorySnapshot;
    private SelectedWorkSnapshot? selectedWorkSnapshot;
    private SelectedWorkReview? selectedPermissionReview;
    private SelectedWorkReview? selectedRetentionReview;
    private NumberedTaskCancellation? numberedTaskCancellation;
    private SelectedQueueSnapshot? selectedQueueSnapshot;
    private NumberedQueueChoice? numberedQueueChoice;
    private long selectedWorkRevision;
    private bool selectedWorkBusy;

    private void RetireSelectedSessionWork()
    {
        Interlocked.Increment(ref selectedWorkRevision);
        selectedWorkSnapshot = null;
        selectedPermissionReview = null;
        selectedRetentionReview = null;
        numberedTaskCancellation = null;
        selectedLifecycleReview = null;
        selectedHistorySnapshot = null;
        selectedQueueSnapshot = null;
        numberedQueueChoice = null;
    }

    private Func<bool> CaptureSelectedWorkAdmission(RequestOrigin origin, bool activationPrefixed)
    {
        var service = sessionCommands;
        var permission = sessionPermissionCommands;
        var requests = sessionRequests;
        var retention = sessionRetentionCommands;
        var attachments = attachmentCommands;
        var revision = Volatile.Read(ref selectedWorkRevision);
        var privacy = privacyObservation.Current.TopologyRevision;
        var recovery = Volatile.Read(ref voiceRecoveryRevision);
        var call = CallPolicyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        return () => !disposed && service is not null && ReferenceEquals(service, sessionCommands)
            && ReferenceEquals(permission, sessionPermissionCommands) && ReferenceEquals(requests, sessionRequests)
            && ReferenceEquals(retention, sessionRetentionCommands) && revision == Volatile.Read(ref selectedWorkRevision)
            && ReferenceEquals(attachments, attachmentCommands)
            && IsHostInputEligible && CanRevealPrivatePresentation && !IsResponseInteractionPending
            && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && activeCustomizationVoice is null
            && privacyObservation.Current.TopologyRevision == privacy && Volatile.Read(ref voiceRecoveryRevision) == recovery
            && CallPolicyRevision == call && assistantNameConfiguration.Get().Revision == name
            && auditImpactOwnerRevision() == owner
            && (origin == RequestOrigin.LocalUi || origin == RequestOrigin.ActivatedVoice
                && activationPrefixed && IsVoiceEnabled && HasVoiceConsent && CallObservation.AllowActivation
                && voiceOwnershipEligible() && IsPrivateSpeechPresentationEligible && IsSpeechOutputAvailable
                && EffectiveResponseMode != Kora.Core.Voice.ResponseOutputMode.VisualOnly && !IsCallVisualOverrideActive
                && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls));
    }

    private async Task ExecuteSelectedSessionWorkAsync(SessionCommand command, SecurityAuditInitiator initiator,
        Func<bool>? originalInput, bool activationPrefixed)
    {
        if (selectedWorkBusy)
        {
            RetireSelectedSessionWork();
            ShowFailure("Conversation command not confirmed.",
                "Wait for the current conversation readback to finish, then inspect the selected conversation again.");
            return;
        }
        selectedWorkBusy = true;
        try
        {
            var origin = OriginalOrigin(initiator);
            var admitted = CaptureSelectedWorkAdmission(origin, activationPrefixed);
            if (initiator is not (SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
                || originalInput?.Invoke() != true || !admitted())
            { throw new InvalidOperationException("The selected command requires current private original-user input."); }
            if (command.Operation == SessionCommandOperation.QueueList || command.QueueNumber is not null
                || command.QueueChoiceDecision is not null)
            {
                await ExecuteSelectedQueueAsync(command, origin, admitted);
                return;
            }
            numberedQueueChoice = null;
            if (command.LifecycleDecision is not null || command.HistoryNumber is not null
                || command.Operation is SessionCommandOperation.Status or SessionCommandOperation.Done
                    or SessionCommandOperation.Resume or SessionCommandOperation.Rename
                    or SessionCommandOperation.History or SessionCommandOperation.HistoryGet or SessionCommandOperation.HistorySearch)
            {
                await ExecuteSelectedLifecycleAsync(command, origin, initiator, admitted);
                return;
            }
            selectedLifecycleReview = null;
            if (command.TaskCancellationDecision is { } confirm)
            {
                var pending = numberedTaskCancellation;
                numberedTaskCancellation = null;
                if (!confirm)
                {
                    ShowInformation("Task cancellation discarded.", "No waiting task was cancelled by this choice.");
                    return;
                }
                if (pending is null || pending.Origin != origin || !pending.IsCurrent()
                    || DateTimeOffset.UtcNow >= pending.ExpiresUtc)
                { throw new InvalidOperationException("No unchanged numbered task cancellation is awaiting confirmation."); }
                await CommitNumberedTaskCancellationAsync(pending, initiator,
                    () => admitted() && pending.IsCurrent() && DateTimeOffset.UtcNow < pending.ExpiresUtc);
                return;
            }
            numberedTaskCancellation = null;
            if (command.TaskNumber is { } number)
            {
                await ExecuteNumberedTaskAsync(command, number, origin, initiator, admitted);
                return;
            }

            await ExecuteSelectedWorkOperationAsync(command, origin, initiator, admitted, activationPrefixed);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            RetireSelectedSessionWork();
            ApplicationLog.Error(logger, exception, "Running a selected conversation command");
            if (disposed || !IsHostInputEligible) { return; }
            var recovery = command.Operation switch
            {
                SessionCommandOperation.QueueList or SessionCommandOperation.QueueStatus
                    or SessionCommandOperation.QueueRemove or SessionCommandOperation.QueueCancel =>
                    "Use queue list selected to check the current entries and numbers.",
                SessionCommandOperation.TaskInspect or SessionCommandOperation.TaskStatus or SessionCommandOperation.TaskCancel =>
                    "Use session inspect selected to check the current tasks and numbers.",
                SessionCommandOperation.History or SessionCommandOperation.HistoryGet or SessionCommandOperation.HistorySearch =>
                    "Use session history selected or start the search again to get a fresh page.",
                _ => "Check the current details before making another request.",
            };
            ShowFailure("Conversation command not confirmed.",
                $"{AssistantName} couldn't confirm the result. Choose one conversation in Sessions. {recovery}"
                + " For voice, restore private speech and any required spoken-approval permission during calls."
                + " A change may already have been saved. Nothing will be retried automatically.");
        }
        finally { selectedWorkBusy = false; }
    }

    private async Task ExecuteSelectedLifecycleAsync(SessionCommand command, RequestOrigin origin,
                SecurityAuditInitiator initiator, Func<bool> admitted)
    {
        if (command.LifecycleDecision is { } confirm)
        {
            var pending = selectedLifecycleReview;
            selectedLifecycleReview = null;
            if (!confirm)
            {
                ShowInformation("Conversation lifecycle review discarded.", "No lifecycle change was confirmed by this choice.");
                return;
            }
            if (pending is null || pending.Origin != origin)
            { throw new InvalidOperationException("Review this conversation's lifecycle first."); }
            await CommitSelectedLifecycleAsync(pending, initiator, admitted);
            return;
        }
        selectedLifecycleReview = null;
        if (command.HistoryNumber is { } number)
        {
            var snapshot = selectedHistorySnapshot
                ?? throw new InvalidOperationException("Read selected conversation history before choosing a number.");
            bool CurrentSnapshot() => admitted() && snapshot.IsCurrent() && ReferenceEquals(snapshot, selectedHistorySnapshot);
            await RequireSelectedHistorySnapshotAsync(snapshot, CurrentSnapshot);
            if (number < 1 || number > snapshot.Events.Count)
            { throw new InvalidOperationException("Choose a number from the current history page."); }
            var expected = snapshot.Events[number - 1];
            var actual = await sessionCommands!.ReadHistoryEventAsync(snapshot.Selection.Target.Authority.SessionId,
                expected.Id, CancellationToken.None);
            if (!SessionCommandResult.Serialize(new("observed", SessionHistoryPage.Scope) { HistoryEvent = actual }).AsSpan()
                .SequenceEqual(SessionCommandResult.Serialize(new("observed", SessionHistoryPage.Scope) { HistoryEvent = expected })))
            { throw new InvalidOperationException("The retained history event changed."); }
            if (origin == RequestOrigin.ActivatedVoice)
            {
                await SpeakExactQuestionAsync(snapshot.Selection.Readback + " Show the numbered history event privately. Its contents will not be spoken.",
                CurrentSnapshot, CancellationToken.None);
            }
            await RequireSelectedHistorySnapshotAsync(snapshot, CurrentSnapshot);
            PresentSelectedHistory(snapshot, new("observed", SessionHistoryPage.Scope) { HistoryEvent = actual });
            return;
        }
        var selection = CaptureSessionSelectedTarget(admitted);
        bool Current() => admitted() && selection.IsCurrent();
        await RequireSelectedWorkTargetAsync(selection, Current);
        var target = selection.Target;
        var exact = command with
        {
            UseSelectedTarget = false,
            SessionId = target.Authority.SessionId.Value,
            Generation = target.Authority.Generation.Value,
            MetadataRevision = target.Metadata?.Revision.Value ?? 0,
        };
        if (command.Operation is SessionCommandOperation.History or SessionCommandOperation.HistorySearch)
        {
            await ReadSelectedHistoryAsync(selection, exact, origin, Current);
            return;
        }
        var lifecycleState = target.Authority.IsActive ? "Active" : "Done";
        var readback = selection.Readback + " Current state: " + lifecycleState + ".";
        if (command.Operation == SessionCommandOperation.Status)
        {
            if (origin == RequestOrigin.ActivatedVoice)
            { await SpeakExactQuestionAsync(readback + " Observe conversation status. Nothing changes.", Current, CancellationToken.None); }
            await RequireSelectedWorkTargetAsync(selection, Current);
            await ExecuteSessionCommandAsync(exact, initiator, Current, scopeActivationPrefixed: true,
                selectedResult: static _ => { });
            return;
        }
        readback += command.Operation == SessionCommandOperation.Rename
            ? " Rename this conversation to " + command.Name!.Value + ". Only the label changes; generation and approvals are unchanged."
            : (command.Operation == SessionCommandOperation.Done
                ? " Mark this conversation Done. Close questions and prompts for finished work without answering them."
                : " Resume this conversation as Active.")
                + " Invalidate scoped grants and memory bindings. No tasks or approvals are replayed."
                + " Live or uncertain work still blocks the change.";
        readback += " Separately say confirm session lifecycle or cancel session lifecycle within two minutes.";
        var review = new SelectedLifecycleReview(selection, exact, origin, Current, DateTimeOffset.UtcNow.AddMinutes(2));
        selectedLifecycleReview = review;
        bool ReviewCurrent() => Current() && DateTimeOffset.UtcNow < review.ExpiresUtc;
        bool? reply = null;
        if (origin == RequestOrigin.ActivatedVoice)
        {
            reply = await SpeakExactQuestionAsync(readback, ReviewCurrent,
                new("confirm session lifecycle", "cancel session lifecycle"), CancellationToken.None);
        }
        await RequireSelectedWorkTargetAsync(selection, ReviewCurrent);
        if (reply == false || origin == RequestOrigin.ActivatedVoice && AreConversationalRepliesEnabled && reply is null)
        {
            selectedLifecycleReview = null;
            ShowInformation("Conversation lifecycle not confirmed.", "No lifecycle change was confirmed by this choice.");
            return;
        }
        if (reply == true)
        {
            selectedLifecycleReview = null;
            await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
                () => CommitSelectedLifecycleAsync(review, SecurityAuditInitiator.VoiceCommand, admitted));
            return;
        }
        ShowInformation("Review conversation lifecycle.", readback);
    }

    private async Task CommitSelectedLifecycleAsync(SelectedLifecycleReview review,
        SecurityAuditInitiator initiator, Func<bool> admitted)
    {
        bool Current() => admitted() && review.IsCurrent() && DateTimeOffset.UtcNow < review.ExpiresUtc;
        await RequireSelectedWorkTargetAsync(review.Selection, Current);
        await ExecuteSessionCommandAsync(review.Command, initiator, Current, scopeActivationPrefixed: true,
            selectedResult: static _ => { });
        selectedHistorySnapshot = null;
    }

    private async Task RequireSelectedHistorySnapshotAsync(SelectedHistorySnapshot snapshot, Func<bool> current)
    {
        await RequireSelectedWorkTargetAsync(snapshot.Selection, current);
        var head = await sessionCommands!.ReadHistoryAsync(snapshot.Selection.Target.Authority.SessionId,
            null, 1, CancellationToken.None);
        if (head.Generation != snapshot.Selection.Target.Authority.Generation || head.Snapshot != snapshot.Ceiling
            || !current())
        { throw new InvalidOperationException("The history snapshot changed. Read selected history again."); }
    }

    private async Task ReadSelectedHistoryAsync(SessionSelectedTarget selection, SessionCommand command,
        RequestOrigin origin, Func<bool> current)
    {
        if (command.NextSelectedPage)
        {
            var previous = selectedHistorySnapshot
                ?? throw new InvalidOperationException("Read a selected history page before requesting next.");
            if (previous.Selection.Target != selection.Target || previous.Command.Operation != command.Operation
                || !string.Equals(previous.Command.HistoryQuery, command.HistoryQuery, StringComparison.Ordinal))
            { throw new InvalidOperationException("The continuation belongs to another selected history query."); }
            await RequireSelectedHistorySnapshotAsync(previous, () => current() && previous.IsCurrent());
            if (command.Operation == SessionCommandOperation.History ? previous.Next is null : previous.SearchNext is null)
            { throw new InvalidOperationException("There is no next page in this snapshot."); }
            command = command with { HistoryCursor = previous.Next, HistorySearchCursor = previous.SearchNext };
        }
        selectedHistorySnapshot = null;
        if (origin == RequestOrigin.ActivatedVoice)
        {
            await SpeakExactQuestionAsync(selection.Readback + " Show conversation history privately. History and search contents will not be spoken.",
            current, CancellationToken.None);
        }
        await RequireSelectedWorkTargetAsync(selection, current);
        var result = await sessionCommands!.ExecuteCommandAsync(command, origin, current, CancellationToken.None);
        await RequireSelectedWorkTargetAsync(selection, current);
        var search = result.HistorySearch;
        var snapshot = result.History is { } history
            ? new SelectedHistorySnapshot(selection, command, history.Records, history.Snapshot, history.Next, null, current)
            : new SelectedHistorySnapshot(selection, command, search!.Records, search.Snapshot, null, search.Next, current);
        await RequireSelectedHistorySnapshotAsync(snapshot, current);
        selectedHistorySnapshot = snapshot;
        PresentSelectedHistory(snapshot, result);
    }

    private void PresentSelectedHistory(SelectedHistorySnapshot snapshot, SessionCommandResult result)
    {
        Transcript = "Conversation history is shown only in the private response.";
        PresentResponse(AssistantState.Information, "Selected conversation history.", snapshot.Selection.Readback
            + "\n" + SessionCommandText.History(result, numbered: true),
            refreshOutput: false, sourceAssigned: () => forceVisualResponse = true);
        sessionPresentationSources.Add(snapshot.Selection.Target.Authority.SessionId.Value);
    }

    private async Task ExecuteSelectedWorkOperationAsync(SessionCommand command, RequestOrigin origin,
        SecurityAuditInitiator initiator, Func<bool> admitted, bool activationPrefixed)
    {
        var selection = CaptureSessionSelectedTarget(admitted);
        bool Current() => admitted() && selection.IsCurrent();
        var target = selection.Target;
        var exact = command with
        {
            UseSelectedTarget = false,
            SessionId = target.Authority.SessionId.Value,
            Generation = target.Authority.Generation.Value,
            MetadataRevision = target.Metadata?.Revision.Value ?? 0,
        };
        var text = selection.Readback + (command.Operation switch
        {
            SessionCommandOperation.ConversationDispatchPause => " Pause future requests in this conversation. Already running work continues.",
            SessionCommandOperation.ConversationDispatchResume => " Resume future requests in this conversation. Other safety holds and permissions still apply.",
            SessionCommandOperation.ConversationDispatchStatus => " Check whether future requests in this conversation are paused. Nothing changes.",
            SessionCommandOperation.AttachmentInspect => " Open the retained historical attachment in the private viewer. Its contents will not be spoken. No original file is read or changed.",
            SessionCommandOperation.RequestReview => " Review a new request with this task's response output set to "
                + command.RequestTaskResponseMode + ". The full message is shown privately. Confirm the request separately; nothing is sent now.",
            SessionCommandOperation.RetentionReview => command.KeepRetention
                ? " Review keeping this conversation from automatic archiving and deletion. Confirm separately."
                : " Review ordinary retention. Already-due archiving or deletion may occur soon. Confirm separately.",
            _ => "",
        });
        SessionPermissionPolicy? permissionPolicy = null;
        if (command.IsPermissionCommand)
        {
            if (command.Operation is SessionCommandOperation.PermissionConfirm or SessionCommandOperation.PermissionCancel)
            {
                var review = selectedPermissionReview;
                selectedPermissionReview = null;
                if (review is null || review.Origin != origin || !review.IsCurrent()
                    || review.Selection.Target != target)
                { throw new InvalidOperationException("Review this selected conversation's permission level first."); }
                var current = admitted;
                admitted = () => current() && review.IsCurrent();
                text = review.Readback;
                permissionPolicy = review.PermissionPolicy;
            }
            else
            {
                selectedPermissionReview = null;
                var policy = await sessionCommands!.ReadSessionPermissionAsync(target.Authority.SessionId, CancellationToken.None);
                policy.Validate(target.Authority);
                permissionPolicy = policy;
                text += " Permission level: " + policy.DisplayName + ".";
                if (command.PermissionLevel is { } desired)
                {
                    text += " Change to " + (policy with { Level = desired }).DisplayName + ". "
                        + (desired == SessionPermissionLevel.ApproveAll ? SessionPermissionPolicy.ApproveAllWarning
                            : desired == SessionPermissionLevel.ModelReview
                                ? "An unavailable or uncertain independent reviewer requires your approval."
                                : "Otherwise-ungranted actions require your approval.")
                        + " No grants, execution or provider permissions are created.";
                }
            }
        }
        if (command.Operation is SessionCommandOperation.RetentionConfirm or SessionCommandOperation.RetentionCancel)
        {
            var review = selectedRetentionReview;
            selectedRetentionReview = null;
            if (review is null || review.Origin != origin || !review.IsCurrent() || review.Selection.Target != target)
            { throw new InvalidOperationException("Review this selected conversation's retention first."); }
            var current = admitted;
            admitted = () => current() && review.IsCurrent();
            exact = exact with { RetentionReviewId = review.RetentionId };
        }
        if (origin == RequestOrigin.ActivatedVoice)
        { await SpeakExactQuestionAsync(text, Current, CancellationToken.None); }
        await RequireSelectedWorkTargetAsync(selection, Current);
        SessionCommandResult? result = null;
        await ExecuteSessionCommandAsync(exact, initiator, Current, activationPrefixed,
            assistantNameConfiguration.Get().Revision, permissionReviewSource: Current,
            selectedResult: observed => result = observed, selectedPermissionPolicy: permissionPolicy);
        if (result is null || !Current()) { return; }
        if (command.Operation == SessionCommandOperation.PermissionReview && result.Outcome is "review")
        { selectedPermissionReview = new(selection, origin, text, Current, PermissionPolicy: permissionPolicy); }
        if (command.Operation == SessionCommandOperation.RetentionReview && result.RetentionReview is { } retention)
        { selectedRetentionReview = new(selection, origin, text, Current, retention.Id); }
        if (command.Operation == SessionCommandOperation.Inspect)
        { await CaptureNumberedTasksAsync(selection, origin, Current, exact, result); }
    }
    private async Task RequireSelectedWorkTargetAsync(SessionSelectedTarget selection, Func<bool> current)
    {
        if (!current()) { throw new OperationCanceledException("Selected conversation admission changed."); }
        var actual = await sessionCommands!.ReadExactMetadataAsync(selection.Target.Authority.SessionId, CancellationToken.None);
        if (actual != selection.Target || !current())
        { throw new InvalidOperationException("The selected conversation or metadata changed. Inspect it again."); }
    }

    private async Task ExecuteSelectedQueueAsync(SessionCommand command, RequestOrigin origin, Func<bool> admitted)
    {
        if (command.QueueChoiceDecision is { } confirm)
        {
            var pending = numberedQueueChoice;
            numberedQueueChoice = null;
            if (!confirm)
            {
                ShowInformation("Queue choice discarded.", "No pending queue entry was changed by this choice.");
                return;
            }
            if (pending is null || pending.Origin != origin)
            { throw new InvalidOperationException("Review a numbered queue choice first."); }
            await CommitNumberedQueueChoiceAsync(pending, admitted);
            return;
        }
        numberedQueueChoice = null;
        if (command.QueueNumber is { } number)
        {
            var snapshot = selectedQueueSnapshot
                ?? throw new InvalidOperationException("List the selected conversation's pending queue before choosing a number.");
            bool Current() => admitted() && snapshot.IsCurrent() && ReferenceEquals(snapshot, selectedQueueSnapshot);
            var entry = await ResolveNumberedQueueAsync(snapshot, number, Current);
            var text = snapshot.Selection.Readback + " Queue item " + number.ToString(CultureInfo.InvariantCulture)
                + ". State: " + entry.State + ".";
            if (command.Operation == SessionCommandOperation.QueueStatus)
            {
                if (origin == RequestOrigin.ActivatedVoice)
                { await SpeakExactQuestionAsync(text + " Show its status privately. Queue contents will not be spoken.", Current, CancellationToken.None); }
                await ResolveNumberedQueueAsync(snapshot, number, Current);
                var result = await sessionCommands!.ExecuteCommandAsync(ExactQueueCommand(snapshot, entry, command.Operation),
                    origin, Current, CancellationToken.None);
                await ResolveNumberedQueueAsync(snapshot, number, Current);
                PresentSelectedQueue(snapshot, result, number);
                return;
            }
            text += command.Operation == SessionCommandOperation.QueueCancel
                ? " Cancel only this pending entry, retaining its cancellation history."
                : " Remove only this pending entry from the queue, retaining its history.";
            text += " No running work is terminated. Dependents are not cancelled; an unsatisfied prerequisite still blocks them."
                + " No dispatch, deadline renewal or history deletion."
                + " Separately say confirm queue choice or cancel queue choice within two minutes.";
            var review = new NumberedQueueChoice(snapshot, number, command.Operation, origin, Current, DateTimeOffset.UtcNow.AddMinutes(2));
            numberedQueueChoice = review;
            bool ReviewCurrent() => Current() && DateTimeOffset.UtcNow < review.ExpiresUtc;
            bool? reply = null;
            if (origin == RequestOrigin.ActivatedVoice)
            {
                reply = await SpeakExactQuestionAsync(text, ReviewCurrent,
                    new("confirm queue choice", "cancel queue choice"), CancellationToken.None);
            }
            await ResolveNumberedQueueAsync(snapshot, number, ReviewCurrent);
            if (reply == false || origin == RequestOrigin.ActivatedVoice && AreConversationalRepliesEnabled && reply is null)
            {
                numberedQueueChoice = null;
                ShowInformation("Queue choice not confirmed.", "No pending queue entry was changed by this choice.");
                return;
            }
            if (reply == true)
            {
                numberedQueueChoice = null;
                await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
                    () => CommitNumberedQueueChoiceAsync(review, admitted));
                return;
            }
            ShowInformation("Review queue choice.", text);
            return;
        }
        selectedQueueSnapshot = null;
        var selection = CaptureSessionSelectedTarget(admitted);
        bool SelectedCurrent() => admitted() && selection.IsCurrent();
        await RequireSelectedWorkTargetAsync(selection, SelectedCurrent);
        if (origin == RequestOrigin.ActivatedVoice)
        {
            await SpeakExactQuestionAsync(selection.Readback
                + " Show a numbered pending-queue snapshot privately. Queue contents and request text will not be spoken.",
                SelectedCurrent, CancellationToken.None);
        }
        await RequireSelectedWorkTargetAsync(selection, SelectedCurrent);
        var listed = await sessionCommands!.ExecuteCommandAsync(
            new(SessionCommandOperation.QueueList, selection.Target.Authority.SessionId.Value),
            origin, SelectedCurrent, CancellationToken.None);
        var work = listed.Work!;
        if (work.Session != selection.Target)
        { throw new InvalidOperationException("The selected conversation changed during queue observation."); }
        var observed = new SelectedQueueSnapshot(selection, work, PendingQueueEntries(work.Queue), SelectedCurrent);
        await RequireSelectedQueueSnapshotAsync(observed, SelectedCurrent);
        selectedQueueSnapshot = observed;
        PresentSelectedQueue(observed, listed);
    }

    private static SessionQueueEntry[] PendingQueueEntries(SessionQueueSnapshot queue) =>
        queue.Entries.Where(entry => entry.State is SessionQueueState.Pending or SessionQueueState.Expired).ToArray();

    private async Task RequireSelectedQueueSnapshotAsync(SelectedQueueSnapshot snapshot, Func<bool> current)
    {
        await RequireSelectedWorkTargetAsync(snapshot.Selection, current);
        var actual = await sessionCommands!.ReadWorkAsync(snapshot.Selection.Target.Authority.SessionId, CancellationToken.None);
        if (!current() || actual.Session != snapshot.Work.Session || actual.AuthorityRevision != snapshot.Work.AuthorityRevision
            || actual.Queue.Generation != snapshot.Work.Queue.Generation || actual.Queue.Revision != snapshot.Work.Queue.Revision
            || actual.Queue.DispatchControl != snapshot.Work.Queue.DispatchControl
            || !PendingQueueEntries(actual.Queue).SequenceEqual(snapshot.Entries))
        { throw new InvalidOperationException("The pending queue or private control changed. List the selected queue again."); }
    }

    private async Task<SessionQueueEntry> ResolveNumberedQueueAsync(SelectedQueueSnapshot snapshot, int number, Func<bool> current)
    {
        if (!ReferenceEquals(snapshot, selectedQueueSnapshot) || !snapshot.IsCurrent()
            || number < 1 || number > snapshot.Entries.Count)
        { throw new InvalidOperationException("Choose a number from the unchanged selected queue snapshot."); }
        await RequireSelectedQueueSnapshotAsync(snapshot, current);
        return snapshot.Entries[number - 1];
    }

    private async Task<(SessionQueueCancellationReviewCommand Command, Func<bool> IsCurrent)> ResolveSelectedQueueCancellationAsync(
        SessionQueueCancellationReviewCommand command, RequestOrigin origin, Func<bool> input, Func<bool> retained)
    {
        var snapshot = selectedQueueSnapshot
            ?? throw new InvalidOperationException("List the selected conversation's pending queue before choosing numbers.");
        bool Current() => retained() && snapshot.IsCurrent() && ReferenceEquals(snapshot, selectedQueueSnapshot);
        var ids = new List<Guid>();
        foreach (var number in command.SelectedNumbers)
        {
            var entry = await ResolveNumberedQueueAsync(snapshot, number, () => input() && Current());
            ids.Add(entry.Request.TaskId.Value);
        }
        if (origin == RequestOrigin.ActivatedVoice)
        {
            await SpeakExactQuestionAsync(snapshot.Selection.Readback + " Prepare a cancellation review for "
                + ids.Count.ToString(CultureInfo.InvariantCulture) + " waiting messages. Message text will not be spoken.",
                () => input() && Current(), CancellationToken.None);
        }
        await RequireSelectedQueueSnapshotAsync(snapshot, () => input() && Current());
        return (command with
        {
            SessionId = snapshot.Work.Session.Authority.SessionId.Value, TaskIds = [.. ids], SelectedNumbers = [],
        }, Current);
    }

    private static SessionCommand ExactQueueCommand(SelectedQueueSnapshot snapshot, SessionQueueEntry entry,
        SessionCommandOperation operation) => new(operation, snapshot.Work.Queue.SessionId.Value, snapshot.Work.Queue.Generation.Value)
        { QueueRevision = snapshot.Work.Queue.Revision, TaskId = entry.Request.TaskId.Value, TaskRevision = entry.Revision.Value };

    private async Task CommitNumberedQueueChoiceAsync(NumberedQueueChoice review, Func<bool> admitted)
    {
        bool Current() => admitted() && review.IsCurrent() && DateTimeOffset.UtcNow < review.ExpiresUtc;
        var entry = await ResolveNumberedQueueAsync(review.Snapshot, review.Number, Current);
        var command = ExactQueueCommand(review.Snapshot, entry, review.Operation);
        var result = await sessionCommands!.ExecuteCommandAsync(command, review.Origin, Current, CancellationToken.None);
        selectedQueueSnapshot = null;
        Transcript = "The queue choice result is shown only in the private response.";
        PresentResponse(AssistantState.Information, "Queue choice " + result.Outcome + ".", SessionQueueText.Format(command, result),
            refreshOutput: false, sourceAssigned: () => forceVisualResponse = true);
        sessionPresentationSources.Add(review.Snapshot.Work.Queue.SessionId.Value);
    }

    private void PresentSelectedQueue(SelectedQueueSnapshot snapshot, SessionCommandResult result, int? number = null)
    {
        Transcript = "The selected pending queue is shown only in the private response.";
        PresentResponse(AssistantState.Information, "Selected conversation queue.", snapshot.Selection.Readback
            + "\n" + SessionQueueText.Selected(result, snapshot.Entries, number),
            refreshOutput: false, sourceAssigned: () => forceVisualResponse = true);
        sessionPresentationSources.Add(snapshot.Work.Queue.SessionId.Value);
    }

    private async Task CaptureNumberedTasksAsync(SessionSelectedTarget selection, RequestOrigin origin,
        Func<bool> current, SessionCommand command, SessionCommandResult result)
    {
        selectedWorkSnapshot = null;
        var page = await sessionCommands!.ReadTasksAsync(selection.Target.Authority.SessionId, null,
            SessionCommand.DefaultPageSize, CancellationToken.None);
        var rows = new List<HostTaskObservation>();
        foreach (var task in page.Records)
        {
            var observed = await sessionCommands.ExecuteCommandAsync(
                new(SessionCommandOperation.TaskStatus, selection.Target.Authority.SessionId.Value) { TaskId = task.Request.TaskId.Value },
                origin, current, CancellationToken.None);
            var row = observed.TaskDetails.SingleOrDefault();
            if (row is null || row.Task != task || !current())
            { throw new InvalidOperationException("The inspected task page changed. Inspect the selected conversation again."); }
            rows.Add(row);
        }
        await RequireSelectedWorkTargetAsync(selection, current);
        selectedWorkSnapshot = new(selection, rows, current);
        var text = selection.Readback + (rows.Count == 0 ? " No tasks in this page."
            : "\n" + string.Join("\n", rows.Select((row, index) => NumberedTaskReadback(row, index + 1))))
            + (page.Next is null ? "" : "\nThis is the first page, not the complete task history.")
            + "\nUse task status <number>, task inspect <number> or task cancel <number> from this unchanged inspection.";
        if (origin == RequestOrigin.ActivatedVoice)
        { await SpeakExactQuestionAsync(text, current, CancellationToken.None); }
        await RequireSelectedWorkTargetAsync(selection, current);
        Transcript = "Selected conversation inspected. Task contents are shown only in the private response.";
        var description = selection.Readback + (rows.Count == 0 ? " No tasks in this page."
            : "\n" + string.Join("\n", rows.Select((row, index) => NumberedTaskLabel(row, index + 1) + SessionCommandText.State(row.Task.State) + "."
                + $" ID: {row.Task.Request.TaskId.Value:D} | revision {row.Task.Revision.Value} | request {row.Task.Request.RequestId.Value:D} | {row.Task.Request.Origin}"))
                + "\nUse a listed number, for example task status 1, task inspect 1 or task cancel 1.");
        if (page.Next is { } next)
        { description += $"\nThis is the first page, not the complete task history. Next page: session inspect {selection.Target.Authority.SessionId.Value:D} tasks after {next:D}"; }
        if (command.PageKind is "questions") { description = SessionCommandText.Format(command, result) + "\n" + description; }
        ShowInformation("Selected conversation inspected.", description);
        sessionPresentationSources.Add(selection.Target.Authority.SessionId.Value);
    }

    private async Task<(SessionCommand Command, HostTaskObservation Row)> ResolveNumberedTaskAsync(
        SelectedWorkSnapshot snapshot, int number, RequestOrigin origin, Func<bool> current)
    {
        if (!ReferenceEquals(snapshot, selectedWorkSnapshot) || !snapshot.IsCurrent() || !current()
            || number < 1 || number > snapshot.Tasks.Count)
        { throw new InvalidOperationException("The task number has no current selected-conversation inspection."); }
        await RequireSelectedWorkTargetAsync(snapshot.Selection, current);
        var expected = snapshot.Tasks[number - 1];
        var exact = new SessionCommand(SessionCommandOperation.TaskStatus, snapshot.Selection.Target.Authority.SessionId.Value)
        { TaskId = expected.Task.Request.TaskId.Value };
        var result = await sessionCommands!.ExecuteCommandAsync(exact, origin, current, CancellationToken.None);
        if (result.TaskDetails.SingleOrDefault() is not { } actual || actual != expected || !current())
        { throw new InvalidOperationException("The inspected task, state or pending question changed."); }
        return (exact, actual);
    }

    private async Task ExecuteNumberedTaskAsync(SessionCommand command, int number, RequestOrigin origin,
        SecurityAuditInitiator initiator, Func<bool> admitted)
    {
        var snapshot = selectedWorkSnapshot
            ?? throw new InvalidOperationException("Inspect the selected conversation before choosing a task number.");
        bool Current() => admitted() && snapshot.IsCurrent() && ReferenceEquals(snapshot, selectedWorkSnapshot);
        var resolved = await ResolveNumberedTaskAsync(snapshot, number, origin, Current);
        var text = snapshot.Selection.Readback + " " + NumberedTaskReadback(resolved.Row, number);
        if (command.Operation != SessionCommandOperation.TaskCancel)
        {
            if (origin == RequestOrigin.ActivatedVoice)
            { await SpeakExactQuestionAsync(text, Current, CancellationToken.None); }
            await ResolveNumberedTaskAsync(snapshot, number, origin, Current);
            await ExecuteSessionCommandAsync(resolved.Command with { Operation = command.Operation }, initiator,
                Current, scopeActivationPrefixed: true, originalScopeNameRevision: assistantNameConfiguration.Get().Revision);
            return;
        }
        RequireCancellableNumberedTask(resolved.Row);
        var pending = new NumberedTaskCancellation(snapshot, number, origin,
            text + " Cancelling stops this waiting task and its pending question. No running work is terminated."
                + " Separately say confirm task cancel or cancel task cancel within two minutes.",
            Current, DateTimeOffset.UtcNow.AddMinutes(2));
        numberedTaskCancellation = pending;
        bool PendingCurrent() => Current() && DateTimeOffset.UtcNow < pending.ExpiresUtc;
        bool? reply = null;
        if (origin == RequestOrigin.ActivatedVoice)
        {
            reply = await SpeakExactQuestionAsync(pending.Readback, PendingCurrent,
                new("confirm task cancel", "cancel task cancel"), CancellationToken.None);
        }
        await RequireSelectedWorkTargetAsync(snapshot.Selection, PendingCurrent);
        if (reply == false || origin == RequestOrigin.ActivatedVoice && AreConversationalRepliesEnabled && reply is null)
        {
            numberedTaskCancellation = null;
            ShowInformation("Task cancellation not confirmed.", "No waiting task was cancelled by this choice.");
            return;
        }
        if (reply == true)
        {
            numberedTaskCancellation = null;
            await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
                () => CommitNumberedTaskCancellationAsync(pending, SecurityAuditInitiator.VoiceCommand, PendingCurrent));
            return;
        }
        ShowInformation("Review task cancellation.", pending.Readback);
    }

    private async Task CommitNumberedTaskCancellationAsync(NumberedTaskCancellation pending,
        SecurityAuditInitiator initiator, Func<bool> current)
    {
        var resolved = await ResolveNumberedTaskAsync(pending.Snapshot, pending.Number, pending.Origin, current);
        RequireCancellableNumberedTask(resolved.Row);
        var row = resolved.Row;
        var exact = resolved.Command with
        {
            Operation = SessionCommandOperation.TaskCancel,
            TaskRevision = row.Task.Revision.Value,
            Generation = row.Generation.Value,
            QuestionId = row.Question!.Key.QuestionId.Value,
            QuestionRevision = row.Question.Key.Revision.Value,
        };
        await ExecuteSessionCommandAsync(exact, initiator, current, scopeActivationPrefixed: true,
            originalScopeNameRevision: assistantNameConfiguration.Get().Revision);
        selectedWorkSnapshot = null;
    }

    private static void RequireCancellableNumberedTask(HostTaskObservation row)
    {
        if (row.Task.State != HostTaskState.IntentRecorded || !row.CurrentSource || !string.Equals(row.Source, LocalVersionWait.Source, StringComparison.Ordinal)
            || row.Question is not { Status: QuestionStatus.Pending } question
            || !LocalVersionWait.Matches(question) || question.ExpiresAt <= DateTimeOffset.UtcNow)
        { throw new InvalidOperationException("This task has no current admitted waiting-task cancellation question."); }
    }

    private static string NumberedTaskReadback(HostTaskObservation row, int number) =>
        NumberedTaskLabel(row, number) + SessionCommandText.State(row.Task.State) + ".";

    private static string NumberedTaskLabel(HostTaskObservation row, int number) =>
        "Task " + number.ToString(CultureInfo.InvariantCulture) + ". "
        + (string.Equals(row.Source, LocalVersionWait.Source, StringComparison.Ordinal) ? "Local version check. " : "Recorded task. ");
}