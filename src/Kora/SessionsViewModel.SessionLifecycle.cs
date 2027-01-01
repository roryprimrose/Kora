using Avalonia.Threading;

using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Interaction.ConversationNotices;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionDispositionPreview? sidebarDeletePreview;
    private SessionWorkspaceEntry? rowDeleteTarget;
    private bool preparingRowDelete;
    private bool confirmingRowDelete;
    private bool openingReplacement;
    // The row icon and Delete session menus ask only the short question; command reviews keep their details.
    private bool ordinaryDeleteReview;
    internal long SessionLifecycleInputRevision => Interlocked.Read(ref composerBufferRevision);

    internal Func<bool> CaptureDeleteReviewEligibility()
    {
        var deletion = dispositionPreview;
        return () => deletion is not null && ReferenceEquals(dispositionPreview, deletion);
    }

    public bool IsDoneConversation => selected is { Authority.IsActive: false };
    public bool HasSessionDeleteReview => sidebarDeletePreview is not null && CanConfirmDisposition;
    public bool HasRowDeleteReview => rowDeleteTarget is not null && HasSessionDeleteReview;
    public bool HasRowDeleteProgress => confirmingRowDelete && CanPresentDetails;
    public bool ShowRowDeleteOverlay => HasRowDeleteReview || HasRowDeleteProgress;
    public string RowDeleteProgressText => openingReplacement ? "Updating the session list…" : "Deleting session…";
    public bool HasInlineDeleteReview => rowDeleteTarget is null && HasSessionDeleteReview;
    public string SessionDeletePrompt => CanConfirmDisposition && dispositionPreview is { } preview
        ? "Delete \"" + (preview.Session.Metadata?.Name.Value ?? SessionName.Default) + "\"?"
        : string.Empty;
    private bool IsOrdinaryDeleteReview => ordinaryDeleteReview && HasSessionDeleteReview;
    public bool HasSessionDeleteDetails => HasSessionDeleteReview && !ordinaryDeleteReview;
    public string SessionDeleteConfirmLabel => IsOrdinaryDeleteReview ? "Delete" : "Delete session";
    public string SessionDeleteReviewText => !CanConfirmDisposition ? string.Empty
        : IsOrdinaryDeleteReview ? "You can't undo this."
        : "This removes the session's messages, saved text, session memories, attachments and screenshots from Kora."
            + (ComposerDirty || HasArchivedInput ? " You'll also lose the message you haven't sent." : "")
            + " This cannot be undone.\nOriginal files, exports, provider copies, device memories, Always permissions, audit records and logs are kept.";

    internal SessionConversationService.MarkDoneTarget? CaptureMarkDoneTarget(SessionWorkspaceEntry? target) =>
        target is null ? null : conversation?.CaptureMarkDoneTarget(target);

    internal Task ChangeNativeLifecycleAsync(SessionWorkspaceEntry target, bool active, Func<bool> admitted) =>
        ChangeNativeLifecycleAsync(target, active, admitted, active ? null : CaptureMarkDoneTarget(target));

    internal async Task ChangeNativeLifecycleAsync(SessionWorkspaceEntry target, bool active, Func<bool> admitted,
        SessionConversationService.MarkDoneTarget? running)
    {
        if (!CanControlSessionRows || target.Authority.IsActive == active || !admitted())
        { ReportSessionLifecycleStale(); return; }
        if (CanConfirmDisposition || CanCancelStopAndDelete)
        {
            ReportNavigationStatus("Finish or cancel the delete review before changing a session.");
            return;
        }
        var session = target.Authority.SessionId;
        RememberUnsent();
        var inputCurrent = CaptureLifecycleInput(target.Authority);
        if (!inputCurrent())
        {
            ReportNavigationStatus("Open this session and check its message and any pending reply before changing it.");
            return;
        }
        var original = selected;
        var selection = selectionEpoch;
        var changed = 0;
        void OnChanging(HostId<SessionIdentity> id)
        {
            if (id == session) { Interlocked.Exchange(ref changed, 1); }
        }
        bool Current() => inputCurrent() && admitted() && selected == original
            && selectionEpoch == selection && Volatile.Read(ref changed) == 0;
        service.SessionMetadataChanging += OnChanging;
        try
        {
            await ChangeLifecycleAsync(active, Current, target, running);
        }
        finally { service.SessionMetadataChanging -= OnChanging; }
        if (original == target && selected is { } updated && updated.Authority.SessionId == session
            && updated.Authority.IsActive == active && CanReadConversation && string.IsNullOrEmpty(status))
        { await ReadConversationAsync(repairTitle: false); }
    }

    private enum SessionChange { MarkDone, Restore, Delete, ReviewRowDelete }

    private async Task<string?> SessionChangeBlockerAsync(SessionWorkspaceEntry target, Func<bool> admitted, SessionChange change)
    {
        const string checkWork = "Open that session and choose More session actions > Activity > Check work.";
        var session = target.Authority.SessionId;
        var work = await service.ReadWorkAsync(session, lifetime.Token);
        if (!admitted() || work.Session != target) { return StaleSessionAction; }
        var pendingQuestions = !work.PendingQuestions.IsEmpty;
        // Only the store can distinguish a withdrawable Details prompt from a task waiting for an answer.
        var unfinished = work.Tasks.Any(task => !task.Task.IsTerminal);
        if (change == SessionChange.Delete && selected == target && CanCancelRunningConversation)
        { return "An answer is running. Choose More session actions > Activity > Stop work and delete this conversation... to review it."; }
        if (work.Tasks.Any(task => task.Task.State == HostTaskState.IntentRecorded
            && string.Equals(task.Source, ConversationNoticeAuthority.Source, StringComparison.Ordinal)))
        { return "This session has waiting messages. Open it and let them finish, or select each one and choose Cancel selected request."; }
        if (unfinished && !pendingQuestions || work.PendingCount != 0 || work.QueueRecords.Any(row => row.Entry.IsCurrent))
        {
            return change == SessionChange.MarkDone ? "It has unfinished work. " + checkWork
                : "This session has unfinished work. Open it and choose Activity > Check work.";
        }
        if (pendingQuestions || work.OmittedTasks != 0 || work.Tasks.Any(task => task.Task.State == HostTaskState.Unknown)
            || work.OmittedQueueRecords != 0 || work.QueueRecords.Any(row => row.Entry.State == SessionQueueState.Unknown))
        {
            var held = await service.HasExplicitLifecycleHoldAsync(target, lifetime.Token, forDeletion: change == SessionChange.Delete);
            if (!admitted()) { return StaleSessionAction; }
            if (held)
            {
                if (unfinished) { return "It has unfinished work. " + checkWork; }
                return change == SessionChange.MarkDone ? "Work is unfinished or its outcome is uncertain. " + checkWork
                    : "Work in this session is unfinished or its outcome is uncertain. Open it and choose Activity > Check work before changing the session.";
            }
        }
        return null;
    }

    internal Task ReviewRowDeleteAsync(SessionWorkspaceEntry target, Func<bool> presented)
    {
        if (!CanControlSessionRows || CanConfirmDisposition || CanCancelStopAndDelete
            || !Sessions.Any(row => ReferenceEquals(row, target)) || !presented())
        {
            ReportSessionLifecycleStale();
            return Task.CompletedTask;
        }
        var original = selected;
        var selection = selectionEpoch;
        var search = contentEpoch;
        var input = SessionLifecycleInputRevision;
        var control = access.ControlRevision;
        var source = CaptureCompactSessionSource();
        bool Current() => presented() && source() && selected == original && selectionEpoch == selection
            && contentEpoch == search && input == SessionLifecycleInputRevision
            && access.CanControl && access.ControlRevision == control;
        return RunAsync(async () =>
        {
            if (!await ProtectDispositionComposerAsync()) { return; }
            if (await SessionChangeBlockerAsync(target, Current, SessionChange.Delete) is { } reason) { status = reason; return; }
            await PrepareDispositionAsync(target.Authority.SessionId, target.Authority.Generation,
                target.Metadata?.Revision.Value ?? 0, Current, Current, lifetime.Token, target);
        }, activitySession: target.Authority.SessionId, sessionChange: SessionChange.ReviewRowDelete);
    }

    internal async Task ConfirmRowDeleteAsync()
    {
        if (!HasRowDeleteReview || confirmingRowDelete) { ReportSessionLifecycleStale(); return; }
        var replace = rowDeleteTarget == selected;
        var control = access.ControlRevision;
        bool Current() => !closed && access.CanInspect && access.ControlRevision == control;
        confirmingRowDelete = true;
        try
        {
            await ConfirmDispositionAsync();
            if (!replace || !Current() || selected is not null || automaticChatSelection is null) { return; }

            // The original operation owns the handover. Don't focus New session while the next chat is still loading.
            var outcome = status;
            openingReplacement = true;
            OnPropertyChanged(nameof(RowDeleteProgressText));
#pragma warning disable VSTHRD003 // Join only this model's owned reload and its workbench selection.
            if (listReloading) { await ListReloadOperation; }
            if (Current() && listReloadPending) { StartListReload(); }
            await ListReloadOperation;
            await automaticChatSelectionOperation;
#pragma warning restore VSTHRD003
            if (Current() && outcome.Length != 0 && status.Length == 0)
            {
                status = outcome;
                OnPropertyChanged(nameof(Status));
            }
        }
        finally
        {
            confirmingRowDelete = false;
            openingReplacement = false;
            NotifySessionLifecycle();
            OnPropertyChanged(nameof(SessionRowsEnabled));
            NotifyAttention();
            SignalForegroundSettled();
        }
    }

    // Every confirmed delete route calls this. The store creates the blank chat only when no listed Active chat remains.
    private async Task ReplaceDeletedActiveChatAsync(WorkSessionAuthorization deleted, long control,
        RequestOrigin origin, CancellationToken token)
    {
        bool Current() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control;
        if (!deleted.IsActive || !Current() || token.IsCancellationRequested
            || selected is { Authority.IsActive: true }) { return; }

        // A failed read is not evidence that no Active chat remains, so it never leads to creation.
        bool remaining;
        try { remaining = await service.HasListedActiveChatAsync(token); }
        catch (Exception exception) when (IsReplacementFailure(exception))
        {
            OperationFailure(logger, SessionOperation.CreateConversation, SessionFailureStage.Admission,
                SessionFailureReason.Unknown, exception.GetType().Name);
            ReportReplacementStatus(
                "The session was deleted, but Kora couldn't check for other active sessions, so it didn't start a new one. Check the session list, then choose New session if there isn't one.");
            return;
        }
        if (remaining || !Current() || token.IsCancellationRequested || selected is { Authority.IsActive: true }) { return; }

        if (confirmingRowDelete)
        {
            openingReplacement = true;
            OnPropertyChanged(nameof(RowDeleteProgressText));
        }
        try
        {
            await CreateNewChatAsync(ListReloadTrigger.Capture(origin), Current, token, onlyIfNoActive: true);
        }
        catch (Exception exception) when (IsReplacementFailure(exception))
        {
            OperationFailure(logger, SessionOperation.CreateConversation, SessionFailureStage.Operation,
                SessionFailureReason.Unknown, exception.GetType().Name);
            ReportReplacementStatus(
                "The session was deleted, but Kora isn't sure a new one was started. Check the session list, then choose New session if there isn't one.");
        }

        void ReportReplacementStatus(string text)
        {
            if (!Current()) { return; }
            status = text;
            OnPropertyChanged(nameof(Status));
        }
    }

    private static bool IsReplacementFailure(Exception exception) =>
        exception is InvalidOperationException or InvalidDataException or IOException
            or UnauthorizedAccessException or OperationCanceledException or System.Data.Common.DbException;

    internal async Task ReviewNativeDeleteAsync(Func<bool> admitted)
    {
        if (!CanPreviewDisposition) { ReportSessionLifecycleStale(SessionLifecycleStaleCheck.DeleteStartPreviewUnavailable); return; }
        if (!admitted()) { ReportSessionLifecycleStale(SessionLifecycleStaleCheck.DeleteStartAdmissionChanged); return; }
        if (CanCancelStopAndDelete)
        {
            ReportNavigationStatus("Finish or cancel the stop and delete review first.");
            return;
        }
        var target = RequireSelected();
        var selection = selectionEpoch;
        var control = access.ControlRevision;
        SessionLifecycleStaleCheck? PresentedCheck() =>
            closed ? SessionLifecycleStaleCheck.DeleteLayoutClosed
            : !admitted() ? SessionLifecycleStaleCheck.DeleteLayoutAdmissionChanged
            : selected != target ? SessionLifecycleStaleCheck.DeleteLayoutSelectionChanged
            : selectionEpoch != selection ? SessionLifecycleStaleCheck.DeleteLayoutSelectionEpochChanged
            : !access.CanInspect || !access.CanControl || access.ControlRevision != control
                ? SessionLifecycleStaleCheck.DeleteLayoutAccessChanged
            : null;
        bool Presented() => PresentedCheck() is null;
        if (conversationPage is null || !ConversationReadingAvailable || conversationSourceHeld)
        {
            await ReadConversationAsync(admitted: Presented, repairTitle: false);
        }
        if (!Presented() || !CanPreviewDisposition || conversationPage is not { } page
            || !ConversationReadingAvailable || conversationSourceHeld)
        {
            if (!closed && access.CanInspect)
            { ReportNavigationStatus("The conversation couldn't be shown. Open the session again before deleting it."); }
            return;
        }
        var buffer = SessionLifecycleInputRevision;
        SessionLifecycleStaleCheck? CurrentCheck() => PresentedCheck()
            ?? (!ReferenceEquals(page, conversationPage) ? SessionLifecycleStaleCheck.DeleteLayoutConversationPageChanged
            : conversationSourceHeld ? SessionLifecycleStaleCheck.DeleteLayoutConversationSourceHeld
            : SessionLifecycleInputRevision != buffer ? SessionLifecycleStaleCheck.DeleteLayoutComposerInputChanged
            : null);
        bool Current() => CurrentCheck() is null;
        // Allow the selected page and the narrow conversation pane to lay out before revealing the question.
        if ((await Dispatcher.UIThread.InvokeAsync(CurrentCheck, DispatcherPriority.Loaded) ?? CurrentCheck()
            ?? (CanPreviewDisposition ? null : SessionLifecycleStaleCheck.DeleteLayoutPreviewUnavailable)) is { } stale)
        { ReportSessionLifecycleStale(stale); return; }
        await RunAsync(async () =>
        {
            if (!await ProtectDispositionComposerAsync()) { return; }
            if (await SessionChangeBlockerAsync(target, Current, SessionChange.Delete) is { } reason) { status = reason; return; }
            await PrepareDispositionAsync(target.Authority.SessionId, target.Authority.Generation,
                target.Metadata?.Revision.Value ?? 0, Current, Current, lifetime.Token);
            ordinaryDeleteReview = dispositionPreview is not null;
            sidebarDeletePreview = dispositionPreview;
        }, activitySession: target.Authority.SessionId);
    }

    internal void CancelSidebarLifecycleReviews()
    {
        if (sidebarDeletePreview is { } preview && ReferenceEquals(preview, dispositionPreview))
        { RevokeDispositionReview(); }
        sidebarDeletePreview = null;
        ordinaryDeleteReview = false;
        NotifySessionLifecycle();
    }

    private const string StaleSessionAction = "The session or action changed. Select the session again before continuing.";

    internal void ReportSessionLifecycleStale(SessionLifecycleStaleCheck check)
    {
        if (closed || !access.CanInspect) { return; }
        SessionLifecycleStale(logger, check);
        ReportSessionLifecycleStale();
    }

    internal void ReportSessionLifecycleStale()
    {
        if (closed || !access.CanInspect) { return; }
        status = StaleSessionAction;
        OnPropertyChanged(nameof(Status));
        NotifySessionLifecycle();
    }

    private void NotifySessionLifecycle()
    {
        OnPropertyChanged(nameof(IsDoneConversation));
        OnPropertyChanged(nameof(HasSessionDeleteReview));
        OnPropertyChanged(nameof(HasRowDeleteReview));
        OnPropertyChanged(nameof(HasRowDeleteProgress));
        OnPropertyChanged(nameof(ShowRowDeleteOverlay));
        OnPropertyChanged(nameof(RowDeleteProgressText));
        OnPropertyChanged(nameof(HasInlineDeleteReview));
        OnPropertyChanged(nameof(HasSessionDeleteDetails));
        OnPropertyChanged(nameof(SessionDeleteConfirmLabel));
        OnPropertyChanged(nameof(SessionDeletePrompt));
        OnPropertyChanged(nameof(SessionDeleteReviewText));
    }
}
