using System.Globalization;
using System.Text.Json;

using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Diagnostics;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private LocalEventSnapshot? eventSnapshot;
    private LocalEventView? selectedEvent;
    private LocalEventFilter eventFilter = new();
    private long eventFilterEpoch;
    private string? LocalEventFilterDigest => eventFilter.IsValid ? eventFilter.Digest : null;
    private long eventSelectionEpoch;
    private bool eventDetailPresented;
    private Kora.Core.Authorization.WorkSessionAuthorization? eventAuthority;
    private bool presentingEvents;
    private long eventChoiceEpoch;
    private bool changingRoutineQuiet;
    private volatile bool routineSurfaceOpen;
    private bool managementNoticesOpen;
    private bool chatNoticesOpen;
    private long routineSurfaceRevision;
    private string eventUnavailable = "Notices aren't available right now.";
    private bool EventSourceCurrent => !closed && access.CanInspect && access.CanControl
        && eventSnapshot is { } snapshot && localEvents?.IsCurrent(snapshot) == true
        && selected?.Authority == eventAuthority && selectionEpoch == eventSelectionEpoch;
    public IReadOnlyList<LocalEventView> LocalEvents => EventSourceCurrent
        ? [.. eventSnapshot!.Events.Where(eventFilter.Matches)] : [];
    public LocalEventView? SelectedLocalEvent => EventSourceCurrent ? selectedEvent : null;
    public bool CanFilterLocalEvents => !closed && access.CanInspect && access.CanControl
        && selected is not null && localEvents is { IsAvailable: true };
    public LocalEventCategory? LocalEventCategoryFilter
    {
        get => eventFilter.Category;
        set
        {
            if (presentingEvents || !CanFilterLocalEvents || value == eventFilter.Category) { return; }
            eventFilter = eventFilter with { Category = value };
            ChangeLocalEventFilters();
        }
    }
    public LocalEventReason? LocalEventReasonFilter
    {
        get => eventFilter.Reason;
        set
        {
            if (presentingEvents || !CanFilterLocalEvents || value == eventFilter.Reason) { return; }
            eventFilter = eventFilter with { Reason = value };
            ChangeLocalEventFilters();
        }
    }
    public IReadOnlyList<LocalEventFilterOption<LocalEventCategory>> LocalEventCategoryFilters { get; } =
        [new(null), .. Enum.GetValues<LocalEventCategory>().Select(value => new LocalEventFilterOption<LocalEventCategory>(value))];
    public IReadOnlyList<LocalEventFilterOption<LocalEventReason>> LocalEventReasonFilters { get; } =
        [new(null), .. Enum.GetValues<LocalEventReason>().Select(value => new LocalEventFilterOption<LocalEventReason>(value))];
    public LocalEventFilterOption<LocalEventCategory> LocalEventCategoryChoice
    {
        get => LocalEventCategoryFilters.FirstOrDefault(option => option.Value == eventFilter.Category) ?? new(eventFilter.Category);
        set { if (value is not null) { LocalEventCategoryFilter = value.Value; } }
    }
    public LocalEventFilterOption<LocalEventReason> LocalEventReasonChoice
    {
        get => LocalEventReasonFilters.FirstOrDefault(option => option.Value == eventFilter.Reason) ?? new(eventFilter.Reason);
        set { if (value is not null) { LocalEventReasonFilter = value.Value; } }
    }
    public string LocalEventFilterStatus => !eventFilter.IsValid
        ? $"{AssistantNameDisplay.Current.Name} doesn't recognise that filter. Clear the filters to see notices."
        : !EventSourceCurrent ? "Notices haven't loaded. Refresh the session to see them."
        : LocalEvents.Count.ToString(CultureInfo.InvariantCulture) + " of "
            + eventSnapshot!.Events.Count.ToString(CultureInfo.InvariantCulture)
            + " notices match the filters. "
            + (LocalEvents.Count == 0 ? "None match. " : string.Empty)
            + "Select a notice to review, dismiss or defer it.";

    public void ClearLocalEventFilters()
    {
        if (presentingEvents || !CanFilterLocalEvents) { return; }
        eventFilter = new();
        ChangeLocalEventFilters();
    }

    private void ChangeLocalEventFilters()
    {
        RetireLocalEventSelection();
        eventFilterEpoch++;
        NotifyLocalEvents();
    }

    private void RetireLocalEventSelection()
    {
        reviewedConversationNotice = null;
        selectedEvent = null;
        if (eventDetailPresented)
        {
            eventDetailPresented = false;
            Detail = string.Empty;
            OnPropertyChanged(nameof(Detail));
        }
    }

    internal sealed record LocalEventFilterOption<T>(T? Value, string AnyLabel = "All") where T : struct, Enum
    {
        public override string ToString() => Value?.ToString() ?? AnyLabel;
    }
    public string RoutineQuietStatus => localEvents is { } broker
        ? "Quiet routine notices: " + (broker.RoutineQuiet.Enabled ? "On" : "Off")
            + (broker.IsAvailable ? string.Empty : $" ({AssistantNameDisplay.Current.Name} can't check this right now; refresh to try again)")
            + $". Hides routine work and maintenance notices until you turn it off or {AssistantNameDisplay.Current.Name} restarts. "
            + "Failures, questions and anything that needs you still show."
        : "Quiet routine notices aren't available right now.";
    public bool CanChangeRoutineQuiet => routineSurfaceOpen && !changingRoutineQuiet && CanRead && access.CanControl
        && selected is not null && localEvents is { IsAvailable: true };

    internal void SetRoutineQuietSurfaceOpen(bool visible)
    {
        managementNoticesOpen = visible;
        UpdateNoticeSurface();
    }

    internal void SetChatNoticeSurfaceOpen(bool visible)
    {
        chatNoticesOpen = visible;
        UpdateNoticeSurface();
    }

    private void UpdateNoticeSurface()
    {
        var visible = managementNoticesOpen || chatNoticesOpen;
        if (closed || routineSurfaceOpen == visible) { return; }
        routineSurfaceOpen = visible;
        Interlocked.Increment(ref routineSurfaceRevision);
        if (!visible) { ClearLocalEvents(); }
        else { NotifyLocalEvents(); }
    }

    public sealed record ChatNotice(LocalEventView Source)
    {
        public bool HasQuestion => Source.Event.Source == LocalEventSource.ConversationQuestion;
        public bool HasAnswer => Source.Event.Source == LocalEventSource.ConversationTask && Source.Event.Type == LocalEventType.Completed;
        public string Summary => Source.Event.Source is not (LocalEventSource.ConversationTask or LocalEventSource.ConversationQuestion)
            ? Source.Event.Summary : Source.Event.Type switch
        {
            LocalEventType.Completed => "Your answer is ready.",
            LocalEventType.Failed => "This request didn't produce an answer. Choose Read activity to check what happened.",
            LocalEventType.Unknown => "The outcome is uncertain. Choose Check work before sending again.",
            _ => HasQuestion ? "A question is waiting for you. Opening it doesn't answer it."
                : "A request is waiting for your answer. Check the original question in Chat.",
        };
    }

    public IReadOnlyList<ChatNotice> ChatNotices => !chatNoticesOpen ? [] :
        [.. LocalEvents.Where(row => row.Reason is LocalEventReason.Eligible or LocalEventReason.PresentedNoReplay
            or LocalEventReason.CategoryLimit or LocalEventReason.Capacity)
            .Select(row => new ChatNotice(row))];
    public string RoutineNoticeChoice => localEvents?.RoutineQuiet.Enabled == true
        ? "Unmute routine notices" : "Mute routine notices until exit";
    internal Task ToggleRoutineNoticesAsync() => ChangeRoutineQuietAsync(localEvents?.RoutineQuiet.Enabled != true);
    public string LocalEventStatus => EventSourceCurrent && eventSnapshot is { } snapshot
        ? (snapshot.Omitted == 0 && snapshot.RoutineSuppressed == 0 ? string.Empty
            : "Notices not shown: " + snapshot.Omitted.ToString(CultureInfo.InvariantCulture) + ", including "
                + snapshot.RoutineOmitted.ToString(CultureInfo.InvariantCulture) + " hidden by quiet routine notices. "
                + "New routine notices held back: " + snapshot.RoutineSuppressed.ToString(CultureInfo.InvariantCulture) + ".")
        : eventSnapshot is not null ? "Notices changed. Refresh the session to see them." : eventUnavailable;
    public bool CanControlLocalEvent => !changingConversationNotice && (!busy || conversationBusy)
        && EventSourceCurrent && selectedEvent is not null
        && LocalEvents.Contains(selectedEvent);

    public void SelectLocalEvent(LocalEventView? record)
    {
        if (closed || presentingEvents || !EventSourceCurrent || record is not null && !LocalEvents.Contains(record)) { return; }
        RetireLocalEventSelection();
        selectedEvent = record;
        eventFilterEpoch++;
        OnPropertyChanged(nameof(SelectedLocalEvent));
        OnPropertyChanged(nameof(CanControlLocalEvent));
        OnPropertyChanged(nameof(CanReadExactNoticeResult));
        OnPropertyChanged(nameof(CanAnswerConversationNotice));
        OnPropertyChanged(nameof(CanRefreshWork));
    }

    private async Task RefreshLocalEventsAsync(HostId<SessionIdentity> session, long epoch, long choiceEpoch)
    {
        if (localEvents is null || closed || eventChoiceEpoch != choiceEpoch) { return; }
        var filterEpoch = eventFilterEpoch;
        var filterDigest = LocalEventFilterDigest;
        if (!access.CanControl)
        {
            ClearLocalEvents();
            return;
        }
        LocalEventSnapshot observed;
        try
        {
            // The retained source lease is independent of filters; only this pending publication binds their identity.
            observed = await localEvents.ObserveAsync(session,
                () => !closed && selectionEpoch == epoch && eventChoiceEpoch == choiceEpoch
                    && selected?.Authority.SessionId == session, lifetime.Token);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or OperationCanceledException)
        {
            if (closed || selectionEpoch != epoch || eventChoiceEpoch != choiceEpoch || selected?.Authority.SessionId != session) { return; }
            ClearLocalEvents();
            eventUnavailable = "Notices aren't available right now. The session's work is still shown.";
            NotifyLocalEvents();
            return;
        }
        if (closed || selectionEpoch != epoch || eventChoiceEpoch != choiceEpoch || eventFilterEpoch != filterEpoch
            || !string.Equals(LocalEventFilterDigest, filterDigest, StringComparison.Ordinal)
            || selected?.Authority.SessionId != session || !localEvents.IsCurrent(observed)) { return; }
        eventSnapshot = observed;
        eventAuthority = selected.Authority;
        eventSelectionEpoch = epoch;
        selectedEvent = null;
        NotifyLocalEvents();
        if (completionVoiceHost is { } speech)
        {
            await speech.DeliverCompletionNoticesAsync(observed,
                () => EventSourceCurrent && routineSurfaceOpen && selectionEpoch == epoch && eventChoiceEpoch == choiceEpoch,
                lifetime.Token);
            NotifyLocalEvents();
        }
    }

    public Task ReviewLocalEventAsync() => RunLocalEventAsync(LocalEventOperation.Review);
    public Task DismissLocalEventAsync() => RunLocalEventAsync(LocalEventOperation.Dismiss);
    public Task DeferLocalEventAsync() => RunLocalEventAsync(LocalEventOperation.Defer);

    public Task QuietRoutineNoticesAsync() => ChangeRoutineQuietAsync(true);
    public Task ClearRoutineQuietAsync() => ChangeRoutineQuietAsync(false);

    private Task ChangeRoutineQuietAsync(bool enabled)
    {
        var session = selected?.Authority.SessionId;
        var originalAllowed = !HostActivity.HasScope || HostActivity.Current is { } original
            && original.Request.Origin == RequestOrigin.LocalUi && !original.Activity!.IsStopped;
        return RunAsync(async () =>
        {
            if (!originalAllowed) { throw new InvalidOperationException("Quiet control cannot relabel model/system/voice or completed ambient input as native user input."); }
            var target = RequireSelected();
            var broker = localEvents ?? throw new InvalidOperationException("The local broker is unavailable.");
            if (!routineSurfaceOpen) { throw new InvalidOperationException("Run-only quiet control requires the already-open native Sessions surface."); }
            var epoch = selectionEpoch;
            var choice = broker.RoutineQuiet;
            var surfaceRevision = Volatile.Read(ref routineSurfaceRevision);
            ClearLocalEvents();
            var choiceEpoch = ++eventChoiceEpoch;
            await broker.ChangeRoutineQuietNativeAsync(target.Authority.SessionId, enabled, choice.Revision,
                () => !closed && routineSurfaceOpen && Volatile.Read(ref routineSurfaceRevision) == surfaceRevision
                    && access.CanControl && selectionEpoch == epoch && eventChoiceEpoch == choiceEpoch
                    && selected?.Authority == target.Authority, lifetime.Token);
            await RefreshLocalEventsAsync(target.Authority.SessionId, epoch, choiceEpoch);
            status = string.Empty;
            NotifyLocalEvents();
        }, activitySession: session, routineNoticeControl: true);
    }

    private Task RunLocalEventAsync(LocalEventOperation operation) => RunConversationNoticeAsync(async () =>
    {
        var target = SelectedLocalEvent ?? throw new InvalidOperationException("Select an exact current host event.");
        if (!LocalEvents.Contains(target)) { throw new InvalidOperationException("Select an exact visible host event under the current filters."); }
        Detail = string.Empty;
        eventDetailPresented = true;
        OnPropertyChanged(nameof(Detail));
        var epoch = selectionEpoch;
        var filterEpoch = eventFilterEpoch;
        var filterDigest = LocalEventFilterDigest;
        var result = await (localEvents ?? throw new InvalidOperationException("The local broker is unavailable."))
            .ExecuteNativeAsync(new(operation, target.Event.Id, target.Event.Revision),
                () => !closed && selectionEpoch == epoch && eventFilterEpoch == filterEpoch
                    && string.Equals(LocalEventFilterDigest, filterDigest, StringComparison.Ordinal)
                    && EventSourceCurrent && selectedEvent == target
                    && selected?.Authority.SessionId == target.Event.SessionId, lifetime.Token);
        if (!EventSourceCurrent || selectionEpoch != epoch || eventFilterEpoch != filterEpoch || selectedEvent != target
            || !string.Equals(LocalEventFilterDigest, filterDigest, StringComparison.Ordinal))
        {
            throw new OperationCanceledException("Local event presentation changed; no late selection or details are admitted.");
        }
        PresentLocalEventResult(operation, result);
    });

    private void PresentLocalEventResult(LocalEventOperation operation, LocalEventView result)
    {
        if (result.Reason is LocalEventReason.SourceUnavailable or LocalEventReason.AdmissionChanged
            or LocalEventReason.Expired or LocalEventReason.ClockRollback)
        {
            throw new InvalidOperationException("The exact local event source is no longer current: " + result.Reason + ". Refresh and select separately.");
        }
        Detail = result.Event.Source is LocalEventSource.ConversationTask or LocalEventSource.ConversationQuestion
            ? ConversationNoticeDetail(result) : JsonSerializer.Serialize(result);
        eventDetailPresented = true;
        eventSnapshot = eventSnapshot! with { Events = eventSnapshot.Events.Select(item => item.Event.Id == result.Event.Id ? result : item).ToArray() };
        selectedEvent = eventFilter.Matches(result) ? result : null;
        reviewedConversationNotice = operation == LocalEventOperation.Review
            && result.Event.Source == LocalEventSource.ConversationQuestion ? result.Event : null;
        if (selectedEvent is null) { RetireLocalEventSelection(); }
        status = string.Empty;
        NotifyLocalEvents();
    }

    private long ClearLocalEvents()
    {
        var epoch = ++eventChoiceEpoch;
        eventSnapshot = null;
        eventAuthority = null;
        RetireLocalEventSelection();
        NotifyLocalEvents();
        return epoch;
    }

    private void NotifyLocalEvents()
    {
        presentingEvents = true;
        try
        {
            OnPropertyChanged(nameof(LocalEvents));
            OnPropertyChanged(nameof(ChatNotices));
            OnPropertyChanged(nameof(RoutineNoticeChoice));
            OnPropertyChanged(nameof(SelectedLocalEvent));
            OnPropertyChanged(nameof(LocalEventStatus));
            OnPropertyChanged(nameof(LocalEventCategoryFilter));
            OnPropertyChanged(nameof(LocalEventReasonFilter));
            OnPropertyChanged(nameof(LocalEventCategoryChoice));
            OnPropertyChanged(nameof(LocalEventReasonChoice));
            OnPropertyChanged(nameof(LocalEventFilterStatus));
            OnPropertyChanged(nameof(CanFilterLocalEvents));
            OnPropertyChanged(nameof(CanControlLocalEvent));
            OnPropertyChanged(nameof(CanReadExactNoticeResult));
            OnPropertyChanged(nameof(CanAnswerConversationNotice));
            OnPropertyChanged(nameof(RoutineQuietStatus));
            OnPropertyChanged(nameof(CanChangeRoutineQuiet));
            OnPropertyChanged(nameof(CompletionNoticeDisclosure));
            OnPropertyChanged(nameof(SessionNoticeDisclosure));
            OnPropertyChanged(nameof(CompletionNoticeStatus));
            OnPropertyChanged(nameof(CanEnableCompletionNotices));
            OnPropertyChanged(nameof(CanDisableCompletionNotices));
        }
        finally { presentingEvents = false; }
    }
}