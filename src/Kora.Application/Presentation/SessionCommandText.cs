using System.Globalization;

using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Interaction.ConversationNotices;
using Kora.Core.Storage;

namespace Kora.Application.Presentation;

internal static class SessionCommandText
{
    internal static string Format(SessionCommand command, SessionCommandResult result)
    {
        // Keep the complete wire-size check even when the visible summary is much shorter.
        _ = SessionCommandResult.Serialize(result);
        if (result.Queue is not null) { return SessionQueueText.Format(command, result); }
        if (result.History is not null || result.HistorySearch is not null || result.HistoryEvent is not null)
        { return History(result, limit: command.Limit); }
        if (result.RequestReview is { } request) { return SessionRequestText.Review(request); }
        if (result.RequestSubmission is { } submission) { return SessionRequestText.Submission(submission); }
        if (result.PendingClearReview is { } pending) { return SessionRequestText.PendingReview(pending); }
        if (result.PendingClearResult is { } cleared) { return SessionRequestText.PendingResult(cleared); }
        if (result.RetentionReview is { } review)
        {
            var target = $"{review.Observation.State.SessionId.Value:D} {review.Id:D}";
            return (review.Keep ? "Keep this conversation from automatic archiving and deletion."
                : "Return to normal retention. Archiving or deletion may happen soon if already due.")
                + "\n" + Retention(review.Observation)
                + $"\nOriginal channel: {review.Origin}. Review expires: {LocalTimeDisplay.Format(review.ExpiresAt)}."
                + (result.Outcome is "review"
                    ? "\nThe dates won't change. This doesn't grant permissions. Typed confirmation opens an on-screen review. Voice confirmation changes the hold after full readback."
                        + $"\nConfirm: session retention confirm {target}\nDiscard: session retention cancel {target}"
                    : "\nThe on-screen review is open. Confirm there to change the hold. This command didn't change it.");
        }
        if (result.Retention is { } retention)
        {
            return (result.Outcome is "confirmed" ? "Updated this conversation's retention. Its dates haven't changed. No cleanup ran."
                : "Checking retention doesn't change the dates or tell you whether cleanup can run.") + "\n" + Retention(retention);
        }
        if (command.Operation == SessionCommandOperation.List && result.Sessions.IsEmpty)
        { return "No conversations on this page. Use session list to start again or session create \"Travel plans\" to start a conversation."; }

        var lines = new List<string> { result.Message };
        foreach (var session in result.Sessions)
        {
            var label = session.MetadataRevision is null ? "" : (session.Name ?? "Unnamed conversation") + " - ";
            lines.Add($"{label}{(session.Active ? "Active" : "Done")} | ID: {session.Id:D} | generation {session.Generation}"
                + (session.MetadataRevision is { } revision ? $" | metadata revision {revision}" : ""));
        }
        if (command.Operation == SessionCommandOperation.Inspect)
        {
            if (command.PageKind is "questions")
            {
                if (result.Questions.IsEmpty) { lines.Add("No questions on this page."); }
                foreach (var question in result.Questions)
                { lines.Add($"Question {question.Id:D}: {question.State} | revision {question.Revision}"); }
            }
            else
            {
                if (result.Tasks.IsEmpty) { lines.Add("No tasks on this page."); }
                foreach (var task in result.Tasks)
                { lines.Add($"Task {task.Id:D}: {State(task.State)} | revision {task.Revision} | {task.Origin} | request {task.RequestId:D}"); }
            }
        }
        foreach (var row in result.TaskDetails)
        {
            lines.Add($"Task {row.Task.Request.TaskId.Value:D}: {State(row.Task.State)} | revision {row.Task.Revision.Value}");
            lines.Add($"Session {row.Task.Request.SessionId.Value:D} | generation {row.Generation.Value}");
            lines.Add($"Source: {row.Source} ({(row.CurrentSource ? "current" : "not current")})");
            if (row.Question is { } question) { AddQuestion(lines, question); }
            else { lines.Add("No question recorded for this task."); }
            if (row.ConversationNotice is { } notice) { AddNotice(lines, notice); }
        }
        if (result.Next is { } next)
        {
            var prefix = command.Operation == SessionCommandOperation.List
                ? "session list" : $"session inspect {command.SessionId:D} {command.PageKind}";
            lines.Add(FormattableString.Invariant($"Next page: {prefix} after {next:D} limit {command.Limit}"));
        }
        return string.Join('\n', lines);
    }

