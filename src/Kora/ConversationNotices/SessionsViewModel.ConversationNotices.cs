using System.Globalization;

using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Interaction;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Presentation;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private sealed record NoticeResultOrigin(DetailContentReference Reference, Func<bool> Current, Func<bool> Return);
    private NoticeResultOrigin? noticeResultOrigin;
    internal bool IsNoticeResult(AdmittedDetailContent? content) =>
        content is not null && noticeResultOrigin?.Reference == content.Reference;
    internal bool CanReturnToNoticeResult(AdmittedDetailContent? content) =>
        IsNoticeResult(content) && noticeResultOrigin!.Current();
    internal bool ReturnToNoticeResult(AdmittedDetailContent? content) =>
        CanReturnToNoticeResult(content) && noticeResultOrigin!.Return();

    public bool CanReadExactNoticeResult => CanControlLocalEvent && routineSurfaceOpen
        && openConversationDetail is not null && selectedEvent?.Event.Source == LocalEventSource.ConversationTask;

    public Task ReadExactNoticeResultAsync(Func<bool> returnToOrigin)
    {
        var originalAllowed = !HostActivity.HasScope || HostActivity.Current is { } original
            && original.Request.Origin == RequestOrigin.LocalUi && original.Request.InvocationId is null
            && !original.Activity!.IsStopped;
        var session = selected?.Authority.SessionId;
        return RunAsync(async () =>
        {
            if (!originalAllowed)
            { throw new InvalidOperationException("Read exact result requires deliberate native user input, not relabelled model/system/voice authority."); }
            await ReadExactNoticeResultCoreAsync(returnToOrigin, RequestOrigin.LocalUi, static () => true);
        }, activitySession: session);
    }

    private async Task ReadExactNoticeResultCoreAsync(Func<bool> returnToOrigin, RequestOrigin origin,
        Func<bool> admitted)
    {
            var target = RequireSelected();
            var notice = SelectedLocalEvent ?? throw new InvalidOperationException("Select one exact current terminal conversation notice.");
            var broker = localEvents ?? throw new InvalidOperationException("The local event broker is unavailable.");
            var open = openConversationDetail ?? throw new InvalidOperationException("The integrated Details reader is unavailable.");
            var epoch = selectionEpoch;
            var filterEpoch = eventFilterEpoch;
            var choiceEpoch = eventChoiceEpoch;
            var control = access.ControlRevision;
            var surface = Volatile.Read(ref routineSurfaceRevision);
            bool Current() => admitted() && !closed && routineSurfaceOpen && Volatile.Read(ref routineSurfaceRevision) == surface
                && access.CanInspect && access.CanControl && access.ControlRevision == control
                && selectionEpoch == epoch && eventFilterEpoch == filterEpoch && eventChoiceEpoch == choiceEpoch
                && EventSourceCurrent && selected == target && selectedEvent == notice && LocalEvents.Contains(notice);
            if (!Current() || notice.Event.Source != LocalEventSource.ConversationTask)
            { throw new InvalidOperationException("Read exact result requires the visible terminal notice in its already-open Sessions origin."); }

            async Task Validate(CancellationToken token)
            {
                var reviewed = await broker.ExecuteAsync(
                    new(LocalEventOperation.Review, notice.Event.Id, notice.Event.Revision), origin, Current, token);
                if (!Current() || reviewed.Event != notice.Event || reviewed.Reason is LocalEventReason.SourceUnavailable
                    or LocalEventReason.AdmissionChanged or LocalEventReason.Expired or LocalEventReason.ClockRollback)
                { throw new InvalidOperationException("Unavailable: the original terminal notice expired or changed. Inspect ordinary history separately; no notice was revived."); }
            }
            async Task<AdmittedDetailContent> Read(CancellationToken token)
            {
                await Validate(token);
                var resolved = await service.ReadConversationNoticeResultAsync(target, notice.Event, Current, token);
                await Validate(token);
                return resolved;
            }
            var content = await Read(lifetime.Token);
            noticeResultOrigin = new(content.Reference, Current, returnToOrigin);
            var beginValidation = HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Storage);
            async Task<AdmittedDetailContent> Resolve(CancellationToken token)
            {
                using var validation = beginValidation();
                try
                {
                    var exact = await Read(token);
                    validation.Complete(HostOperationOutcome.Completed);
                    return exact;
                }
                catch (OperationCanceledException) { validation.Complete(HostOperationOutcome.Cancelled); throw; }
                catch { validation.Complete(HostOperationOutcome.Failed); throw; }
            }
            var result = await open(content, Current, Resolve, lifetime.Token);
            var final = await Read(lifetime.Token);
            if (!Current() || !content.IsSameSnapshot(final))
            { throw new OperationCanceledException("The exact notice reader origin was retired; no late result was published."); }
            if (result.Length != 0) { status = result; }
    }

    internal MainViewModel.NoticeVoiceCommandTarget? CaptureNoticeVoiceCommand(
        NoticeVoiceCommand.Operation operation, Func<bool> hostCurrent, Func<bool> returnToOrigin)
    {
        if (closed || !routineSurfaceOpen || !CanRead || !access.CanControl || selected is not { } target
            || localEvents is not { IsAvailable: true } broker || !hostCurrent())
        { return null; }
        var epoch = selectionEpoch;
        var surface = Volatile.Read(ref routineSurfaceRevision);
        var control = access.ControlRevision;
        var quiet = broker.RoutineQuiet;
        var completion = completionVoiceHost;
        var completionRevision = completion?.CompletionNoticeChoiceRevision;
        var notice = SelectedLocalEvent;
        var filter = eventFilterEpoch;
        var choice = eventChoiceEpoch;
        LocalEventOperation? eventOperation = operation switch
        {
            NoticeVoiceCommand.Operation.ReviewSelectedEvent => LocalEventOperation.Review,
            NoticeVoiceCommand.Operation.DismissSelectedEvent => LocalEventOperation.Dismiss,
            NoticeVoiceCommand.Operation.DeferSelectedEvent => LocalEventOperation.Defer,
            _ => null,
        };
        bool Lifetime() => !closed && routineSurfaceOpen && surface == Volatile.Read(ref routineSurfaceRevision)
            && hostCurrent() && access.CanInspect && access.CanControl && access.ControlRevision == control
            && selectionEpoch == epoch && selected == target && eventChoiceEpoch == choice
            && (operation != NoticeVoiceCommand.Operation.ReadExactResult
                || CanReadExactNoticeResult && notice == SelectedLocalEvent && filter == eventFilterEpoch)
            && (eventOperation is null || CanControlLocalEvent && notice == SelectedLocalEvent
                && notice?.Event.SessionId == target.Authority.SessionId && filter == eventFilterEpoch);
        bool Current() => Lifetime() && broker.RoutineQuiet == quiet
            && completion?.CompletionNoticeChoiceRevision == completionRevision;
        var effect = operation switch
        {
            NoticeVoiceCommand.Operation.ReadExactResult when CanReadExactNoticeResult =>
                "Show the exact saved result of the selected completed notice. Neither notice nor answer content will be spoken. This does not run an action or make a model request.",
            NoticeVoiceCommand.Operation.ReviewSelectedEvent when CanControlLocalEvent && notice is not null =>
                SelectedEventReadback("Review", notice) + ". Show status on screen only; no question answer, action execution or model request. Neither notice nor answer content will be spoken.",
            NoticeVoiceCommand.Operation.DismissSelectedEvent when CanControlLocalEvent && notice is not null =>
                SelectedEventReadback("Dismiss", notice) + ". Reject only this exact notice revision; no question answer, work cancellation or model request.",
            NoticeVoiceCommand.Operation.DeferSelectedEvent when CanControlLocalEvent && notice is not null =>
                SelectedEventReadback("Defer 15 minutes", notice) + ". Capped at the original notice deadline; no question answer, work deadline extension or model request.",
            NoticeVoiceCommand.Operation.Quiet when CanChangeRoutineQuiet =>
                "Quiet routine Work and Maintenance notices for this run, across sessions. Required questions, failures and work are unchanged; no backlog replay.",
            NoticeVoiceCommand.Operation.ClearQuiet when CanChangeRoutineQuiet =>
                "Unmute routine notices for this run, across sessions. Future new notices only; no muted backlog replay.",
            NoticeVoiceCommand.Operation.EnableCompletion when CanEnableCompletionNotices =>
                "Speak when work finishes, until Kora closes. " + CompletionNoticeDisclosure,
            NoticeVoiceCommand.Operation.DisableCompletion when CanDisableCompletionNotices =>
                "Turn off completion voice notices for this run. Visual notices remain; no replay.",
            _ => null,
        };
        if (effect is null) { return null; }
        var name = target.Metadata?.Name.Value ?? "Unnamed conversation";
        return new("Selected session: " + name + ". " + effect, Current, async (origin, admitted) =>
        {
            var original = HostActivity.Current;
            if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || original is not null && (original.Request.Origin != origin
                    || original.Request.InvocationId is not null || original.Activity!.IsStopped)
                || !Current() || !admitted())
            { throw new InvalidOperationException("The exact notice command's original user input retired."); }
            using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
                new(Guid.NewGuid()), origin), HostActivityLayer.Desktop, HostOperation.Policy);
            try
            {
                if (operation == NoticeVoiceCommand.Operation.ReadExactResult)
                {
                    await ReadExactNoticeResultCoreAsync(returnToOrigin, origin, () => Lifetime() && admitted());
                }
                else if (eventOperation is { } action)
                {
                    var result = await broker.ExecuteAsync(new(action, notice!.Event.Id, notice.Event.Revision),
                        origin, () => Lifetime() && admitted(), lifetime.Token);
                    if (!Lifetime() || !admitted())
                    { throw new OperationCanceledException("The selected notice changed; no late result was presented."); }
                    PresentLocalEventResult(action, result);
                    status = action switch
                    {
                        LocalEventOperation.Dismiss => "Selected notice dismissal recorded. No question was answered or work cancelled.",
                        LocalEventOperation.Defer => "Selected notice deferral recorded, capped at its original deadline. No question was answered or work deadline extended.",
                        _ => "Selected notice reviewed on screen. No question was answered or action executed.",
                    };
                }
                else if (operation is NoticeVoiceCommand.Operation.Quiet or NoticeVoiceCommand.Operation.ClearQuiet)
                {
                    await broker.ChangeRoutineQuietAsync(target.Authority.SessionId,
                        operation == NoticeVoiceCommand.Operation.Quiet, quiet.Revision, origin,
                        () => Lifetime() && admitted(), lifetime.Token);
                    ClearLocalEvents();
                    await RefreshLocalEventsAsync(target.Authority.SessionId, epoch, eventChoiceEpoch);
                    status = "Run-only quiet choice recorded. Future new notices only; no backlog replay or work change.";
                }
                else
                {
                    await completion!.ChangeCompletionNoticesAsync(target.Authority.SessionId, target.Authority.Generation,
                        operation == NoticeVoiceCommand.Operation.EnableCompletion, completionRevision!.Value,
                        origin, () => Lifetime() && admitted(), lifetime.Token);
                    status = "Run-only completion voice notice choice recorded. No backlog replay; visual notices remain.";
                }
                activity.Complete(HostOperationOutcome.Completed);
                return status;
            }
            catch (OperationCanceledException) { activity.Complete(HostOperationOutcome.Cancelled); throw; }
            catch { activity.Complete(HostOperationOutcome.Failed); throw; }
            finally { NotifyLocalEvents(); OnPropertyChanged(nameof(Status)); }
        });
    }

    private static string SelectedEventReadback(string action, LocalEventView notice) =>
        action + " the selected " + (notice.Event.Source switch
        {
            LocalEventSource.LocalVersionQueue => "queued work",
            LocalEventSource.LocalVersionQuestion => "work question",
            LocalEventSource.CachedMaintenance => "maintenance",
            LocalEventSource.ConversationTask => "conversation task",
            _ => "conversation question",
        }) + " notice from " + LocalTimeDisplay.Format(notice.Event.ObservedAt);

    private LocalEvent? reviewedConversationNotice;
    private bool changingConversationNotice;
    internal Func<LocalEvent, IPendingQuestionFocus?>? ConversationNoticeQuestion { get; set; }
    public bool CanAnswerConversationNotice => CanControlLocalEvent && routineSurfaceOpen
        && ConversationNoticeQuestion is not null && SelectedLocalEvent?.Event == reviewedConversationNotice
        && reviewedConversationNotice?.Source == LocalEventSource.ConversationQuestion;

    public Task AnswerConversationNoticeAsync()
    {
        var target = CanAnswerConversationNotice ? reviewedConversationNotice : null;
        var capture = ConversationNoticeQuestion;
        var original = !HostActivity.HasScope || HostActivity.Current is { Outcome: HostOperationOutcome.Unknown } input
            && input.Request.Origin == RequestOrigin.LocalUi && input.Request.InvocationId is null && !input.Activity!.IsStopped;
        return RunConversationNoticeAsync(async () =>
        {
            var focus = target is null ? null : capture?.Invoke(target);
            if (!original || target is null || focus is null || localEvents is null)
            { throw new InvalidOperationException("Review one exact current conversation question notice first. Its original native question must still be available; no replacement was opened."); }
            var epoch = selectionEpoch;
            var filters = eventFilterEpoch;
            var surface = Volatile.Read(ref routineSurfaceRevision);
            bool Eligible() => !closed && routineSurfaceOpen && surface == Volatile.Read(ref routineSurfaceRevision)
                && epoch == selectionEpoch && filters == eventFilterEpoch && EventSourceCurrent
                && selectedEvent?.Event == target && reviewedConversationNotice == target && localEvents.IsHeld(target);
            var result = await localEvents.ExecuteNativeAsync(new(LocalEventOperation.Review, target.Id, target.Revision),
                Eligible, lifetime.Token);
            if (!Eligible() || result.Reason is LocalEventReason.SourceUnavailable or LocalEventReason.AdmissionChanged
                or LocalEventReason.Expired or LocalEventReason.ClockRollback || !await focus.FocusAsync(Eligible) || !Eligible())
            { throw new InvalidOperationException("The exact notice/question, original input or native presenter changed or is busy. No other question was opened; refresh and review separately."); }
            reviewedConversationNotice = null;
            status = string.Empty;
        });
    }

    private async Task RunConversationNoticeAsync(Func<Task> operation)
    {
        if (closed || changingConversationNotice || busy && !conversationBusy) { return; }
        var original = !HostActivity.HasScope || HostActivity.Current is { Outcome: HostOperationOutcome.Unknown } input
            && input.Request.Origin == RequestOrigin.LocalUi && input.Request.InvocationId is null && !input.Activity!.IsStopped;
        changingConversationNotice = true;
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()),
            selected?.Authority.SessionId ?? viewer.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Presentation);
        NotifyLocalEvents();
        try
        {
            if (!original || !access.CanInspect || !access.CanControl)
            { throw new InvalidOperationException("Private notice control is unavailable."); }
            await operation();
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (!closed)
            {
                ClearLocalEvents();
                status = $"{AssistantNameDisplay.Current.Name} could not open that notice. The cause is unknown. Refresh the session, select the current notice and review it. No question was answered.";
            }
            Failure(logger, exception.GetType().Name);
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        }
        finally
        {
            changingConversationNotice = false;
            NotifyLocalEvents();
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(Detail));
            if (closed && !busy && !protectingComposer && !refreshingWork && !changingRoutineQuiet && !changingQueueControl) { lifetime.Dispose(); }
        }
    }

    private static string ConversationNoticeDetail(LocalEventView notice) =>
        notice.Event.Summary + "\nExact task: " + notice.Event.TaskId!.Value.Value.ToString("D")
        + "\nExact session: " + notice.Event.SessionId.Value.ToString("D")
        + (notice.Event.Source == LocalEventSource.ConversationQuestion
            ? "\nExact question: " + notice.Event.SubjectId.ToString("D") : string.Empty)
        + "\nObserved status: " + notice.Event.Type + "; delivery: " + notice.Reason
        + "\nOriginal expiry: " + LocalTimeDisplay.Format(notice.Event.ExpiresAt)
        + "\nInspection only. The selected conversation, work selection and voice target are unchanged. "
        + "Read the exact task in Work for its retained status; use Answer question only after this review to open the existing canonical Questions window. "
        + "No answer, approval, dispatch, retry, speech or deadline extension is authorised by a notice.";
}
