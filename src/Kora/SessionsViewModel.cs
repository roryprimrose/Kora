using System.Diagnostics;
using System.Globalization;
using System.Text;

using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Presentation;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

using SessionReviewDecision = Kora.Application.Hosting.ISessionDispositionReviewPresenter.SessionReviewDecision;

namespace Kora;

internal sealed partial class SessionsViewModel(
    SessionWorkspaceService service, DurableEvidenceQuery evidence, ISessionWorkspaceAccess access,
    ILogger<SessionsViewModel> logger, LocalEventBroker? localEvents = null,
    Func<AdmittedDetailContent, string>? openHistoryDetail = null,
    Action<HostId<SessionIdentity>>? revokeHistoryDetails = null,
    Kora.Application.Memory.MemoryManagementService? memories = null,
    SessionAttachmentWindowController? attachments = null,
    Kora.Application.Configuration.SessionProviderProfileConfigurationService? providers = null,
    SessionConversationService? conversation = null,
    Func<AdmittedDetailContent, Func<bool>, Func<CancellationToken, Task<AdmittedDetailContent>>, CancellationToken, Task<string>>? openConversationDetail = null,
    Action<HostId<SessionIdentity>>? revokeConversationDetails = null,
    Func<Kora.Core.Conversation.ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken,
        Task<Kora.Application.Configuration.AppearanceSuggestionReview>>? reviewAppearanceSuggestion = null,
    Func<Kora.Application.Configuration.AppearanceSuggestionReview, CancellationToken,
        Task<Kora.Application.Configuration.AppearanceApplyResult>>? confirmAppearanceSuggestion = null,
    ScopedInstructionUseBroker? instructionUse = null,
    Func<Kora.Core.Conversation.ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken,
        Task<Kora.Application.Configuration.SpeechSummarySuggestionReview>>? reviewSpeechSummarySuggestion = null,
    Func<Kora.Application.Configuration.SpeechSummarySuggestionReview, CancellationToken,
        Task<Kora.Application.Configuration.SpeechApplyResult>>? confirmSpeechSummarySuggestion = null,
    SessionAnswerReadWorkflow? answerReads = null,
    Func<Kora.Core.Conversation.ConversationMessage, Func<bool>, Func<CancellationToken, Task>, CancellationToken,
        Task<Kora.Application.Configuration.PlaybackVolumeSuggestionReview>>? reviewPlaybackVolumeSuggestion = null,
    Func<Kora.Application.Configuration.PlaybackVolumeSuggestionReview, CancellationToken, Task<bool>>?
        confirmPlaybackVolumeSuggestion = null,
    Kora.Application.IUiDispatcher? conversationPresentationDispatcher = null,
    Kora.Application.Dependencies.VerifiedLocalHandoffOperation? localHandoff = null,
    SessionRetentionApplyService? retentionApply = null,
    RemainingWorkManagement? workManagement = null,
    Kora.KnowledgeSources.SessionKnowledgeSourceController? knowledgeSources = null,
    SessionScreenshotReader? screenshots = null,
    TimeProvider? contentSearchTime = null) : ObservableObject
{
    private readonly HostRequest viewer = HostRequest.Create(RequestOrigin.LocalUi);
    private readonly CancellationTokenSource lifetime = new();
    private SessionPage<SessionWorkspaceEntry>? sessions;
    private SessionPage<HostQuestionRecord>? questions;
    private SessionPage<HostTaskRecord>? tasks;
    private EvidencePage? evidencePage;
    private SessionWorkspaceEntry? selected;
    private HostTaskRecord? selectedTask;
    private HostTaskObservation? inspectedTask;
    private SessionDispositionPreview? dispositionPreview;
    private SessionHistoryPage? history;
    private SessionHistoryEvent? selectedHistory;
    private string historySessionId = string.Empty;
    private string nameDraft = string.Empty;
    private string statusValue = string.Empty;
    private long statusRevision;
    private SettingsFeedbackActions? statusFeedback;
    private Func<SettingsFeedbackActions?>? captureDetailsFeedback;
    private string status
    {
        get => statusValue;
        set
        {
            statusValue = value;
            statusRevision++;
            statusFeedback = null;
            OnPropertyChanged(nameof(StatusFeedback));
        }
    }
    private string detail = string.Empty;
    private bool busy;
    private HostId<SessionIdentity>? changingOtherRow;
    private HostId<SessionIdentity>? deletingSession;
    private bool refreshingWork;
    // Voluntary shutdown holds passive observation so a timed refresh cannot invalidate the unsent-input receipt.
    private bool passiveObservationHeld;
    private bool CanStartPassiveObservation => !refreshingWork && !passiveObservationHeld;
    private TaskCompletionSource? passiveObservationIdle;
    private bool closed;
    private bool notifying;

    public bool CanAttachFile => CanRead && selected is { Authority.IsActive: true } && attachments is not null;
    public bool CanInspectAttachment => CanRead && selected is not null && attachments is not null;
    public Task OpenAttachment(bool attach) => RunAsync(async () =>
    {
        var target = RequireSelected();
        var epoch = selectionEpoch;
        await (attachments ?? throw new InvalidOperationException("The native attachment surface is unavailable."))
            .Open(target, attach, () => !closed && access.CanInspect && selectionEpoch == epoch
                && selected?.Authority == target.Authority, lifetime.Token);
        status = attach ? "Check the file details before you attach it."
            : string.Empty;
    });

    private SessionListFilter sessionFilter;
    private bool sidebarSessionList;
    private SessionListFilter EffectiveSessionFilter => sidebarSessionList ? SessionListFilter.All : sessionFilter;
    internal void SetSidebarSessionList(bool presented)
    {
        if (sidebarSessionList == presented || closed) { return; }
        var previous = EffectiveSessionFilter;
        sidebarSessionList = presented;
        if (previous == EffectiveSessionFilter) { return; }
        InvalidateListSearch();
        Notify();
    }
    public IReadOnlyList<SessionListFilter> SessionFilters { get; } = Enum.GetValues<SessionListFilter>();
    public SessionListFilter SessionFilter
    {
        get => sessionFilter;
        set
        {
            if (!CanRead || HasContentSearch || !Enum.IsDefined(value)) { return; }
            var searching = listSearchMode;
            InvalidateListSearch();
            sessionFilter = value;
            if (searching) { status = ListQueryHint; }
            if (selected is not null && !Sessions.Contains(selected)) { ClearSelection(); }
            OnPropertyChanged();
            Notify();
            _ = SelectChatWhenClearedAsync();
        }
    }
    private IReadOnlyList<SessionWorkspaceEntry> FilteredSessions => listSearchMode && listSearch is not null
        && sessions?.Records == listSearch.Records ? orderedListPage
        : sessions is null ? []
        : [.. sessions.Records.Where(record => EffectiveSessionFilter == SessionListFilter.All
            || record.Authority.IsActive == (EffectiveSessionFilter == SessionListFilter.Active))];
    public IReadOnlyList<SessionWorkspaceEntry> Sessions => attentionOnly && !HasContentSearch && !listSearchMode ? AttentionRows
        : HasContentSearch ? ContentSessionRecords : EffectiveSessionFilter == SessionListFilter.All
        ? [.. FilteredSessions.OrderByDescending(record => record.Authority.IsActive)] : FilteredSessions;
    public SessionWorkspaceEntry? SelectedSessionRecord => selected;

    internal Func<bool> CaptureCompactSessionSource()
    {
        var navigation = CaptureNavigationEligibility();
        var page = sessions;
        var search = listSearchEpoch;
        var filter = EffectiveSessionFilter;
        var order = listPageOrderRevision;
        var control = access.ControlRevision;
        return () => navigation() && access.CanInspect && access.ControlRevision == control
            && ReferenceEquals(sessions, page) && listSearchEpoch == search
            && EffectiveSessionFilter == filter && listPageOrderRevision == order;
    }

    internal async Task<(IReadOnlyList<SessionWorkspaceEntry> Records, bool More)> ReadCompactSessionsAsync(
        Func<bool> admitted, CancellationToken token)
    {
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), viewer.SessionId, viewer.TaskId, RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Request);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
        var rows = new List<SessionWorkspaceEntry>();
        SessionListSearchCursor? cursor = null;
        var changed = 0;
        void Changed(object? sender, EventArgs args) => Interlocked.Exchange(ref changed, 1);
        bool Current() => admitted() && Volatile.Read(ref changed) == 0;
        service.SessionListChanged += Changed;
        try
        {
            for (var read = 0; read < 8; read++)
            {
                if (!Current()) { throw new OperationCanceledException("The compact session source changed."); }
                var page = await service.SearchListAsync(SessionListSearchKind.Browse, SessionListFilter.Active,
                    string.Empty, cursor, 25 - rows.Count, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (!Current()) { throw new OperationCanceledException("The compact session source changed."); }
                rows.AddRange(page.Records);
                cursor = page.Next;
                if (cursor is null || rows.Count == 25) { break; }
            }
            activity.Complete(HostOperationOutcome.Completed);
            return (rows, cursor is not null);
        }
        catch (OperationCanceledException) { activity.Complete(HostOperationOutcome.Cancelled); throw; }
        catch { activity.Complete(HostOperationOutcome.Failed); throw; }
        finally { service.SessionListChanged -= Changed; }
    }

    internal void ReportCompactSessionFailure(Exception exception) => Failure(logger, exception.GetType().Name);

    internal void ReportCompactSessionUnavailable()
    {
        if (closed || !access.CanInspect) { return; }
        SetConversationFailure("That session choice changed. Open the session menu and choose an active session again. Nothing was opened or resumed.");
        NotifyConversation();
    }

    internal async Task OpenCompactSessionAsync(SessionWorkspaceEntry entry, Func<bool> admitted)
    {
        if (!CanRead || protectingComposer || !entry.Authority.IsActive || !admitted())
        { ReportCompactSessionUnavailable(); return; }
        var source = CaptureCompactSessionSource();
        var control = access.ControlRevision;
        var changed = 0;
        void Changed(object? sender, EventArgs args) => Interlocked.Exchange(ref changed, 1);
        bool Current() => admitted() && source() && Volatile.Read(ref changed) == 0;
        var opened = false;
        service.SessionListChanged += Changed;
        busy = true;
        Notify();
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), viewer.SessionId, viewer.TaskId, RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Request);
        try
        {
            if (!await ProtectComposerAsync(Current)) { activity.Complete(HostOperationOutcome.Cancelled); return; }
            var snapshot = await service.ReadWorkAsync(entry.Authority.SessionId, lifetime.Token);
            var observedQuestions = await service.ReadQuestionsAsync(entry.Authority.SessionId, null, 25, lifetime.Token);
            var observedTasks = await service.ReadTasksAsync(entry.Authority.SessionId, null, 25, lifetime.Token);
            var observedRetention = await service.ReadRetentionAsync(entry.Authority.SessionId, lifetime.Token);
            var exact = await service.SearchListAsync(SessionListSearchKind.ExactId, SessionListFilter.Active,
                entry.Authority.SessionId.Value.ToString("D"), null, 1, lifetime.Token);
            if (!Current() || exact.Records.SingleOrDefault() != entry || snapshot.Session != entry
                || observedRetention.Generation != entry.Authority.Generation)
            {
                ReportCompactSessionUnavailable();
                activity.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            if (selected == entry) { activity.Complete(HostOperationOutcome.Completed); return; }
            ClearSelection();
            selected = entry;
            nameDraft = entry.Metadata?.Name.Value ?? string.Empty;
            historySessionId = entry.Authority.SessionId.Value.ToString("D");
            questions = observedQuestions;
            tasks = observedTasks;
            retentionSubject = entry.Authority.SessionId;
            retentionObservation = observedRetention;
            ApplyWork(snapshot, control);
            Render();
            status = string.Empty;
            opened = true;
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            ReportCompactSessionFailure(exception);
            ReportCompactSessionUnavailable();
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        }
        finally
        {
            service.SessionListChanged -= Changed;
            busy = false;
            if (!closed) { Notify(); }
            if (listReloadPending && !closed) { Avalonia.Threading.Dispatcher.UIThread.Post(StartListReload); }
        }
        if (opened) { await OpenAsync(entry); }
    }

    internal Func<bool> CaptureNavigationEligibility()
    {
        var epoch = selectionEpoch;
        return () => !closed && selectionEpoch == epoch;
    }

    internal Func<SessionLifecycleStaleCheck?> CaptureRowNavigation(SessionWorkspaceEntry target)
    {
        var control = access.ControlRevision;
        var search = contentEpoch;
        var expectedSelection = selectionEpoch + (selected == target && SelectedListSession == target ? 0 : 1);
        return () => !CanRead ? SessionLifecycleStaleCheck.NavigationSessionsUnavailable
            : access.ControlRevision != control ? SessionLifecycleStaleCheck.NavigationAccessChanged
            : contentEpoch != search ? SessionLifecycleStaleCheck.NavigationSearchChanged
            : selectionEpoch != expectedSelection ? SessionLifecycleStaleCheck.NavigationSelectionChanged
            : selected != target ? SessionLifecycleStaleCheck.NavigationTargetNotSelected
            : SelectedListSession != target ? SessionLifecycleStaleCheck.NavigationListSelectionDiffers
            : null;
    }
    internal async Task<AdmittedDetailContent> ResolvePickerAnswerAsync(Guid requestId,
        DetailContentReference reference, Func<bool> admitted, CancellationToken token)
    {
        var target = RequireSelected();
        var message = ObservedConversationMessages.SingleOrDefault(item => item.Request.RequestId.Value == requestId)
            ?? throw new InvalidOperationException("The original displayed answer is no longer observed.");
        if (!admitted() || conversationSourceHeld || !access.CanControl || message.AssistantResponse is null)
        { throw new InvalidOperationException("The original displayed answer is unavailable."); }
        var source = await service.ReadConversationDetailAsync(target, message, admitted, token, assistant: true);
        if (!admitted() || source.Reference != reference)
        { throw new InvalidOperationException("The exact displayed answer revision changed."); }
        return source;
    }
    internal Func<bool> CaptureDraftPresentationEligibility()
    {
        var source = CaptureNavigationEligibility();
        var control = access.ControlRevision;
        var target = selected;
        return () => source() && access.CanInspect && access.CanControl && access.ControlRevision == control && selected == target;
    }
    internal bool ReferencesSession(HostId<SessionIdentity> session) =>
        !closed && (selected?.Authority.SessionId == session || workSnapshot?.Session.Authority.SessionId == session || retentionSubject == session
        || string.Equals(historySessionId, session.Value.ToString("D"), StringComparison.Ordinal));

    internal void RevokeSessionPresentation(HostId<SessionIdentity> session, WorkSessionAuthorization? successor = null)
    {
        if (successor is null) { RetireUnsent(session); }
        else
        {
            if (successor.SessionId != session) { throw new InvalidDataException("The session lifecycle receipt has a different target."); }
            if (selected?.Authority.SessionId == session && selected.Authority.Generation.Value >= successor.Generation.Value) { return; }
            AdvanceUnsent(successor);
        }
        detailSelections.Remove(session);
        if (rowDeleteTarget?.Authority.SessionId == session) { ClearDispositionPreview(); }
        if (successor is null && deletingSession == session)
        {
            RemoveDeletedRow(session);
            return;
        }
        if (changingOtherRow == session && successor is { IsActive: false }
            && !ReferencesSession(session) && CanPresentDetails && !listSearchMode && sessions is { } page
            && page.Records.FirstOrDefault(row => row.Authority.SessionId == session) is { } previous
            && previous.Authority.Generation.Value == successor.Generation.Value - 1)
        {
            // The store has committed this exact row. Retire its former generation, not the open conversation.
            sessions = new(page.Records.Replace(previous, previous with { Authority = successor }), page.Next);
            OnPropertyChanged(nameof(Sessions));
            RequestListReload();
            return;
        }
        if (ReferencesSession(session))
        {
            ClearContentSearch();
            ClearSelection();
            historySessionId = string.Empty;
        }
        RevokeSessionList();
    }

    internal void RevokeSessionList()
    {
        RetireOutputVisibility();
        ClearLocalEvents();
        InvalidateListSearch();
        sessions = null;
        status = "A session changed. Updating the list…";
        Notify();
        RequestListReload();
    }

    public IReadOnlyList<HostTaskRecord> TaskRecords => tasks?.Records ?? [];
    public bool CanInspectTask => CanRead && selectedTask is not null;
    public bool CanCancelTask => CanInspectTask && inspectedTask is
    { CurrentSource: true, Task.State: HostTaskState.IntentRecorded, Question.Status: QuestionStatus.Pending }
        && inspectedTask.Task.Request.TaskId == selectedTask?.Request.TaskId
        && inspectedTask.Task.Request.SessionId == selected?.Authority.SessionId
        && inspectedTask.Question.ExpiresAt > (workSnapshot?.ObservedAt ?? DateTimeOffset.MaxValue);

    public void SelectTask(HostTaskRecord? task)
    {
        if (!CanRead || (task is not null && !TaskRecords.Contains(task))) { return; }
        selectedTask = task;
        selectionEpoch++;
        inspectedTask = null;
        Notify();
    }

    public Task InspectTaskAsync() => RunAsync(async () =>
    {
        var epoch = selectionEpoch;
        var subject = RequireSelected().Authority.SessionId;
        var task = selectedTask?.Request.TaskId ?? throw new InvalidOperationException("Select an exact task from this page.");
        var result = await service.ExecuteCommandAsync(new(SessionCommandOperation.TaskInspect,
            subject.Value)
        { TaskId = task.Value },
            RequestOrigin.LocalUi, () => !closed && access.CanInspect && selectionEpoch == epoch
                && selected?.Authority.SessionId == subject && selectedTask?.Request.TaskId == task, lifetime.Token);
        inspectedTask = result.TaskDetails.SingleOrDefault();
        Detail = Encoding.UTF8.GetString(SessionCommandResult.Serialize(result));
        status = string.Empty;
    });

    public Task CancelTaskAsync() => RunAsync(async () =>
    {
        var target = inspectedTask ?? throw new InvalidOperationException("Inspect the exact selected task before cancellation.");
        var question = target.Question ?? throw new InvalidOperationException("No admitted question wait exists.");
        var epoch = selectionEpoch;
        var result = await service.ExecuteCommandAsync(new(SessionCommandOperation.TaskCancel, target.Task.Request.SessionId.Value,
            target.Generation.Value)
        {
            TaskId = target.Task.Request.TaskId.Value,
            TaskRevision = target.Task.Revision.Value,
            QuestionId = question.Key.QuestionId.Value,
            QuestionRevision = question.Key.Revision.Value
        },
            RequestOrigin.LocalUi, () => !closed && access.CanInspect && selectionEpoch == epoch
                && selectedTask?.Request.TaskId == target.Task.Request.TaskId
                && selected?.Authority.SessionId == target.Task.Request.SessionId, lifetime.Token);
        await RefreshSelectedWorkAsync();
        var cancelled = result.TaskDetails.Single();
        inspectedTask = cancelled;
        Detail = Encoding.UTF8.GetString(SessionCommandResult.Serialize(new("committed",
            "The question was cancelled before the task started.")
        { TaskDetails = [cancelled] }));
        status = string.Empty;
    });
    public string NameDraft
    {
        get => nameDraft;
        set { nameDraft = value; OnPropertyChanged(); Notify(); }
    }
    public string Status => status;
    public SettingsFeedbackActions? StatusFeedback => statusFeedback;
    internal void BindDetailsFeedback(Func<SettingsFeedbackActions?> capture) => captureDetailsFeedback = capture;
    public string Detail
    {
        get => eventDetailPresented && !EventSourceCurrent ? string.Empty : detail;
        private set { ClearDispositionPreview(); detail = value; eventDetailPresented = false; }
    }
    public string HistorySessionId
    {
        get => historySessionId;
        set { historySessionId = value; ClearHistorySearch(); ClearRetention(); history = null; selectedHistory = null; selectionEpoch++; OnPropertyChanged(); Notify(); }
    }
    public IReadOnlyList<SessionHistoryEvent> HistoryRecords => history?.Records ?? [];
    public string ActivityPrompt => !CanHistory || historySearch is not null ? string.Empty : history switch
    {
        null => "Choose Read activity to see recorded work and decisions for this conversation.",
        { Disposed: false, Records.Length: 0, Next: null } => "No activity to show on this page.",
        _ => string.Empty,
    };
    public SessionHistoryEvent? SelectedHistoryRecord => selectedHistory;
    public bool CanOpenHistoryDetail => CanRead && openHistoryDetail is not null && selectedHistory is not null
        && selectedHistory.SessionId == selected?.Authority.SessionId
        && history?.SessionId == selected.Authority.SessionId;

    public void SelectHistoryRecord(SessionHistoryEvent? record)
    {
        if (!CanRead || notifying || record is not null && !HistoryRecords.Contains(record)) { return; }
        selectedHistory = record;
        selectionEpoch++;
        Notify();
    }

    public Task OpenHistoryDetailAsync(Func<bool>? detailAdmission = null, DetailContentReference? expectedReference = null,
        SessionHistoryEvent? exactRecord = null) => RunAsync(async () =>
    {
        var subject = RequireSelected().Authority.SessionId;
        var record = exactRecord ?? selectedHistory ?? throw new InvalidOperationException("Select an exact retained history receipt.");
        if (record.SessionId != subject || history?.SessionId != subject)
        {
            throw new InvalidOperationException("History details require the exact selected session, not another history subject.");
        }
        if (exactRecord is not null && !HistoryRecords.Any(item => ReferenceEquals(item, exactRecord)))
        { throw new InvalidOperationException("The original activity receipt is not on the current exact history page."); }
        var present = openHistoryDetail ?? throw new InvalidOperationException("The native history detail viewer is unavailable.");
        var epoch = selectionEpoch;
        var content = await service.ReadHistoryDetailAsync(subject, record.Id, lifetime.Token);
        if (closed || !access.CanInspect || selectionEpoch != epoch || selected?.Authority.SessionId != subject
            || (detailAdmission?.Invoke() == false) || exactRecord is null && selectedHistory?.Id != record.Id)
        {
            throw new OperationCanceledException("The selected history receipt or private presentation changed.");
        }
        if (expectedReference is { } reference && content.Reference != reference)
        { throw new InvalidDataException("The original activity revision is unavailable; no replacement was opened."); }
        status = present(content);
        if (captureDetailsFeedback?.Invoke() is { } feedback)
        {
            var revision = statusRevision;
            var control = access.ControlRevision;
            SettingsFeedbackActions? frame = null;
            frame = new(feedback.Actions, () => !closed && !busy && access.CanInspect
                && control == access.ControlRevision && selected?.Authority.SessionId == subject && selectionEpoch == epoch
                && revision == statusRevision && ReferenceEquals(statusFeedback, frame) && feedback.IsCurrent);
            statusFeedback = frame;
            OnPropertyChanged(nameof(StatusFeedback));
        }
        RememberSelectedDetail(DetailPart.History, record.Id);
    }, passive: true);
    public bool CanHistory => CanRead && Guid.TryParseExact(historySessionId, "D", out var id) && id != Guid.Empty;
    public bool CanNextHistory => CanHistory && history?.Next is not null;

    public Task ReadHistoryAsync(bool next = false) => RunAsync(async () =>
    {
        var subjectText = historySessionId;
        if (!Guid.TryParseExact(subjectText, "D", out var id) || id == Guid.Empty)
        {
            throw new InvalidOperationException("Enter the exact immutable session ID, not a name.");
        }
        var epoch = selectionEpoch;
        ClearHistorySearch();
        selectedHistory = null;
        var page = await service.ReadHistoryAsync(new(id),
            next ? history?.Next ?? throw new InvalidOperationException("No next history page.") : null, 25, lifetime.Token);
        if (closed || selectionEpoch != epoch || !string.Equals(historySessionId, subjectText, StringComparison.Ordinal))
        {
            throw new OperationCanceledException("The history subject or selected session changed.");
        }
        history = page;
        Detail = Encoding.UTF8.GetString(SessionCommandResult.Serialize(new("observed", SessionHistoryPage.Scope) { History = history }));
        status = history.Disposed ? "This session was deleted, so its content isn't shown." : string.Empty;
    }, passive: true);
    public bool CanRead => !busy && !protectingComposer && !closed && access.CanInspect;
    public bool SessionRowsEnabled => CanRead || CanPresentDetails
        && (changingOtherRow is not null || deletingSession is not null || preparingRowDelete || confirmingRowDelete);
    public bool HasNextSessionsPage => !attentionOnly && !HasContentSearch && !listSearchMode && sessions?.Next is not null;
    public bool CanNext => CanRead && HasNextSessionsPage;
    public bool CanNextQuestions => CanRead && questions?.Next is not null;
    public bool CanNextTasks => CanRead && tasks?.Next is not null;
    public bool CanEvidence => CanRead && selected is not null;
    public bool CanNextEvidence => CanEvidence && evidencePage?.Cursor is not null;
    public bool CanControlSessionRows => CanRead && access.CanControl;
    public bool CanDone => CanControlSessionRows && selected?.Authority.IsActive == true;
    public bool CanResume => CanControlSessionRows && selected?.Authority.IsActive == false;
    public bool CanCreate => CanControlSessionRows && !string.IsNullOrWhiteSpace(nameDraft);
    public bool CanRename => CanCreate && selected is not null;
    public bool CanPreviewDisposition => CanControlSessionRows && selected is not null && !HasCurrentDisposition;
    public bool CanConfirmDisposition => CanControlSessionRows && HasCurrentDisposition;
    private bool HasCurrentDisposition => dispositionPreview is { } preview
        && (rowDeleteTarget ?? selected) == preview.Session && service.IsDispositionPreviewCurrent(preview) && dispositionNativeAdmission();

    private Func<bool> dispositionNativeAdmission = () => true;

    public Task PreviewDispositionAsync() => RunAsync(async () =>
    {
        if (!await ProtectDispositionComposerAsync()) { return; }
        var target = RequireSelected();
        await PrepareDispositionAsync(target.Authority.SessionId, target.Authority.Generation,
            target.Metadata?.Revision.Value ?? 0, () => true, () => true, lifetime.Token);
    });

    internal async Task<bool> ReviewDispositionAsync(SessionDispositionReviewCommand command, RequestOrigin origin,
        Func<bool> admitted, Func<bool> nativeAdmission, CancellationToken token)
    {
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || command.Error is not null)
        { throw new InvalidOperationException("Disposition review requires an original user preview request."); }
        if (!CanRead)
        { throw new InvalidOperationException("Sessions is busy or unavailable; finish the native operation and retry the exact disposition review when idle."); }
        var displayed = false;
        ActivityLink[] causes = HostActivity.Current?.Activity is { } cause ? [new(cause.Context)] : [];
        await RunAsync(async () =>
        {
            if (!await ProtectDispositionComposerAsync()) { return; }
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
            await PrepareDispositionAsync(new(command.SessionId), new(command.Generation), command.MetadataRevision,
                admitted, nativeAdmission, cancellation.Token);
            sidebarDeletePreview = dispositionPreview;
            displayed = true;
        }, activitySession: new(command.SessionId), origin: origin, activityLinks: causes);
        return displayed && CanConfirmDisposition;
    }

    private async Task<bool> ProtectDispositionComposerAsync()
    {
        ClearDispositionPreview();
        try { return await ProtectComposerAsync(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportComposerCloseFailure(exception);
            status = $"{AssistantNameDisplay.Current.Name} couldn't open the delete review because the message box changed. Your unsent messages are kept. Check them, then try again.";
            return false;
        }
    }

    private async Task PrepareDispositionAsync(HostId<SessionIdentity> session, HostRevision generation,
        long metadataRevision, Func<bool> admitted, Func<bool> nativeAdmission, CancellationToken token,
        SessionWorkspaceEntry? row = null)
    {
        ClearDispositionPreview();
        var epoch = selectionEpoch;
        var revision = access.ControlRevision;
        token.ThrowIfCancellationRequested();
        if (!admitted() || !nativeAdmission()) { throw new OperationCanceledException("Exact review admission changed."); }
        var preview = await service.PreviewDispositionAsync(session, generation, metadataRevision, token);
        if (closed || token.IsCancellationRequested || !access.CanControl || revision != access.ControlRevision
            || epoch != selectionEpoch || !admitted() || !nativeAdmission() || !service.IsDispositionPreviewCurrent(preview)
            || row is not null && preview.Session != row)
        {
            service.DiscardDispositionPreview(preview);
            throw new OperationCanceledException("Exact review changed or closed. Request a fresh preview.");
        }
        if (row is not null)
        {
            rowDeleteTarget = row;
            ordinaryDeleteReview = true;
            sidebarDeletePreview = dispositionPreview = preview;
            dispositionNativeAdmission = nativeAdmission;
            status = string.Empty;
            return;
        }
        if (selected != preview.Session)
        {
            ClearSelection();
            selected = preview.Session;
            sessions = new([preview.Session], null);
            RequestListReload();
        }
        Detail = "Exact session ID: " + preview.Session.Authority.SessionId.Value.ToString("D")
            + "\nName (label only): " + (preview.Session.Metadata?.Name.Value ?? "Unnamed")
            + "\nGeneration: " + preview.Session.Authority.Generation.Value.ToString(CultureInfo.InvariantCulture)
            + "\nMetadata revision: " + (preview.Session.Metadata?.Revision.Value ?? 0).ToString(CultureInfo.InvariantCulture)
            + "\nLive rows to remove: questions " + preview.Questions.ToString(CultureInfo.InvariantCulture)
            + ", scoped grants " + preview.ScopedGrants.ToString(CultureInfo.InvariantCulture)
            + ", observations " + preview.Observations.ToString(CultureInfo.InvariantCulture)
            + ", waits " + preview.Waits.ToString(CultureInfo.InvariantCulture)
            + ", durable file attachments " + preview.Attachments.ToString(CultureInfo.InvariantCulture)
            + ", knowledge-source bindings " + preview.KnowledgeSourceBindings.ToString(CultureInfo.InvariantCulture)
            + ", provider overrides " + preview.ProviderProfiles.ToString(CultureInfo.InvariantCulture)
            + ", conversation messages " + preview.ConversationMessages.ToString(CultureInfo.InvariantCulture)
            + $", {AssistantNameDisplay.Current.Name} session replies " + preview.KoraEntries.ToString(CultureInfo.InvariantCulture)
            + ", saved conversation drafts " + preview.SavedConversationDrafts.ToString(CultureInfo.InvariantCulture)
            + ", screenshots " + preview.Screenshots.ToString(CultureInfo.InvariantCulture)
            + "\n" + SessionDispositionPreview.Scope;
        dispositionPreview = preview;
        var input = SessionLifecycleInputRevision;
        dispositionNativeAdmission = () => nativeAdmission() && SessionLifecycleInputRevision == input;
        status = string.Empty;
    }

    internal void RevokeDispositionReview()
    {
        if (dispositionPreview is null) { return; }
        if (rowDeleteTarget is null) { Detail = string.Empty; }
        else { ClearDispositionPreview(); }
        status = "The delete review closed, so nothing was deleted. Start again if you still want to delete this session.";
        Notify();
    }

    private void ClearDispositionPreview()
    {
        if (dispositionPreview is { } preview) { service.DiscardDispositionPreview(preview); }
        dispositionPreview = null;
        rowDeleteTarget = null;
        sidebarDeletePreview = null;
        ordinaryDeleteReview = false;
        dispositionNativeAdmission = () => true;
    }

    internal SessionReviewDecision? CaptureDispositionConfirmation(SessionDispositionReviewCommand command)
    {
        if (command.StopRunningWork) { return CaptureStopAndDeleteConfirmation(command); }
        var preview = dispositionPreview;
        if (!command.Confirm || command.Error is not null || rowDeleteTarget is not null || !CanConfirmDisposition || preview is null
            || !MatchesDispositionCommand(command, preview))
        { return null; }
        var selection = selectionEpoch;
        bool Current() => !closed && access.CanInspect && access.CanControl && selectionEpoch == selection
            && selected == preview.Session && ReferenceEquals(dispositionPreview, preview)
            && service.IsDispositionPreviewCurrent(preview) && dispositionNativeAdmission();
        var readback = DescribeDispositionReadback(preview)
            + (HasArchivedInput ? " You'll also lose the message you haven't sent." : string.Empty);
        return new(readback, Current, async (origin, admitted, token) =>
        {
            var confirmed = false;
            await RunAsync(async () =>
            {
                if (!Current() || !admitted()) { throw new OperationCanceledException("The exact disposition preview changed."); }
                confirmed = await ConfirmDispositionCoreAsync(preview, origin, admitted, token);
            }, activitySession: preview.Session.Authority.SessionId, origin: origin, sessionChange: SessionChange.Delete);
            return confirmed;
        });
    }

    private static bool MatchesDispositionCommand(SessionDispositionReviewCommand command, SessionDispositionPreview preview) =>
        preview.Session.Authority.SessionId.Value == command.SessionId
        && preview.Session.Authority.Generation.Value == command.Generation
        && (preview.Session.Metadata?.Revision.Value ?? 0) == command.MetadataRevision;

    private static string DescribeDispositionReadback(SessionDispositionPreview preview) =>
        "Logically delete conversation: " + (preview.Session.Metadata?.Name.Value ?? "Unnamed conversation")
        + FormattableString.Invariant($". Questions {preview.Questions}; session grants {preview.ScopedGrants}; observations {preview.Observations}; waits {preview.Waits}; attachments {preview.Attachments}; knowledge-source bindings {preview.KnowledgeSourceBindings}; provider overrides {preview.ProviderProfiles}; retained conversation messages {preview.ConversationMessages}; {AssistantNameDisplay.Current.Name} replies {preview.KoraEntries}; saved legacy text {preview.SavedConversationDrafts}; screenshots {preview.Screenshots}. ")
        + SessionDispositionPreview.Scope;

    public Task ConfirmDispositionAsync() => RunAsync(async () =>
    {
        var preview = dispositionPreview ?? throw new InvalidOperationException("Preview the exact session first.");
        await ConfirmDispositionCoreAsync(preview, RequestOrigin.LocalUi, static () => true, lifetime.Token);
    }, activitySession: dispositionPreview?.Session.Authority.SessionId, sessionChange: SessionChange.Delete);

    private async Task<bool> ConfirmDispositionCoreAsync(SessionDispositionPreview preview, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        if (!await ProtectComposerAsync(admitted)) { return false; }
        if (!ReferenceEquals(dispositionPreview, preview) || (rowDeleteTarget ?? selected) != preview.Session || !admitted())
        { throw new InvalidOperationException("The exact disposition preview changed before confirmation."); }
        var nativeAdmission = dispositionNativeAdmission;
        var selection = selectionEpoch;
        var original = selected;
        var control = access.ControlRevision;
        dispositionPreview = null;
        rowDeleteTarget = null;
        sidebarDeletePreview = null;
        dispositionNativeAdmission = static () => true;
        revokeHistoryDetails?.Invoke(preview.Session.Authority.SessionId);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
        automaticChatCreationSuppressed = true;
        await service.ConfirmDispositionAsync(preview, origin,
            () => !closed && access.CanControl && nativeAdmission() && admitted()
                && selectionEpoch == selection && selected == original, cancellation.Token);
        var session = preview.Session.Authority.SessionId;
        RetireUnsent(session);
        if (deletingSession == session)
        {
            if (ReferencesSession(session) || sessions?.Records.Any(row => row.Authority.SessionId == session) == true)
            { RemoveDeletedRow(session); }
        }
        else
        {
            sessions = null;
            ClearSelection();
        }
        RequestListReload();
        if (selected is null) { Detail = SessionDispositionPreview.Scope; }
        status = string.Empty;
        await ReplaceDeletedActiveChatAsync(preview.Session.Authority, control, origin, cancellation.Token);
        return true;
    }

    private void RemoveDeletedRow(HostId<SessionIdentity> session)
    {
        if (HasContentSearch) { ClearContentSearch(); }
        if (listSearchMode) { LeaveListSearch(); }
        else { InvalidateListSearch(); }
        if (sessions is { } page)
        { sessions = new(page.Records.RemoveAll(row => row.Authority.SessionId == session), page.Next); }
        if (ReferencesSession(session))
        {
            ClearSelection();
            historySessionId = string.Empty;
        }
        attentionRead++;
        if (unseenOutputs.ContainsKey(session))
        {
            visibilityRevision++;
            var remaining = new Dictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>(unseenOutputs);
            remaining.Remove(session);
            unseenOutputs = remaining;
        }
        attentionItems = [.. attentionItems.Where(item => item.Target.Authority.SessionId != session)];
        attention.Remove(session);
        attentionNames.Remove(session);
        Notify();
    }

    public Task RefreshAsync() => RunAsync(async () =>
    {
        ClearContentSearch();
        contentSearchUsed = false;
        LeaveListSearch();
        ObserveListChanges();
        var retained = selected?.Authority.SessionId;
        var page = await service.ReadListAsync(null, 25, lifetime.Token);
        await RefreshAttentionAsync();
        if (closed || !access.CanInspect) { throw new OperationCanceledException("Private presentation closed."); }
        sessions = page;
        listPageAfter = null;
        if (retained is { } id && Sessions.Any(record => record.Authority.SessionId == id))
        {
            await RefreshSelectedWorkAsync();
        }
        else if (await ProtectComposerAsync()) { ClearSelection(); }
        status = string.Empty;
    });

    public Task NextAsync() => RunAsync(async () =>
    {
        if (!await ProtectComposerAsync()) { return; }
        if (listSearchMode) { throw new InvalidOperationException("Use Next page or Refresh the ordinary list."); }
        var after = sessions?.Next ?? throw new InvalidOperationException("Open the list before requesting a next page.");
        var page = await service.ReadListAsync(after, 25, lifetime.Token);
        if (closed || !access.CanInspect) { throw new OperationCanceledException("Private presentation closed."); }
        sessions = page;
        listPageAfter = after;
        ClearSelection();
        status = string.Empty;
    });

    public Task SelectAsync(SessionWorkspaceEntry? record, Func<bool>? admitted = null,
        RequestOrigin origin = RequestOrigin.LocalUi, IEnumerable<ActivityLink>? activityLinks = null)
    {
        if (notifying) { return Task.CompletedTask; }
        if (protectingComposer) { Notify(); return Task.CompletedTask; }
        if (record == selected) { return Task.CompletedTask; }
        if (busy)
        {
            if (record is not null && record.Authority.SessionId != selected?.Authority.SessionId) { selectionEpoch++; }
            return Task.CompletedTask;
        }
        return RunAsync(async () =>
        {
            var candidate = record is null ? null : Sessions.FirstOrDefault(row => row == record)
                ?? throw new InvalidOperationException("Select an existing record from this page.");
            var source = sessions;
            var sourceEpoch = listSearchEpoch;
            var admission = access.ControlRevision;
            if (!await ProtectComposerAsync()) { return; }
            if (closed || !access.CanInspect || admission != access.ControlRevision || admitted?.Invoke() == false
                || sourceEpoch != listSearchEpoch || !ReferenceEquals(source, sessions)
                || candidate is not null && !Sessions.Any(row => ReferenceEquals(row, candidate)))
            { throw new OperationCanceledException("The exact session row or source changed during navigation review."); }
            await ReadSelectedAsync(candidate);
            if (admitted?.Invoke() == false || admission != access.ControlRevision)
            { throw new OperationCanceledException("The original navigation admission changed."); }
        }, origin: origin, activityLinks: activityLinks);
    }

    internal Task SelectExactAsync(HostId<SessionIdentity> session, Func<bool> admitted, CancellationToken token,
        SessionWorkspaceEntry? expected = null) =>
        RunAsync(async () =>
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
            if (!admitted()) { throw new OperationCanceledException("The overview source changed."); }
            if (!await ProtectComposerAsync()) { return; }
            var page = await service.SearchListAsync(SessionListSearchKind.ExactId, SessionListFilter.All,
                session.Value.ToString("D"), null, 1, cancellation.Token);
            var record = page.Records.Single();
            var observedAdmission = access.ControlRevision;
            var snapshot = await service.ReadWorkAsync(session, cancellation.Token);
            var observedQuestions = await service.ReadQuestionsAsync(session, null, 25, cancellation.Token);
            var observedTasks = await service.ReadTasksAsync(session, null, 25, cancellation.Token);
            var observedRetention = await service.ReadRetentionAsync(session, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (!admitted() || expected is not null && record != expected
                || snapshot.Session != record || observedRetention.Generation != record.Authority.Generation)
            {
                throw new OperationCanceledException("The overview source, exact metadata or generation changed.");
            }
            if (!HasContentSearch) { LeaveListSearch(); }
            ClearSelection();
            if (!HasContentSearch)
            {
                sessionFilter = SessionListFilter.All;
                sessions = new(page.Records, null);
            }
            selected = record;
            if (!HasContentSearch) { RequestListReload(); }
            nameDraft = record.Metadata?.Name.Value ?? string.Empty;
            historySessionId = session.Value.ToString("D");
            questions = observedQuestions;
            tasks = observedTasks;
            retentionSubject = session;
            retentionObservation = observedRetention;
            ApplyWork(snapshot, observedAdmission);
            await ReadSelectedPermissionAsync();
            Render();
            status = string.Empty;
            // Navigation cannot renew an inspected task cancellation target, even when a question wait was observed.
            inspectedTask = null;
            selectedTask = null;
            selectedQueueEntry = null;
            selectedWork = null;
            OnPropertyChanged(nameof(SessionFilter));
        }, activitySession: session);

    private async Task ReadSelectedAsync(SessionWorkspaceEntry? record)
    {
        ClearSelection();
        selected = record;
        if (record is null) { return; }
        if (record.Authority.IsActive) { automaticChatCreationSuppressed = false; }
        nameDraft = record.Metadata?.Name.Value ?? string.Empty;
        historySessionId = record.Authority.SessionId.Value.ToString("D");
        questions = await service.ReadQuestionsAsync(record.Authority.SessionId, null, 25, lifetime.Token);
        tasks = await service.ReadTasksAsync(record.Authority.SessionId, null, 25, lifetime.Token);
        await RefreshSelectedWorkAsync();
        await ReadSelectedRetentionAsync();
        await ReadSelectedPermissionAsync();
        Render();
        status = string.Empty;
    }

    public Task NextQuestionsAsync() => RunAsync(async () =>
    {
        questions = await service.ReadQuestionsAsync(RequireSelected().Authority.SessionId,
            questions?.Next ?? throw new InvalidOperationException("No next question page."), 25, lifetime.Token);
        Render();
    });

    public Task NextTasksAsync() => RunAsync(async () =>
    {
        tasks = await service.ReadTasksAsync(RequireSelected().Authority.SessionId,
            tasks?.Next ?? throw new InvalidOperationException("No next task page."), 25, lifetime.Token);
        Render();
    });

    public Task ReadEvidenceAsync(bool next = false) => RunAsync(async () =>
    {
        evidencePage = await evidence.QueryAsync(new() { SessionId = RequireSelected().Authority.SessionId },
            next ? evidencePage?.Cursor ?? throw new InvalidOperationException("No next evidence page.") : null, lifetime.Token);
        Render();
    });

    public Task ChangeLifecycleAsync(bool active) => ChangeLifecycleAsync(active, null, selected);

    private Task ChangeLifecycleAsync(bool active, Func<bool>? admitted, SessionWorkspaceEntry? subject,
        SessionConversationService.MarkDoneTarget? running = null) => RunAsync(async () =>
    {
        if (!await ProtectComposerAsync()) { return; }
        var target = subject ?? RequireSelected();
        var wasSelected = selected == target;
        Kora.Core.Authorization.WorkSessionAuthorization changed;
        if (admitted is null)
        {
            changed = await service.ChangeLifecycleAsync(target.Authority.SessionId, target.Authority.Generation, active,
                RequestOrigin.LocalUi, lifetime.Token);
        }
        else
        {
            IDisposable? hold = null;
            if (!active && running is not null)
            {
                ReportNavigationStatus("Stopping this session's requests before marking it done.");
                try { hold = await conversation!.StopForMarkDoneAsync(target, running, admitted, lifetime.Token); }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    Failure(logger, exception.GetType().Name);
                    status = "Couldn't mark this session done. The session changed or some requests may not have stopped. Open that session and choose More session actions > Activity > Check work.";
                    return;
                }
            }
            using var stop = hold;
            if (await SessionChangeBlockerAsync(target, admitted, active ? SessionChange.Restore : SessionChange.MarkDone) is { } reason)
            {
                status = active ? reason : "Couldn't mark this session done. " + reason;
                return;
            }
            var result = await service.ExecuteCommandAsync(new(active ? SessionCommandOperation.Resume : SessionCommandOperation.Done,
                target.Authority.SessionId.Value, target.Authority.Generation.Value), RequestOrigin.LocalUi, admitted, lifetime.Token);
            var committed = result.Sessions.Single();
            changed = new(new(committed.Id), new(committed.Generation), committed.Active);
        }
        AdvanceUnsent(changed);
        if (admitted is not null && listSearchMode) { LeaveListSearch(); }
        if (wasSelected)
        {
            selected = new(changed, target.Metadata);
            questions = await service.ReadQuestionsAsync(changed.SessionId, null, 25, lifetime.Token);
            tasks = await service.ReadTasksAsync(changed.SessionId, null, 25, lifetime.Token);
            await RefreshSelectedWorkAsync();
            evidencePage = null;
            Render();
        }
        if (admitted is not null)
        {
            // Reconcile with the authoritative page before completing the gesture.
            var page = await service.ReadListAsync(listPageAfter, 25, lifetime.Token);
            if (closed || !access.CanInspect) { throw new OperationCanceledException("Private presentation closed."); }
            sessions = KeepOpenSession(page);
        }
        status = string.Empty;
    }, activitySession: subject?.Authority.SessionId, sessionChange: admitted is null ? null
        : active ? SessionChange.Restore : SessionChange.MarkDone);

    public Task CreateAsync() => RunAsync(async () =>
    {
        if (!await ProtectComposerAsync()) { return; }
        var created = await service.CreateAsync(new(nameDraft), RequestOrigin.LocalUi, lifetime.Token);
        sessions = null;
        ClearSelection();
        RequestListReload();
        selected = created;
        nameDraft = created.Metadata!.Name.Value;
        Render();
        status = string.Empty;
    });

    public Task RenameAsync() => RenameAsync(null);

    internal Task RenameAsync(SessionName? name) => RunAsync(async () =>
    {
        var target = RequireSelected();
        var epoch = selectionEpoch;
        var renamed = await service.RenameAsync(target.Authority.SessionId, target.Authority.Generation,
            target.Metadata?.Revision.Value ?? 0, name ?? new(nameDraft), RequestOrigin.LocalUi, lifetime.Token);
        if (closed || selectionEpoch != epoch || selected != target)
        { throw new OperationCanceledException("The original rename presentation was retired; inspect the exact committed receipt."); }
        selected = renamed;
        nameDraft = renamed.Metadata!.Name.Value;
        Render();
        status = string.Empty;
    });

    private SessionWorkspaceEntry RequireSelected() =>
        selected ?? throw new InvalidOperationException("Select the exact subject session first.");

    private void Render()
    {
        var entry = RequireSelected();
        var record = entry.Authority;
        var text = new StringBuilder().Append("Session ").Append(record.SessionId.Value.ToString("D"))
            .Append(record.IsActive ? " | Active" : " | Done").Append(" | generation ").Append(record.Generation.Value)
            .AppendLine().Append("Name: ").AppendLine(entry.Metadata?.Name.Value ?? "Unnamed session (metadata not yet set)")
            .Append("Metadata revision: ").Append(entry.Metadata?.Revision.Value ?? 0).AppendLine()
            .AppendLine("Name is user content, never authority. Work snapshot, history and evidence are separate; no restored context.")
            .AppendLine("Task records (current durable state, not inferred runtime progress):");
        foreach (var task in tasks?.Records ?? [])
        {
            text.Append(task.Request.TaskId.Value.ToString("D")).Append(" | ").Append(task.State)
                .Append(" | revision ").Append(task.Revision.Value).Append(" | origin ").Append(task.Request.Origin).AppendLine();
        }
        text.AppendLine(tasks?.Next is null ? "End of observed task page set." : "More task records available.");
        text.AppendLine("Typed questions (history only; no reply/review controls):");
        foreach (var question in questions?.Records ?? [])
        {
            text.Append(question.Key.QuestionId.Value.ToString("D")).Append(" | ").Append(question.Status)
                .Append(" | revision ").Append(question.Key.Revision.Value).Append(" | generation ").Append(question.SessionGeneration.Value)
                .Append(" | request ").Append(question.Key.Request.RequestId.Value.ToString("D"))
                .Append(" | task ").Append(question.Key.Request.TaskId.Value.ToString("D"))
                .Append(" | origin ").Append(question.Key.Request.Origin).Append(" | answer channel ").Append(question.AnswerChannel)
                .Append(" | expires ").Append(LocalTimeDisplay.Format(question.ExpiresAt)).AppendLine()
                .Append(question.Spec.Kind).Append(": ").AppendLine(question.Spec.Text);
            foreach (var option in question.Spec.Options) { text.Append(option.Id).Append(": ").AppendLine(option.Label); }
            foreach (var field in question.Spec.Fields)
            {
                text.Append(field.Label).Append(" | required ").Append(field.Kind)
                    .Append(" | text maximum ").Append(field.MaximumLength).Append(" / ").Append(field.MaximumUtf8Bytes).AppendLine(" UTF-8 bytes");
                foreach (var option in field.Options) { text.Append(option.Id).Append(": ").AppendLine(option.Label); }
            }
            if (question.Draft is { } draft)
            {
                text.Append("Recorded draft/answer: ").AppendJoin(", ", draft.Choices).Append(' ').AppendLine(draft.Text);
                foreach (var field in draft.Fields)
                { text.Append(field.FieldId).Append(": ").Append(field.Text).AppendLine(field.Choice); }
            }
            if (question.Proposal is { } proposal) { text.Append("Exact proposal: ").Append(proposal.ProposalId.Value.ToString("D")).AppendLine(); }
        }
        text.AppendLine(questions?.Next is null ? "End of observed question page set." : "More questions available.");
        text.AppendLine("Evidence is a separate diagnostic/audit projection, never authoritative approval or conversation.");
        if (evidencePage is { } page)
        {
            text.Append(page.Status).AppendLine().AppendLine(Encoding.UTF8.GetString(DurableEvidenceQuery.Serialize(page)));
        }
        else { text.AppendLine("Records not loaded yet. Choose Show selected records."); }
        text.AppendLine(DurableVersionQuery.StorageDisclosure);
        Detail = text.ToString();
    }

    private async Task RunAsync(Func<Task> operation, bool passive = false,
        HostId<SessionIdentity>? activitySession = null, bool routineNoticeControl = false,
        bool dispatchControl = false, RequestOrigin origin = RequestOrigin.LocalUi,
        IEnumerable<ActivityLink>? activityLinks = null, Func<ListReloadTrigger?>? recoveryTrigger = null,
        bool creatingChat = false, SessionChange? sessionChange = null,
        [System.Runtime.CompilerServices.CallerMemberName] string caller = "")
    {
        if (busy && !(passive && conversationBusy) || closed || passive && !CanStartPassiveObservation
            || routineNoticeControl && changingRoutineQuiet || dispatchControl && changingQueueControl) { return; }
        var subject = selected?.Authority.SessionId;
        var epoch = selectionEpoch;
        var originalControl = creatingChat || sessionChange is not null ? access.ControlRevision : 0;
        var clearedPresentation = false;
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), activitySession ?? viewer.SessionId,
            viewer.TaskId, origin), HostActivityLayer.Desktop, HostOperation.Request, activityLinks);
        ListReloadTrigger RecoveryTrigger()
        {
            var original = ListReloadTrigger.Capture(origin);
            return recoveryTrigger?.Invoke() is { } trigger
                ? new(trigger.Origin, [.. trigger.Links.Concat(original.Links).DistinctBy(link => link.Context)])
                : original;
        }
        if (dispatchControl) { changingQueueControl = true; NotifyQueue(); }
        else if (routineNoticeControl) { changingRoutineQuiet = true; NotifyLocalEvents(); }
        else if (passive)
        {
            refreshingWork = true;
            passiveObservationIdle = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        else
        {
            busy = true;
            preparingRowDelete = sessionChange == SessionChange.ReviewRowDelete;
            if (sessionChange is SessionChange.MarkDone or SessionChange.ReviewRowDelete or SessionChange.Delete
                && activitySession != subject)
            { changingOtherRow = activitySession; }
            if (sessionChange == SessionChange.Delete && access.CanInspect)
            {
                if (sidebarSessionList || rowDeleteTarget is not null) { deletingSession = activitySession; }
                status = "Deleting session…";
            }
            Notify();
        }
        var failureStage = SessionFailureStage.Admission;
        var failureReason = SessionFailureReason.Unknown;
        try
        {
            if (!access.CanInspect)
            {
                failureReason = SessionFailureReason.PrivateAccessUnavailable;
                throw new InvalidOperationException("Private desktop ownership is unavailable.");
            }
            failureStage = SessionFailureStage.Operation;
            await operation();
            failureStage = SessionFailureStage.Presentation;
            if (closed || !access.CanInspect) { throw new OperationCanceledException("Private presentation closed."); }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (creatingChat && exception is not OutOfMemoryException && !closed
            && access.CanInspect && originalControl == access.ControlRevision && epoch == selectionEpoch
            && subject == selected?.Authority.SessionId)
        {
            // A commit may have succeeded even though its terminal receipt failed. Don't navigate or retry.
            OperationFailure(logger, SessionOperation.CreateConversation, failureStage, failureReason, exception.GetType().Name);
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            status = $"{AssistantNameDisplay.Current.Name} couldn't confirm the new session. Check the session list before starting another one.";
        }
        catch (Exception exception) when (sessionChange == SessionChange.Delete && confirmingRowDelete
            && deletingSession == subject && selected is null && exception is not OutOfMemoryException
            && !closed && access.CanInspect && access.ControlRevision == originalControl)
        {
            // The target was already withdrawn. A late error cannot justify discarding the other sessions.
            Failure(logger, exception.GetType().Name);
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            RequestListReload(RecoveryTrigger());
            status = "Couldn't confirm whether the session was deleted. Check the session list before trying again.";
        }
        catch (Exception exception) when (sessionChange is not null && changingOtherRow is { } other
            && exception is not OutOfMemoryException && !closed && access.CanInspect && access.ControlRevision == originalControl
            && selected?.Authority.SessionId == subject)
        {
            if (sessionChange == SessionChange.MarkDone)
            { OperationFailure(logger, SessionOperation.ChangeLifecycle, failureStage, failureReason, exception.GetType().Name); }
            else { Failure(logger, exception.GetType().Name); }
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            ClearDispositionPreview();
            // A failed terminal receipt does not imply rollback. Don't offer another action on the old generation.
            if (sessionChange != SessionChange.ReviewRowDelete && sessions is { } page)
            { sessions = new(page.Records.RemoveAll(row => row.Authority.SessionId == other), page.Next); }
            RequestListReload(RecoveryTrigger());
            status = sessionChange switch
            {
                SessionChange.Delete => "Couldn't confirm whether the session was deleted. Check the session list before trying again.",
                SessionChange.ReviewRowDelete => "Couldn't open the delete review. Check the session list and choose Delete session again.",
                _ => "Couldn't confirm whether that session was marked done. Check the Active and Done lists before trying again.",
            };
        }
        catch (OperationCanceledException)
        {
            if (closed)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
            }
            else if (dispatchControl && !closed && access.CanInspect
                && (selected?.Authority.SessionId != subject || selectionEpoch != epoch))
            {
                activity.Complete(HostOperationOutcome.Cancelled);
            }
            else if (dispatchControl && !closed && access.CanInspect)
            {
                queueSnapshot = null;
                status = $"{AssistantNameDisplay.Current.Name} isn't sure whether the queue change was made. Refresh the session to check before trying again.";
            }
            else if (routineNoticeControl && !closed && access.CanInspect)
            {
                ClearLocalEvents();
                status = $"{AssistantNameDisplay.Current.Name} isn't sure whether the quiet notices setting changed. Refresh the session to check before trying again.";
            }
            else if (!passive || closed || !access.CanInspect
                || !busy && selected?.Authority.SessionId == subject && selectionEpoch == epoch)
            {
                sessions = null;
                RevokeListSearchPresentation();
                conversationSourceHeld = true;
                ClearSelection();
                clearedPresentation = true;
                RequestListReload(RecoveryTrigger());
                status = $"That stopped before it finished, and {AssistantNameDisplay.Current.Name} isn't sure whether anything changed. Check the session before trying again.";
            }
            else { status = "That stopped because you chose a different session. Try again if you still need it."; }
            activity.Complete(HostOperationOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (closed)
            {
                activity.Complete(HostOperationOutcome.Failed);
            }
            else if (dispatchControl && !closed && access.CanInspect
                && (selected?.Authority.SessionId != subject || selectionEpoch != epoch))
            {
                activity.Complete(HostOperationOutcome.Failed);
            }
            else if (dispatchControl && !closed && access.CanInspect)
            {
                queueSnapshot = null;
                status = $"{AssistantNameDisplay.Current.Name} couldn't change the queue, and isn't sure of its current state. Refresh the session to check before trying again.";
            }
            else if (routineNoticeControl)
            {
                ClearLocalEvents();
                eventUnavailable = $"{AssistantNameDisplay.Current.Name} couldn't change the quiet notices setting. Refresh the session to see the current setting, then try again.";
                status = eventUnavailable;
            }
            else if (!passive || !busy && selected?.Authority.SessionId == subject)
            {
                sessions = null;
                RevokeListSearchPresentation();
                conversationSourceHeld = true;
                ClearSelection();
                clearedPresentation = true;
                RequestListReload(RecoveryTrigger());
                status = sessionChange == SessionChange.Delete && access.CanInspect
                    ? "Couldn't confirm whether the session was deleted. Check the session list before trying again."
                    : SessionListReadFailure;
            }
            var operationKind = FailureOperation(caller);
            if (operationKind == SessionOperation.Unknown) { Failure(logger, exception.GetType().Name); }
            else { OperationFailure(logger, operationKind, failureStage, failureReason, exception.GetType().Name); }
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            if (sessionChange == SessionChange.ReviewRowDelete) { preparingRowDelete = false; }
            if (sessionChange is not null) { changingOtherRow = null; }
            if (sessionChange == SessionChange.Delete) { deletingSession = null; }
            if (closed)
            {
                if (dispatchControl) { changingQueueControl = false; }
                else if (routineNoticeControl) { changingRoutineQuiet = false; }
                else if (passive) { refreshingWork = false; }
                else { busy = false; }
            }
            else if (dispatchControl)
            {
                changingQueueControl = false;
                NotifyQueue();
                NotifyWork();
                NotifyManagementAnswer();
                NotifyLocalEvents();
                OnPropertyChanged(nameof(Status));
                OnPropertyChanged(nameof(Detail));
            }
            else if (routineNoticeControl)
            {
                changingRoutineQuiet = false;
                NotifyLocalEvents();
                OnPropertyChanged(nameof(Status));
            }
            else if (passive)
            {
                refreshingWork = false;
                if (clearedPresentation) { Notify(); }
                NotifyWork();
                NotifyQueue();
                NotifyLocalEvents();
                OnPropertyChanged(nameof(CanInspectTask));
                OnPropertyChanged(nameof(CanCancelTask));
                OnPropertyChanged(nameof(Status));
                OnPropertyChanged(nameof(Detail));
                NotifyHistory();
            }
            else { busy = false; Notify(); }
            if (listReloadPending && !closed) { Avalonia.Threading.Dispatcher.UIThread.Post(StartListReload); }
            if (passive && !dispatchControl && !routineNoticeControl && passiveObservationIdle is { } idle)
            {
                passiveObservationIdle = null;
                idle.TrySetResult();
            }
            if (closed && !busy && !refreshingWork && !changingRoutineQuiet && !changingQueueControl && !changingConversationNotice) { lifetime.Dispose(); }
        }
        if (!passive && !dispatchControl && !routineNoticeControl && !creatingChat
            && !(sessionChange == SessionChange.Delete && listReloadPending))
        { await SelectChatWhenClearedAsync(RecoveryTrigger()); }
    }

    private void ClearSelection()
    {
        newChatDetails = null;
        selectedAttention = null;
        attentionText = string.Empty;
        ClearMetrics();
        ClearRemainingWork();
        CancelStopAndDeleteReview();
        ClearSessionPermission();
        ClearEvidenceDetails();
        ClearConversation();
        ClearProviderReview();
        attachments?.Close();
        knowledgeSources?.Close();
        if (selected is { } previous) { memories?.ClearSessionDrafts(previous.Authority.SessionId); }
        ClearMemories();
        ClearLocalEvents();
        ClearRetention();
        selectionEpoch++;
        workSnapshot = null;
        presentingWork = true;
        try { workRecords.Clear(); }
        finally { presentingWork = false; }
        selectedWork = null;
        queueSnapshot = null;
        selectedQueueEntry = null;
        queueCancelReview = null;
        queueCancellationAdmission = static () => true;
        pendingCancellationSelection = [];
        pendingCancellationEpoch++;
        OnPropertyChanged(nameof(PendingCancellationEntries));
        ClearDispositionPreview();
        selected = null;
        selectedTask = null;
        inspectedTask = null;
        questions = null;
        tasks = null;
        evidencePage = null;
        history = null;
        ClearHistorySearch();
        selectedHistory = null;
        Detail = string.Empty;
        nameDraft = string.Empty;
    }

    public void Close()
    {
        if (closed) { return; }
        closed = true;
        StopObservingListChanges();
        service.SessionPermissionChanged -= OnSessionPermissionChanged;
        if (detailPresentation is not null) { detailPresentation.Changed -= OnDetailPresentationChanged; }
        ReleasePins();
        ReleaseSuggestions();
        CloseContentSearch();
        detailSelections.Clear();
        ClearUnsent();
        composerBody = string.Empty;
        RevokeListSearchPresentation();
        lifetime.Cancel();
        if (!busy && !protectingComposer && !refreshingWork && !changingRoutineQuiet && !changingQueueControl && !changingConversationNotice) { lifetime.Dispose(); }
        sessions = null;
        attention.Clear();
        RetireOutputVisibility();
        attentionItems = [];
        digestText = string.Empty;
        ClearSelection();
        status = "Sessions closed. Anything already in progress may still have finished.";
        Notify();
    }

    private void Notify() => Notify(conversation: true);

    // A passive list reload leaves the open conversation as it is, so it isn't presented again under the reload.
    private void Notify(bool conversation)
    {
        notifying = true;
        try
        {
            NotifyStopAndDelete();
            NotifyWork();
            if (conversation) { NotifyConversation(); }
            NotifyManagementAnswer();
            NotifyProviderReview();
            NotifySessionPermission();
            NotifyRetention();
            NotifyMemories();
            NotifyQueue();
            NotifyListSearch();
            NotifyContentSearch();
            NotifyAttention();
            OnPropertyChanged(nameof(Sessions));
            OnPropertyChanged(nameof(SelectedSessionRecord));
            OnPropertyChanged(nameof(SelectedListSession));
            OnPropertyChanged(nameof(InteractionTarget));
            OnPropertyChanged(nameof(TaskRecords));
            OnPropertyChanged(nameof(CanInspectTask));
            OnPropertyChanged(nameof(CanCancelTask));
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(Detail));
            OnPropertyChanged(nameof(NameDraft));
            OnPropertyChanged(nameof(CanCreate));
            OnPropertyChanged(nameof(CanRename));
            OnPropertyChanged(nameof(CanPreviewDisposition));
            OnPropertyChanged(nameof(CanConfirmDisposition));
            OnPropertyChanged(nameof(CanRead));
            OnPropertyChanged(nameof(SessionRowsEnabled));
            OnPropertyChanged(nameof(HasNextSessionsPage));
            OnPropertyChanged(nameof(CanNext));
            OnPropertyChanged(nameof(CanNextQuestions));
            OnPropertyChanged(nameof(CanNextTasks));
            OnPropertyChanged(nameof(CanEvidence));
            OnPropertyChanged(nameof(CanNextEvidence));
            OnPropertyChanged(nameof(CanControlSessionRows));
            OnPropertyChanged(nameof(CanInspectConversationPermissions));
            OnPropertyChanged(nameof(CanDone));
            OnPropertyChanged(nameof(CanResume));
            NotifySessionLifecycle();
            NotifyHistory();
        }
        finally
        {
            notifying = false;
            SignalForegroundSettled();
        }
    }

    private void NotifyHistory()
    {
        var previous = notifying;
        notifying = true;
        try
        {
            OnPropertyChanged(nameof(HistorySessionId));
            OnPropertyChanged(nameof(CanHistory));
            OnPropertyChanged(nameof(CanNextHistory));
            OnPropertyChanged(nameof(HistoryRecords));
            OnPropertyChanged(nameof(SelectedHistoryRecord));
            OnPropertyChanged(nameof(CanOpenHistoryDetail));
            OnPropertyChanged(nameof(CanAttachFile));
            OnPropertyChanged(nameof(CanInspectAttachment));
            NotifyHistorySearch();
            OnPropertyChanged(nameof(ActivityPrompt));
        }
        finally { notifying = previous; }
    }
}