    internal static string State(HostTaskState state) => state switch
    {
        HostTaskState.IntentRecorded => "Request received. No start recorded yet",
        HostTaskState.DispatchRecorded => "Request sent. No final result recorded yet",
        HostTaskState.Unknown => "Outcome uncertain. Check the conversation before sending again",
        _ => state.ToString(),
    };

    internal static string Kind(QuestionKind kind) => kind switch
    {
        QuestionKind.SingleChoice => "Choose one",
        QuestionKind.MultipleChoice => "Choose one or more",
        QuestionKind.Text => "Text answer",
        QuestionKind.Form => "Form",
        _ => kind.ToString(),
    };

    internal static string Effect(HostOperationEffect effect) => effect switch
    {
        HostOperationEffect.BoundedRead => "Limited read",
        HostOperationEffect.BoundedWrite => "Limited write",
        HostOperationEffect.VoiceOrCallSettings => "Voice or call settings",
        HostOperationEffect.Prohibited => "Not allowed",
        _ => "Unknown effect",
    };

    internal static string Channel(RequestOrigin channel) => channel switch
    {
        RequestOrigin.LocalUi => "on screen",
        RequestOrigin.ActivatedVoice => "by voice",
        _ => channel.ToString(),
    };

    internal static string Target(PermissionGrantArtifactKind kind) => kind switch
    {
        PermissionGrantArtifactKind.McpServer => "MCP server",
        PermissionGrantArtifactKind.Uri => "Web address",
        PermissionGrantArtifactKind.FileAccess => "File access",
        _ => kind.ToString(),
    };

    internal static string Outcome(ModelTurnOutcome outcome) => outcome switch
    {
        ModelTurnOutcome.Succeeded => "Finished",
        ModelTurnOutcome.Unavailable => "The answer service was unavailable",
        ModelTurnOutcome.AuthenticationRequired => "Sign-in was needed",
        ModelTurnOutcome.QuotaExceeded => "A usage limit was reached",
        ModelTurnOutcome.TimedOut => "Timed out before a result was recorded",
        ModelTurnOutcome.Cancelled => "Stopped before a result was recorded",
        ModelTurnOutcome.DeniedEgress or ModelTurnOutcome.Denied => "Blocked",
        _ => "Result unknown",
    };

    // Exact binding digests and proposal/invocation IDs stay in the AuthorityAudit evidence inspector;
    // task cancellation only needs the task, generation and question tokens shown here.
    private static void AddQuestion(List<string> lines, HostQuestionRecord question)
    {
        var spec = question.Spec;
        lines.Add($"Question {question.Key.QuestionId.Value:D}: {question.Status} | revision {question.Key.Revision.Value} | expires {LocalTimeDisplay.Format(question.ExpiresAt)}");
        lines.Add($"Answer type: {Kind(spec.Kind)}");
        lines.Add(spec.Text);
        lines.AddRange(spec.Options.Select(option => $"{option.Id}: {option.Label}"));
        lines.AddRange(spec.Fields.Select(field => "Field: " + field.Label));
        var channel = question.AnswerChannel is { } origin ? " " + Channel(origin) : "";
        if (question.Draft is { } answer)
        {
            lines.Add(question.Status == QuestionStatus.Answered ? $"Answered{channel}:" : "Unsent draft answer:");
            if (!answer.Choices.IsEmpty) { lines.Add("Chosen: " + string.Join(", ", answer.Choices.Select(choice => Label(spec.Options, choice)))); }
            if (answer.Text is not null) { lines.Add(answer.Text); }
            foreach (var value in answer.Fields)
            {
                var field = spec.Fields.FirstOrDefault(candidate => string.Equals(candidate.Id, value.FieldId, StringComparison.Ordinal));
                lines.Add($"{field?.Label ?? value.FieldId}: {value.Text ?? (value.Choice is { } choice ? Label(field?.Options ?? [], choice) : "not chosen yet")}");
            }
        }
        else if (channel.Length > 0) { lines.Add($"Answered{channel}."); }
        if (question.Proposal is { } proposal)
        {
            lines.Add($"Approval: {Effect(proposal.Effect)} using {proposal.Binding.ActionId} | approval expires {LocalTimeDisplay.Format(proposal.ExpiresAt)}");
            if (proposal.Binding.Target is { } target)
            {
                lines.Add("Target: " + Target(target.Kind) + (target.Scope is { } scope ? $" | {scope} scope" : "")
                    + (target.Label is { } label ? $" | {label}" : ""));
            }
        }
        if (question.DetailsOffer is { } offer) { lines.Add($"More details were offered until {LocalTimeDisplay.Format(offer.ExpiresAt)}."); }
    }

