using System.Globalization;

using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Application.Presentation;

internal static class SessionQueueText
{
    internal static string Format(SessionCommand command, SessionCommandResult result)
    {
        var queue = result.Queue!;
        var lines = new List<string> { Header(queue) };
        if (command.Operation == SessionCommandOperation.QueueStatus)
        {
            lines.Add(result.QueueEntry is { } entry ? Entry(entry)
                : $"No queue record found for task {command.TaskId:D}. Use queue list {queue.SessionId.Value:D} to check the ID.");
        }
        else if (result.Work is { } work)
        {
            lines.Add($"Waiting: {work.PendingCount} of {work.PendingCapacity}. Checked: {LocalTimeDisplay.Format(work.ObservedAt)}. Older queue records omitted: {work.OmittedQueueRecords}.");
            foreach (var row in work.QueueRecords)
            { lines.Add($"{Entry(row.Entry)} | {row.Eligibility}"); }
            lines.AddRange(queue.Entries.ExceptBy(work.QueueRecords.Select(row => row.Entry.Request.TaskId), entry => entry.Request.TaskId).Select(Entry));
            lines.Add("For one saved result, use queue status <session-id> <task-id>. An unknown outcome can block other work.");
        }
        else if (result.QueueCancelReview is { } review)
        {
            lines.Add("Only the listed waiting tasks will be cancelled. Other entries stay in order. Tasks that need a cancelled task will stay blocked. "
                + "Running work, pause settings, deadlines and history won't change. This review doesn't start or cancel work.");
            lines.Add($"Selected for cancellation ({review.ReviewOrigin}):");
            lines.AddRange(review.Entries.Select(Entry));
            var control = queue.DispatchControl!;
            var members = string.Join(',', review.Entries.Select(item =>
                FormattableString.Invariant($"{item.Request.TaskId.Value:D}:{item.Revision.Value}")));
            lines.Add(FormattableString.Invariant($"Confirm: queue cancel-selected-confirm {queue.SessionId.Value:D} {queue.Generation.Value} {queue.Revision} {control.RunId:D} {control.Revision} {members} {review.Id:D} confirm"));
            lines.Add($"Discard: queue cancel-selected-discard {queue.SessionId.Value:D} {review.Id:D}");
        }
        else if (command.Operation == SessionCommandOperation.QueueCancelSelectedConfirm)
        {
            var receipt = result.QueueCancelReceipt ?? throw new InvalidDataException("The cancellation receipt is missing.");
            lines.Add("Cancelled the reviewed tasks together. Other entries stay in order. Tasks that needed a cancelled task remain blocked. "
                + "No running work was stopped. Pause settings, deadlines and history were preserved.");
            lines.AddRange(receipt.Entries.Select(entry => $"Cancelled task {entry.Request.TaskId.Value:D} | request {entry.Request.RequestId.Value:D}"));
        }
        else
        {
            lines.Add((command.Operation == SessionCommandOperation.QueueRemove ? "Removed" : "Cancelled")
                + $" pending task {command.TaskId:D}. Its history remains. No running work was stopped and dependent tasks weren't cancelled.");
        }
        return string.Join('\n', lines);
    }

    internal static string Selected(SessionCommandResult result, IReadOnlyList<SessionQueueEntry> entries, int? number)
    {
        var lines = new List<string> { Header(result.Queue!) };
        if (number is { } choice)
        {
            lines.Add(result.QueueEntry is { } entry ? $"{choice}: {Entry(entry)}"
                : "No saved record for this item. Use queue list selected to check the current numbers.");
        }
        else if (entries.Count == 0) { lines.Add("No pending entries."); }
        else
        {
            lines.AddRange(entries.Select((entry, i) => (i + 1).ToString(CultureInfo.InvariantCulture) + ": " + Entry(entry)));
            lines.Add("Use queue status, queue cancel or queue remove with a number from this unchanged list. Only pending entries can be cancelled or removed.");
        }
        return string.Join('\n', lines);
    }

