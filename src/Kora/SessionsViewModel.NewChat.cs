using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal const string NewChatName = SessionName.Default;

    private (SessionWorkspaceEntry Session, long Selection, long Control)? newChatDetails;

    /// <summary>Commits one empty Active session and publishes the row and conversation together.</summary>
    public Task NewChatAsync() => NewChatAsync(ListReloadTrigger.Native);

    internal Task<SessionWorkspaceEntry?> NewChatAsync(Func<bool> presented) => NewChatAsync(ListReloadTrigger.Native, presented);

    private async Task<SessionWorkspaceEntry?> NewChatAsync(ListReloadTrigger trigger, Func<bool>? presented = null)
    {
        SessionWorkspaceEntry? opened = null;
        await RunAsync(async () =>
        {
            if (!await ProtectComposerAsync(presented)) { return; }
            opened = await CreateNewChatAsync(trigger, presented, lifetime.Token);
        }, origin: trigger.Origin, activityLinks: trigger.Links, creatingChat: true);
        return opened;
    }

    private async Task<SessionWorkspaceEntry?> CreateNewChatAsync(ListReloadTrigger trigger, Func<bool>? presented,
        CancellationToken token, bool onlyIfNoActive = false)
    {
        var control = access.ControlRevision;
        var selection = selectionEpoch;
        var search = contentEpoch;
        var list = listSearchEpoch;
        bool Current() => !closed && !token.IsCancellationRequested && access.CanInspect && access.CanControl
            && control == access.ControlRevision && selection == selectionEpoch && search == contentEpoch
            && list == listSearchEpoch && presented?.Invoke() != false;
        var receipt = onlyIfNoActive
            ? await service.CreateAutomaticChatIfNoActiveAsync(trigger.Origin, Current, token, trigger.Links)
            : await service.CreateAutomaticChatWithReceiptAsync(trigger.Origin, token, trigger.Links);
        if (receipt is null || !Current()) { return null; }
        var created = receipt.Session;
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), created.Authority.SessionId,
            new(Guid.NewGuid()), trigger.Origin), HostActivityLayer.Desktop, HostOperation.Request, trigger.Links);
        try
        {
            if (!created.Authority.IsActive || created.Metadata?.NameSource != SessionNameSource.AutomaticPlaceholder
                || created.Metadata.SessionId != created.Authority.SessionId || receipt.Page.Session != created.Authority
                || receipt.Page.Ceiling != 0 || receipt.Page.HeadRevision != 0 || !receipt.Page.Messages.IsEmpty || receipt.Page.Next is not null)
            { throw new InvalidDataException("The new chat receipt did not identify an empty active session."); }

            // A newly committed identity has no previous draft, retry path or command replies to restore.
            var previous = listSearchMode || listPageAfter is not null ? null : sessions;
            if (contentSearchUsed) { ClearContentSearch(); contentSearchUsed = false; }
            LeaveListSearch();
            attentionOnly = false;
            if (onlyIfNoActive && EffectiveSessionFilter == SessionListFilter.Done)
            {
                sessionFilter = SessionListFilter.All;
                OnPropertyChanged(nameof(SessionFilter));
            }
            ClearSelection();
            selected = created;
            automaticChatCreationSuppressed = false;
            nameDraft = created.Metadata.Name.Value;
            historySessionId = created.Authority.SessionId.Value.ToString("D");
            conversationPage = conversation is null ? null : receipt.Page;
            conversationReadingControl = control;
            koraEntries = [];
            koraEntriesSession = created.Authority.SessionId;
            if (service.SupportsSessionPermission)
            {
                BindPermissionControl();
                ApplyPermission(receipt.Permission);
            }
            sessions = new([created, .. previous?.Records.Take(25) ?? []], previous?.Next);
            listPageAfter = null;
            newChatDetails = (created, selectionEpoch, control);
            var cause = ListReloadTrigger.Capture(trigger.Origin);
            RequestListReload(new(trigger.Origin, [.. trigger.Links, .. cause.Links]));
            status = trigger.Origin == RequestOrigin.ActivatedVoice && conversation is not null
                ? $"{AssistantNameDisplay.Current.Name} started a new conversation." : string.Empty;
            activity.Complete(HostOperationOutcome.Completed);
            return created;
        }
        catch (OperationCanceledException) { activity.Complete(HostOperationOutcome.Cancelled); throw; }
        catch { activity.Complete(HostOperationOutcome.Failed); throw; }
    }

    // The owned list reload joins these secondary reads. Never turn a late observation into navigation.
    private async Task ReadNewChatDetailsAsync()
    {
        if (newChatDetails is not { } pending) { return; }
        newChatDetails = null;
        var target = pending.Session;
        bool Current() => !closed && !busy && access.CanInspect && access.ControlRevision == pending.Control
            && selectionEpoch == pending.Selection && selected == target && !passiveObservationHeld
            && detail.Length == 0 && dispositionPreview is null;
        if (!Current()) { return; }
        var session = target.Authority.SessionId;
        var observedQuestions = await service.ReadQuestionsAsync(session, null, 25, lifetime.Token);
        if (!Current()) { return; }
        var observedTasks = await service.ReadTasksAsync(session, null, 25, lifetime.Token);
        if (!Current()) { return; }
        var observedRetention = await service.ReadRetentionAsync(session, lifetime.Token);
        if (!Current() || observedRetention.Generation != target.Authority.Generation) { return; }
        var snapshot = await service.ReadWorkAsync(session, lifetime.Token);
        if (!Current() || snapshot.Session != target) { return; }
        questions = observedQuestions;
        tasks = observedTasks;
        retentionSubject = session;
        retentionObservation ??= observedRetention;
        if (workSnapshot is null && !refreshingWork)
        {
            ApplyWork(snapshot with { Session = target }, pending.Control);
            NotifyQueue();
        }
        Render();
        OnPropertyChanged(nameof(Detail));
        NotifyRetention();
        OnPropertyChanged(nameof(TaskRecords));
        OnPropertyChanged(nameof(CanNextTasks));
        OnPropertyChanged(nameof(CanNextQuestions));
    }
}
