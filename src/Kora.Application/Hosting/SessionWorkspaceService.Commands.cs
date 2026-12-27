using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionWorkspaceService
{
    public Task<SessionCommandResult> ExecuteCommandAsync(SessionCommand command, RequestOrigin origin,
        Func<bool> admission, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(admission);
        if (command.Operation == SessionCommandOperation.Invalid)
        {
            throw new InvalidOperationException(command.Error);
        }
        if (command.Operation is SessionCommandOperation.QueueEnqueue or SessionCommandOperation.QueueDispatch or SessionCommandOperation.QueueClear
            or SessionCommandOperation.QueuePause or SessionCommandOperation.QueueResume
            or SessionCommandOperation.QueueMoveUp or SessionCommandOperation.QueueMoveDown
            or SessionCommandOperation.QueueMoveConfirm or SessionCommandOperation.QueueMoveCancel
            or SessionCommandOperation.QueueRequeueExpiredReview or SessionCommandOperation.QueueRequeueExpiredConfirm
            or SessionCommandOperation.QueueRequeueExpiredDiscard)
        {
            throw new InvalidOperationException("Diagnostic-only queue admission and scheduling controls are retired. Existing records remain inspectable and cancellable; use direct status queries instead.");
        }
        if (command.Operation is SessionCommandOperation.QueueList or SessionCommandOperation.QueueStatus
            or SessionCommandOperation.QueueEnqueue or SessionCommandOperation.QueueCancel or SessionCommandOperation.QueueRemove
            or SessionCommandOperation.QueueClear or SessionCommandOperation.QueueDispatch
            or SessionCommandOperation.QueuePause or SessionCommandOperation.QueueResume or SessionCommandOperation.QueuePauseStatus
            or SessionCommandOperation.QueueMoveUp or SessionCommandOperation.QueueMoveDown or SessionCommandOperation.QueueMoveConfirm or SessionCommandOperation.QueueMoveCancel
            or SessionCommandOperation.QueueCancelSelectedReview or SessionCommandOperation.QueueCancelSelectedConfirm or SessionCommandOperation.QueueCancelSelectedDiscard
            or SessionCommandOperation.QueueRequeueExpiredReview or SessionCommandOperation.QueueRequeueExpiredConfirm or SessionCommandOperation.QueueRequeueExpiredDiscard)
        {
            return (queue ?? throw new InvalidOperationException("The deterministic queue service is unavailable."))
                .ExecuteCommandAsync(command, origin, admission, token);
        }
        if (command.Operation is SessionCommandOperation.History or SessionCommandOperation.HistoryGet or SessionCommandOperation.HistorySearch)
        {
            return ExecuteHistoryCommandAsync(command, origin, admission, token);
        }
        var exactTask = command.Operation is SessionCommandOperation.TaskStatus
            or SessionCommandOperation.TaskInspect or SessionCommandOperation.TaskCancel;
        if (exactTask && command.SessionId is null)
        {
            throw new InvalidOperationException("An exact existing task session ID is required.");
        }
        var subject = new HostId<SessionIdentity>(command.SessionId ?? Guid.NewGuid());
        var inspection = command.Operation is SessionCommandOperation.Help or SessionCommandOperation.List
            or SessionCommandOperation.Status or SessionCommandOperation.Inspect
            or SessionCommandOperation.TaskStatus or SessionCommandOperation.TaskInspect;
        var input = command.Operation is SessionCommandOperation.Done or SessionCommandOperation.Resume
            ? CaptureLifecycleInput?.Invoke(new(subject, new(command.Generation), command.Operation == SessionCommandOperation.Done))
            : null;
        return ControlAsync(subject, origin, async (request, eligible) =>
        {
            SessionCommandResult result;
            switch (command.Operation)
            {
                case SessionCommandOperation.Help:
                    result = new("observed", command.HelpText);
                    break;
                case SessionCommandOperation.TaskStatus:
                case SessionCommandOperation.TaskInspect:
                    var observed = await store.ReadTaskAsync(subject, new(command.TaskId
                        ?? throw new InvalidOperationException("An exact task ID is required.")), token).ConfigureAwait(false);
                    result = observed is null ? new("unknown", $"Task not found in this conversation. Use session inspect {subject.Value:D} tasks to check the ID.")
                        : new("observed", "This is the last recorded state, not a live progress report or proof of an external change.")
                        {
                            TaskDetails = [observed],
                        };
                    break;
                case SessionCommandOperation.TaskCancel:
                    var cancelled = await store.CancelWaitingTaskAsync(request, new(subject,
                        new(command.TaskId ?? throw new InvalidOperationException("An exact task ID is required.")),
                        new(command.TaskRevision), new(command.Generation),
                        new(command.QuestionId ?? throw new InvalidOperationException("An exact question ID is required.")),
                        new(command.QuestionRevision)), eligible, token).ConfigureAwait(false);
                    result = new("committed", "Cancelled the waiting local version check and its question before it started. No running work was stopped.")
                    { TaskDetails = [cancelled] };
                    NotifyCancellation(cancelled);
                    break;
                case SessionCommandOperation.List:
                    var page = await store.ReadMetadataPageAsync(command.After, command.Limit, token).ConfigureAwait(false);
                    result = new("observed", Observation) { Sessions = [.. page.Records.Select(Project)], Next = page.Next };
                    break;
                case SessionCommandOperation.Status:
                    var entry = await store.ReadMetadataAsync(subject, token).ConfigureAwait(false);
                    result = new("observed", Observation) { Sessions = [Project(entry)] };
                    break;
                case SessionCommandOperation.Inspect:
                    var inspected = await store.ReadMetadataAsync(subject, token).ConfigureAwait(false);
                    if (command.PageKind is "tasks")
                    {
                        var taskPage = await store.ReadTaskPageAsync(subject, command.After, command.Limit, token).ConfigureAwait(false);
                        result = new("observed", Observation) { Sessions = [Project(inspected)],
                            Tasks = [.. taskPage.Records.Select(task => new SessionCommandTask(task.Request.TaskId.Value,
                                task.Request.RequestId.Value, task.State, task.Revision.Value, task.Request.Origin))], Next = taskPage.Next };
                    }
                    else if (command.PageKind is "questions")
                    {
                        var questions = await store.ReadQuestionPageAsync(subject, command.After, command.Limit, token).ConfigureAwait(false);
                        result = new("observed", Observation) { Sessions = [Project(inspected)],
                            Questions = [.. questions.Records.Select(question => new SessionCommandQuestion(
                                question.Key.QuestionId.Value, question.Key.Revision.Value, question.Status.ToString()))], Next = questions.Next };
                    }
                    else { throw new InvalidOperationException("Choose the tasks or questions page."); }
                    break;
                case SessionCommandOperation.Create:
                    var created = await store.CreateNamedSessionAsync(request, RequireName(command), eligible, token).ConfigureAwait(false);
                    result = Changed(created, "Created an empty conversation. No work started or permissions changed.");
                    break;
                case SessionCommandOperation.Rename:
                    SessionMetadataChanging?.Invoke(subject);
                    var renamed = await store.RenameSessionAsync(request, new(command.Generation), command.MetadataRevision,
                        RequireName(command), eligible, token).ConfigureAwait(false);
                    result = Changed(renamed, "Renamed the conversation. Its generation and approvals haven't changed.");
                    break;
                case SessionCommandOperation.Done:
                case SessionCommandOperation.Resume:
                    var lifecycle = await store.ChangeIdleLifecycleAsync(request, new(command.Generation),
                        command.Operation == SessionCommandOperation.Resume, eligible, token).ConfigureAwait(false);
                    InvalidateWorkOverview(subject);
                    NotifyLifecycleChanged(subject, lifecycle);
                    result = new("committed", "Updated the conversation. No tasks or approvals were repeated. Use session list for current names and revisions.")
                    {
                        Sessions = [new(lifecycle.SessionId.Value, lifecycle.IsActive, lifecycle.Generation.Value, null, null)],
                    };
                    break;
                default:
                    throw new InvalidOperationException("Unsupported session command.");
            }
            if (inspection)
            {
                token.ThrowIfCancellationRequested();
                if (!eligible()) { throw new InvalidOperationException("Session admission changed. Refresh and initiate a new command."); }
            }
            _ = SessionCommandResult.Serialize(result);
            return result;
        }, token, input is null ? admission : () => admission() && input(),
            inspection || command.Operation == SessionCommandOperation.TaskCancel, existingSubject: exactTask);
    }

    private const string Observation =
        "These saved details can change. Use the ID, not the name, for commands that need an ID.";

    private async Task<SessionCommandResult> ExecuteHistoryCommandAsync(SessionCommand command, RequestOrigin origin,
        Func<bool> admission, CancellationToken token)
    {
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || command.SessionId is null
            || !admission())
        {
            throw new InvalidOperationException("History requires deliberate trusted input and an exact session ID.");
        }
        var revision = access.ControlRevision;
        var session = new HostId<SessionIdentity>(command.SessionId.Value);
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), origin),
            HostActivityLayer.Application, HostOperation.Request);
        try
        {
            var result = command.Operation == SessionCommandOperation.HistorySearch
                ? new SessionCommandResult("observed", SessionHistorySearchPage.Scope)
                {
                    HistorySearch = await SearchHistoryAsync(session, command.HistoryQuery
                        ?? throw new InvalidOperationException("A lexical query is required."),
                        command.HistorySearchCursor, command.Limit, token, command.HistoryMetadata, command.HistoryRange,
                        command.HistoryCorrelation).ConfigureAwait(false),
                }
                : command.Operation == SessionCommandOperation.History
                ? new SessionCommandResult("observed", SessionHistoryPage.Scope)
                {
                    History = await ReadHistoryAsync(session, command.HistoryCursor, command.Limit, token).ConfigureAwait(false),
                }
                : new SessionCommandResult("observed", SessionHistoryPage.Scope)
                {
                    HistoryEvent = await ReadHistoryEventAsync(session, command.HistoryEventId
                        ?? throw new InvalidOperationException("An exact history event ID is required."), token).ConfigureAwait(false),
                };
            if (command.Operation == SessionCommandOperation.HistoryGet && result.HistoryEvent is null)
            {
                result = result with { Outcome = "unknown", Message = $"Event not found in this conversation. Use session history {session.Value:D} to check the ID." };
            }
            token.ThrowIfCancellationRequested();
            if (!admission() || !access.CanInspect || access.ControlRevision != revision)
            {
                throw new InvalidOperationException("History admission changed; no content may be presented.");
            }
            _ = SessionCommandResult.Serialize(result);
            activity.Complete(HostOperationOutcome.Completed);
            return result;
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch
        {
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
    }

    private static SessionName RequireName(SessionCommand command) =>
        command.Name ?? throw new InvalidOperationException("A validated quoted name is required.");

    private static SessionCommandSession Project(SessionWorkspaceEntry entry) =>
        new(entry.Authority.SessionId.Value, entry.Authority.IsActive, entry.Authority.Generation.Value,
            entry.Metadata?.Revision.Value ?? 0, entry.Metadata?.Name.Value);

    private static SessionCommandResult Changed(SessionWorkspaceEntry entry, string message) =>
        new("committed", message) { Sessions = [Project(entry)] };
}
