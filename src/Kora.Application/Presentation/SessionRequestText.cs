using Kora.Core.Conversation;
using Kora.Core.Dependencies;

namespace Kora.Application.Presentation;

internal static class SessionRequestText
{
    internal static string Review(SessionRequestReview review)
    {
        var target = review.Target;
        var session = target.Authority.SessionId.Value;
        var profile = review.LocalRequestProfile ?? review.RetryProviderProfile;
        var source = review.FailedSource?.Message ?? review.ExpiredSource?.Message;
        var lines = new List<string>
        {
            $"Conversation: {target.Metadata?.Name.Value ?? "Unnamed conversation"} | ID: {session:D}",
            $"Generation {target.Authority.Generation.Value} | metadata revision {target.Metadata?.Revision.Value ?? 0}",
            $"Provider: {profile?.Service.ToString() ?? review.Provider.ToString()} | original channel: {review.Origin}",
        };
        if (source is not null)
        {
            lines.Add($"New request using message {source.Sequence} ({source.Outcome}, {source.Reason}), request {source.Request.RequestId.Value:D}, task {source.Request.TaskId.Value:D}.");
        }
        if (profile is not null)
        {
            lines.Add($"This request only: account {profile.Account.Value}, catalogue revision {profile.CatalogueRevision.Value}, model {profile.Model.Value}, reasoning {profile.Reasoning.Value}, context {profile.Context.Value}.");
            lines.Add("No preferences change and no other provider will be used.");
        }
        if (review.Provider == SessionRequestReview.ProviderChoice.Claude)
        { lines.Add("Claude read-only tools: " + (review.ClaudeTools.IsEmpty ? "none" : string.Join(", ", review.ClaudeTools))); }
        lines.Add($"Nothing submitted yet. Review expires: {LocalTimeDisplay.Format(review.ExpiresAt)}. Hosted sends still need separate approval.");
        lines.Add($"Confirm: session request confirm {session:D} {review.Id:D}");
        lines.Add($"Discard: session request cancel {session:D} {review.Id:D}");
        lines.Add("Complete original message:\n" + review.Body);
        return string.Join('\n', lines);
    }

    internal static string Submission(ConversationSubmissionReceipt receipt) =>
        $"Saved in session {receipt.Message.Request.SessionId.Value:D}. No automatic retry or provider fallback."
        + $"\nTask: {SessionCommandText.State(receipt.Task.State)} | revision {receipt.Task.Revision.Value}\n" + Message(receipt.Message);

    internal static string Search(ConversationSearchPage page)
    {
        var id = page.Session.SessionId.Value;
        var lines = new List<string>
        {
            $"Session {id:D} | search: {page.Role} | scanned: {page.Scanned} | matches on this page: {page.Messages.Length}",
        };
        if (page.Next is not null) { lines.Add($"Next page: conversation search next {id:D}"); }
        lines.AddRange(page.Messages.Select(Message));
        return string.Join('\n', lines);
    }

    private static string Message(ConversationMessage message)
    {
        var request = message.Request;
        return $"Message {message.Sequence} | revision {message.Revision} | generation {message.Generation.Value} | {request.Origin} | {LocalTimeDisplay.Format(message.SubmittedAt)}"
            + $"\nRequest {request.RequestId.Value:D} | task {request.TaskId.Value:D}"
            + (message.Outcome is null ? "\nPending. Check the request in this conversation for updates."
                : $"\nHost: {message.Outcome}" + (message.Reason == ModelTurnReason.None ? "" : $" ({message.Reason})"))
            + "\nOriginal message:\n" + message.Body
            + (message.AssistantResponse is { } answer ? "\nAnswer:\n"
                + (message.IsOnDeviceAnswer ? ConversationResponse.OnDeviceAnswerNotice + "\n" : "") + answer.Body : "");
    }

    internal static string PendingReview(ConversationPendingClearSnapshot review)
    {
        var target = $"{review.Session.Value:D} {review.Id:D}";
        var lines = new List<string>
        {
            "Cancel all the waiting requests listed below? Running work, other conversations, saved messages, history, permissions and retention won't change. "
                + "Existing holds stay in place. If the list changes or a request starts or expires, review it again. Read the original messages in the conversation.",
            $"Session {review.Session.Value:D} | generation {review.Generation.Value} | original channel: {review.Origin}",
            $"Waiting requests: {review.Count}. Review expires: {LocalTimeDisplay.Format(review.ExpiresAt)}.",
        };
        lines.AddRange(review.Entries.Select(PendingEntry));
        if (review.Running is { } running) { lines.Add($"Unaffected task {running.Target.Request.TaskId.Value:D}: {running.Phase}"); }
        lines.Add($"Confirm: session pending confirm {target}");
        lines.Add($"Discard: session pending cancel {target}");
        return string.Join('\n', lines);
    }

    private static string PendingEntry(ConversationPendingClearEntry entry) =>
        $"Position {entry.Position}: message {entry.Sequence}, revision {entry.MessageRevision} | request {entry.Request.RequestId.Value:D} | task {entry.Request.TaskId.Value:D}, revision {entry.TaskRevision.Value} | expires {LocalTimeDisplay.Format(entry.ExpiresAt)}";

    internal static string PendingResult(ConversationPendingClearResult result)
    {
        var lines = new List<string> { $"Session {result.Reviewed.Session.Value:D}. Running work and saved history were not cleared." };
        if (result.Outcome is not "reviewed-pending-cancelled")
        { lines.Add("I couldn't confirm the whole operation. Check each original request in the conversation before taking more action."); }
        foreach (var item in result.Outcomes)
        {
            lines.Add($"Request {item.Entry.Request.RequestId.Value:D} | task {item.Entry.Request.TaskId.Value:D}: "
                + (item.Confirmed ? "Cancellation confirmed." : "Cancellation not confirmed.")
                + (item.RetainedState is { } state ? $" Saved state: {SessionCommandText.State(state)}." : "")
                + (item.CancellationRequested ? " Cancellation requested." : " Cancellation not requested."));
        }
        lines.Add($"Currently waiting: {result.RemainingPending.Length}. Dispatch held: {(result.DispatchHeld ? "yes" : "no")}. This count doesn't resolve unconfirmed requests.");
        lines.AddRange(result.RemainingPending.Select(PendingEntry));
        return string.Join('\n', lines);
    }
}
