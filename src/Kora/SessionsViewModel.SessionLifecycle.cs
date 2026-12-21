using Avalonia.Threading;

using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionDispositionPreview? sidebarDeletePreview;
    internal long SessionLifecycleInputRevision => Interlocked.Read(ref composerBufferRevision);

    internal Func<bool> CaptureDeleteReviewEligibility()
    {
        var deletion = dispositionPreview;
        return () => deletion is not null && ReferenceEquals(dispositionPreview, deletion);
    }

    public bool IsDoneConversation => selected is { Authority.IsActive: false };
    public bool HasSessionDeleteReview => sidebarDeletePreview is not null && CanConfirmDisposition;
    public bool HasManagementDeleteReview => sidebarDeletePreview is null && CanConfirmDisposition;
    public string SessionDeletePrompt => CanConfirmDisposition && dispositionPreview is { } preview
        ? "Delete \"" + (preview.Session.Metadata?.Name.Value ?? SessionName.Default) + "\"?"
        : string.Empty;
    public string SessionDeleteReviewText => CanConfirmDisposition
        ? "This removes the session's messages, saved text, session memories, attachments and screenshots from Kora."
            + (ComposerDirty ? " You'll also lose the message you haven't sent." : "")
            + " This cannot be undone.\nOriginal files, exports, provider copies, device memories, Always permissions, audit records and logs are kept."
        : string.Empty;

    internal async Task ChangeNativeLifecycleAsync(SessionWorkspaceEntry target, bool active, Func<bool> admitted)
    {
        if (!CanControlSessionRows || target.Authority.IsActive == active || !admitted())
        { ReportSessionLifecycleStale(); return; }
        if (CanConfirmDisposition || CanCancelStopAndDelete)
        {
            ReportNavigationStatus("Finish or cancel the delete review before changing a session.");
            return;
        }
        var session = target.Authority.SessionId;
        if (HasUnsentRetentionInput(session))
        {
            ReportNavigationStatus("Open this session to check its unsent message. To remove it, choose Discard this unsent message in Session management.");
            return;
        }
        var original = selected;
        var selection = selectionEpoch;
        var control = access.ControlRevision;
        var buffer = SessionLifecycleInputRevision;
        var changed = 0;
        void OnChanging(HostId<SessionIdentity> id)
        {
            if (id == session) { Interlocked.Exchange(ref changed, 1); }
        }
        bool Current() => !closed && access.CanInspect && access.CanControl && admitted()
            && selected == original && selectionEpoch == selection && access.ControlRevision == control
            && SessionLifecycleInputRevision == buffer && Volatile.Read(ref changed) == 0;
        service.SessionMetadataChanging += OnChanging;
        try
        {
            await ChangeLifecycleAsync(active, Current, target);
        }
        finally { service.SessionMetadataChanging -= OnChanging; }
        if (original == target && selected is { } updated && updated.Authority.SessionId == session
            && updated.Authority.IsActive == active && CanReadConversation && string.IsNullOrEmpty(status))
        { await ReadConversationAsync(repairTitle: false); }
    }

    private async Task<string?> SessionChangeBlockerAsync(SessionWorkspaceEntry target, Func<bool> admitted)
    {
        var session = target.Authority.SessionId;
        var work = await service.ReadWorkAsync(session, lifetime.Token);
        if (!admitted() || work.Session != target) { return StaleSessionAction; }
        if (!work.PendingQuestions.IsEmpty)
        { return "This session has a pending question. Open the session and answer or cancel the question first."; }
        if (work.Tasks.Any(task => !task.Task.IsTerminal) || work.PendingCount != 0)
        { return "This session has unfinished work. Wait for it to finish or check the work in Session management."; }
        // Some Unknown tasks have since been settled. Only the store can distinguish those from a live hold.
        if (work.OmittedTasks != 0 || work.Tasks.Any(task => task.Task.State == HostTaskState.Unknown))
        {
            var observation = await service.ReadRetentionAsync(session, lifetime.Token);
            if (!admitted() || observation.Generation != target.Authority.Generation) { return StaleSessionAction; }
            if (observation.WorkHoldObserved)
            { return "Work in this session is unfinished or its outcome is uncertain. Check the work in Session management before changing the session."; }
        }
        return null;
    }

    internal async Task ReviewNativeDeleteAsync(Func<bool> admitted, bool inChat)
    {
        if (!CanPreviewDisposition || !admitted()) { ReportSessionLifecycleStale(); return; }
        if (CanCancelStopAndDelete)
        {
            ReportNavigationStatus("Finish or cancel the stop and delete review first.");
            return;
        }
        var target = RequireSelected();
        var selection = selectionEpoch;
        var control = access.ControlRevision;
        bool Presented() => !closed && admitted() && selected == target && selectionEpoch == selection
            && access.CanInspect && access.CanControl && access.ControlRevision == control;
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
        bool Current() => Presented() && ReferenceEquals(page, conversationPage) && !conversationSourceHeld
            && SessionLifecycleInputRevision == buffer;
        // Allow the selected page and the narrow conversation pane to lay out before revealing the question.
        if (!await Dispatcher.UIThread.InvokeAsync(Current, DispatcherPriority.Loaded) || !Current() || !CanPreviewDisposition)
        { ReportSessionLifecycleStale(); return; }
        await RunAsync(async () =>
        {
            if (!await ProtectDispositionComposerAsync()) { return; }
            if (await SessionChangeBlockerAsync(target, Current) is { } reason) { status = reason; return; }
            await PrepareDispositionAsync(target.Authority.SessionId, target.Authority.Generation,
                target.Metadata?.Revision.Value ?? 0, Current, Current, lifetime.Token);
            if (inChat) { sidebarDeletePreview = dispositionPreview; }
        }, activitySession: target.Authority.SessionId);
    }

    internal void CancelSidebarLifecycleReviews()
    {
        if (sidebarDeletePreview is { } preview && ReferenceEquals(preview, dispositionPreview))
        { RevokeDispositionReview(); }
        sidebarDeletePreview = null;
        NotifySessionLifecycle();
    }

    private const string StaleSessionAction = "The session or action changed. Select the session again before continuing.";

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
        OnPropertyChanged(nameof(HasManagementDeleteReview));
        OnPropertyChanged(nameof(SessionDeletePrompt));
        OnPropertyChanged(nameof(SessionDeleteReviewText));
    }
}