    private static string Label(IEnumerable<QuestionOption> options, string id) =>
        options.FirstOrDefault(option => string.Equals(option.Id, id, StringComparison.Ordinal))?.Label ?? id;

    private static void AddNotice(List<string> lines, ConversationNoticeAuthority notice) =>
        lines.Add(notice.QuestionExpiresAt is { } expires
            ? $"Conversation reply waiting for your answer until {LocalTimeDisplay.Format(expires)}."
            : $"Conversation reply: {Outcome(notice.Outcome!.Value)}.");

    private static string Retention(SessionRetentionObservation observation)
    {
        var state = observation.State;
        return $"Session {state.SessionId.Value:D} | generation {observation.Generation.Value} | hold revision {observation.ExemptionAuditSequence}"
            + $"\nRetention: {(state.Perpetual ? "Keep" : "Ordinary")}. Work hold: {(observation.WorkHoldObserved ? "observed" : "not observed")}."
            + (observation.Removed ? " Removed." : "") + (state.Purged ? " Purged." : "")
            + $"\nLast activity: {LocalTimeDisplay.Format(state.LastMeaningfulActivity)}"
            + $"\nRecorded archive date: {LocalTimeDisplay.Format(state.ArchiveDue)} | deletion date: {LocalTimeDisplay.Format(state.DeleteDue)}";
    }

    internal static string History(SessionCommandResult result, bool numbered = false, int limit = SessionCommand.DefaultPageSize)
    {
        var history = result.History;
        var search = result.HistorySearch;
        var single = result.HistoryEvent;
        var session = history?.SessionId ?? search?.SessionId ?? single!.SessionId;
        var lines = new List<string> { $"Session {session.Value:D} | recorded events, not proof of external changes." };
        if (history?.Disposed == true || search?.Disposed == true) { lines.Add("Removed conversation. Only redacted records remain."); }
        if (search is not null)
        { lines.Add($"Searched {search.Scanned} records. Gaps: {search.Gaps}. Matching records too large to show: {search.OmittedMatches}."); }
        var records = history?.Records ?? search?.Records ?? [single!];
        if (records.IsEmpty) { lines.Add("No events on this page."); }
        for (var i = 0; i < records.Length; i++)
        {
            var row = records[i];
            var prefix = numbered && single is null ? (i + 1).ToString(CultureInfo.InvariantCulture) + ": " : "";
            lines.Add($"{prefix}{row.Kind} {row.Id:D} | sequence {row.Sequence} | generation {row.Generation.Value} | {row.Availability}"
                + (row.Baseline ? " (earlier history unavailable)" : ""));
            if (row.RequestId is { } request) { lines.Add($"Request {request:D}"); }
            if (row.TaskId is { } task) { lines.Add($"Task {task:D}"); }
            if (row.SourceId is { } source) { lines.Add($"Source {source:D} | revision {row.SourceRevision}"); }
            if (row.AuditSequence is { } audit) { lines.Add($"Audit record {audit}"); }
            if (row.TaskState is { } state) { lines.Add(State(state)); }
            if (row.Decision is { } decision) { lines.Add($"Decision: {decision}"); }
            if (row.QuestionStatus is { } status) { lines.Add($"Question: {status}"); }
            if (row.Question is not null) { lines.Add(row.Question); }
            lines.AddRange(row.Options.Select(option => $"{option.Id}: {option.Label}"));
            if (row.AnswerChannel is { } channel) { lines.Add($"Answer channel: {channel}"); }
            if (row.Answer is not null) { lines.Add(row.Answer); }
            lines.AddRange(row.Choices);
        }
        var next = history?.Next ?? search?.Next?.History;
        if (numbered && single is null)
        {
            if (!records.IsEmpty) { lines.Add("Use session get <number> for one event from this unchanged page."); }
            lines.Add(next is null ? "No next page." : "A next page is available. "
                + (search is null ? "Use session history selected next." : "Repeat the same search with next after the closing quote."));
        }
        else if (next is not null)
        {
            var cursor = FormattableString.Invariant($"{next.Generation.Value}:{next.Snapshot}:{next.After}");
            var pageSize = FormattableString.Invariant($"limit {limit}");
            lines.Add(search is null ? $"Next page: session history {session.Value:D} after {cursor} {pageSize}"
                : $"Next page: session search {session.Value:D} after {cursor}:{search.Next!.QueryDigest} {pageSize} \"<same query>\"");
        }
        return string.Join('\n', lines);
    }
}
