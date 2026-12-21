using System.Globalization;

using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

namespace Kora;

internal sealed class SessionWorkRow(SessionQueueObservation? queue, HostTaskObservation? task, DateTimeOffset observedAt) : ObservableObject
{
    public SessionQueueObservation? Queue { get; private set; } = queue;
    public HostTaskObservation? Task { get; private set; } = task;
    public DateTimeOffset ObservedAt { get; private set; } = observedAt;

    internal void Update(SessionWorkRow observation)
    {
        if (TaskId != observation.TaskId || (Queue is null) != (observation.Queue is null))
        {
            throw new InvalidOperationException("A presentation row cannot retarget its exact task identity or source kind.");
        }
        var identity = Identity;
        var state = State;
        var summary = Summary;
        var revisions = Revisions;
        var deadline = Deadline;
        Queue = observation.Queue;
        Task = observation.Task;
        ObservedAt = observation.ObservedAt;
        if (!string.Equals(identity, Identity, StringComparison.Ordinal)) { OnPropertyChanged(nameof(Identity)); }
        if (!string.Equals(state, State, StringComparison.Ordinal)) { OnPropertyChanged(nameof(State)); }
        if (!string.Equals(summary, Summary, StringComparison.Ordinal)) { OnPropertyChanged(nameof(Summary)); }
        if (!string.Equals(revisions, Revisions, StringComparison.Ordinal)) { OnPropertyChanged(nameof(Revisions)); }
        if (!string.Equals(deadline, Deadline, StringComparison.Ordinal)) { OnPropertyChanged(nameof(Deadline)); }
    }

    public override string ToString() => State + " | " + Identity + " | " + Revisions + " | " + Deadline;

    public Guid TaskId => Queue?.Entry.Request.TaskId.Value ?? Task!.Task.Request.TaskId.Value;
    public string Summary => Queue is { } queue
        ? SessionQueueReadProfiles.Describe(queue.Entry.ReadProfile, queue.Entry.Target)
            + " · " + queue.Entry.State + " · Expires " + LocalTimeDisplay.Format(queue.Entry.ExpiresAt)
        : Task is { CurrentSource: true, Task.State: HostTaskState.IntentRecorded, Question.Status: QuestionStatus.Pending }
            ? Task.Question.ExpiresAt <= ObservedAt ? "The question expired before the request started."
                : "Waiting for your answer until " + LocalTimeDisplay.Format(Task.Question.ExpiresAt)
            : Task!.Task.State switch
            {
                HostTaskState.Unknown => "Outcome uncertain. Check the conversation before sending again.",
                HostTaskState.DispatchRecorded => "Request sent. No final result recorded yet.",
                HostTaskState.IntentRecorded => "Request received. No start recorded yet.",
                _ => Task.Task.State.ToString(),
            };
    public string Identity => "Task " + TaskId.ToString("D") + " | request "
        + (Queue?.Entry.Request.RequestId.Value ?? Task!.Task.Request.RequestId.Value).ToString("D");
    public string State => Queue is { } queue
        ? "Queue: " + queue.Entry.State + " | " + SessionQueueReadProfiles.Describe(queue.Entry.ReadProfile, queue.Entry.Target) + " | " + queue.Eligibility
        : Task is { CurrentSource: true, Task.State: HostTaskState.IntentRecorded, Question.Status: QuestionStatus.Pending }
            ? Task.Question.ExpiresAt <= ObservedAt ? "User-wait expired; cancellation/dispatch unavailable; explicit host recovery required"
                : "Waiting for user; pre-dispatch, no active-task clock"
            : "Task: " + Task!.Task.State + (Task.Task.State is HostTaskState.Unknown ? " | Unknown quarantine; no replay"
                : Task.Task.State is HostTaskState.DispatchRecorded ? " | Current dispatch receipt; runtime progress/effect outcome not inferred"
                : Task.Task.State is HostTaskState.IntentRecorded ? " | Unclassified work; dispatch blocked" : "");
    public string Revisions => "Revision " + (Queue?.Entry.Revision.Value ?? Task!.Task.Revision.Value).ToString(CultureInfo.InvariantCulture)
        + " | generation " + (Queue?.Entry.Generation.Value ?? Task!.Generation.Value).ToString(CultureInfo.InvariantCulture)
        + (Queue is { } queue ? " | original arrival " + queue.Entry.Position.ToString(CultureInfo.InvariantCulture)
            + (queue.PendingOrder is { } order ? " | pending dispatch order " + order.ToString(CultureInfo.InvariantCulture) : "")
            : " | source " + Task!.Source);
    public string Deadline => Queue is { } queue
        ? "Pending expiry " + LocalTimeDisplay.Format(queue.Entry.ExpiresAt)
            + " | captured pending lifetime " + (queue.Entry.PendingLifetimeMinutes ?? SessionQueueLimits.DefaultPendingLifetimeMinutes)
                .ToString(CultureInfo.InvariantCulture) + " minutes"
            + (queue.ActiveDeadline is { } deadline ? " | original active budget "
                + (queue.Entry.ActiveBudgetMinutes ?? SessionQueueLimits.DefaultActiveBudgetMinutes).ToString(CultureInfo.InvariantCulture)
                + " minutes | active deadline " + LocalTimeDisplay.Format(deadline)
                : " | active budget captured only at future admission")
            + (queue.Entry.Dependency is { } dependency ? " | prerequisite " + dependency.Value.ToString("D") : "")
        : Task?.Question is { } question ? "Question " + question.Key.QuestionId.Value.ToString("D")
            + " | revision " + question.Key.Revision.Value.ToString(CultureInfo.InvariantCulture)
            + " | expires " + LocalTimeDisplay.Format(question.ExpiresAt) : "No authoritative deadline recorded";
}