    private static string Header(SessionQueueSnapshot queue) =>
        $"Session {queue.SessionId.Value:D} | generation {queue.Generation.Value} | queue revision {queue.Revision}"
        + (queue.DispatchControl is { } control
            ? $"\nRun {control.RunId:D} | pause revision {control.Revision}" + DispatchState(control)
            : "\nPause status not recorded.");

    // Pause and hold are independent; showing only one would hide the other block on new work.
    private static string DispatchState(SessionQueueDispatchControl control) =>
        (control.Paused ? "\nPaused: new queue work won't start in this run. Work already sent finishes normally." : "")
        + (control.Held ? "\nOn hold: Kora couldn't confirm the pause state, or this conversation's private access changed. "
            + "Resuming a pause doesn't clear this hold, and nothing is replayed." : "")
        + (control.Paused || control.Held ? "" : "\nNot paused or on hold.");

    private static string Entry(SessionQueueEntry entry) =>
        $"{entry.Request.TaskId.Value:D} | {entry.State} | revision {entry.Revision.Value} | {SessionQueueReadProfiles.Describe(entry.ReadProfile, entry.Target)}"
        + $"\nRequest {entry.Request.RequestId.Value:D} | queued {LocalTimeDisplay.Format(entry.EnqueuedAt)} | waiting deadline {LocalTimeDisplay.Format(entry.ExpiresAt)}"
        + (entry.ActiveDeadlineAt is { } deadline ? $" | active deadline {LocalTimeDisplay.Format(deadline)}" : "")
        + (entry.Dependency is { } dependency ? $" | depends on {dependency.Value:D}" : "")
        + (entry.Result is { } result ? "\n" + ReadResult(entry, result) : "");

    private static string ReadResult(SessionQueueEntry entry, CapabilityReply reply)
    {
        var profile = entry.ReadProfile;
        if (!SessionQueueReadProfiles.Accepts(profile, reply, entry.Target))
        {
            throw new InvalidDataException("The saved queue result doesn't match its read.");
        }
        static string Capability(CapabilityDescriptor item) =>
            $"{item.Id}: {item.Availability}, {item.Effect}, {item.Input} to {item.Output}. Callers: {string.Join(", ", item.CallerLanes)}. "
            + $"Limits: {item.Limits.MaximumRecords} records, {item.Limits.MaximumInputUtf8Bytes} input and {item.Limits.MaximumOutputUtf8Bytes} output bytes.";
        static string Runtime(RuntimeObservation item) =>
            $"{item.Id}: {item.Locality}, {item.Availability}, {item.Readiness} - {item.Reason} {LocalTimeDisplay.Format(item.ObservedAt)}. Tool loop qualified: {item.ToolLoopQualified}.";
        // Accepts guarantees the one payload each profile owns, so the non-null assertions below cannot fail.
        return profile switch
        {
            SessionQueueReadProfile.Version => $"{reply.Version!.Version}: {reply.Version.DeploymentObservation}",
            SessionQueueReadProfile.Capability => Capability(reply.Descriptor!),
            SessionQueueReadProfile.RuntimeStatus => Runtime(reply.Runtime!),
            SessionQueueReadProfile.Capabilities => $"Capabilities ({reply.Capabilities!.Records.Count} of {reply.Capabilities.TotalRecords}):\n"
                + string.Join('\n', reply.Capabilities.Records.Select(Capability)),
            SessionQueueReadProfile.Readiness => $"Readiness ({reply.Readiness!.Records.Count} of {reply.Readiness.TotalRecords}):\n"
                + string.Join('\n', reply.Readiness.Records.Select(item => $"{item.Id}: {item.Availability}, {item.Readiness} - {item.Reason} {LocalTimeDisplay.Format(item.ObservedAt)}")),
            _ => $"Runtimes ({reply.Runtimes!.Records.Count} of {reply.Runtimes.TotalRecords}):\n" + string.Join('\n', reply.Runtimes.Records.Select(Runtime)),
        };
    }
}
