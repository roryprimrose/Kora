using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using static Kora.EvidenceViewModel;

namespace Kora;

internal static class ActivityDisplay
{
    internal static string SourceName(EvidenceSource source) => source switch
    {
        EvidenceSource.AuthorityAudit => "Committed interaction audit",
        EvidenceSource.Log => "Diagnostic log",
        EvidenceSource.Audit => "Diagnostic audit copy",
        EvidenceSource.Span => "Recorded operation",
        EvidenceSource.Link => "Operation link",
        EvidenceSource.All => "Database diagnostics and audit copies only",
        EvidenceSource.DailyLog => "Daily log file",
        EvidenceSource.CombinedLog => "Database and daily logs",
        _ => $"{source} (not available here)",
    };

    internal static string PageSummary(EvidencePage page, EvidenceQuery query, bool linked = false)
    {
        var scope = SourceName(query.Source) + (query.ApplicationOnly ? " for application-only activity"
            : query.SessionId is null ? "" : " for one session");
        if (query.FromUtc is { } from) { scope += " from " + LocalTimeDisplay.Format(from); }
        if (query.UntilUtc is { } until) { scope += " to " + LocalTimeDisplay.Format(until); }
        var count = page.Records.Count;
        var summary = $"{scope}. {count} {(count == 1 ? "record" : "records")} on this page.";
        if (EvidenceViewModel.HasUnavailableSource(page, query.Source))
        {
            summary += " Unavailable source. Results may be incomplete. Check access before a fresh search.";
        }
        else
        {
            summary += page.Status switch
            {
                EvidencePageStatus.ScanLimitReached => " Search reached its scan limit. There may be more matches.",
                EvidencePageStatus.Partial => " Only part of the history is available. Missing records don't confirm an outcome.",
                EvidencePageStatus.MissingOrRemoved => " The linked record is missing or was removed.",
                EvidencePageStatus.Available when linked && count == 0 && page.Cursor is null =>
                    " No saved records match this connection. Choose Back to results to return to your selection.",
                EvidencePageStatus.Available when count == 0 && page.Cursor is null =>
                    query.RequestId is not null ? " No matching records were found for this request."
                        : " No matches in this part of the saved history. Use the X to clear filters or change the time range.",
                EvidencePageStatus.Available => string.Empty,
                _ => $" Incomplete results ({page.Status}). " + (linked ? "Choose Back to results." : "Check the source and start a fresh search."),
            };
        }
        if (page.Records.Any(record => record.ContentOmitted)) { summary += " Some content didn't fit on this page."; }
        if (page.Cursor is not null) { summary += query.Order == EvidenceOrder.NewestFirst
            ? " Load older records to continue." : " Choose Next page to continue in saved order."; }
        else if (page.Status == EvidencePageStatus.Available && !EvidenceViewModel.HasUnavailableSource(page, query.Source))
        { summary += " End of these results."; }
        return summary;
    }

    internal static string Relationship(LinkedView link, EvidenceRecord record)
    {
        var scope = link switch
        {
            LinkedView.Request => "Request outcomes · Same session, request and audit event",
            LinkedView.Diagnostics => "Supporting diagnostics · Same session and operation. A connection doesn't prove the cause.",
            LinkedView.Trace => "Trace · Records sharing this trace" + (record.Host is null ? "." : " in this session."),
            LinkedView.Segment => "Linked record · One recorded connection",
            _ => throw new ArgumentOutOfRangeException(nameof(link)),
        };
        return scope + "\nFrom: " + Summary(record);
    }

    internal static string Summary(EvidenceRecord record)
    {
        var time = record.CommittedUtc ?? record.ObservedUtc;
        var stamp = time is null ? "Time not recorded" : LocalTimeDisplay.Format(time);
        var title = record.Audit is { } audit
            ? $"{ActionName(audit.ActionId)}: {audit.Outcome}"
            : $"{record.Level ?? record.Outcome?.ToString() ?? "Observation"}: "
                + (record.EventName ?? record.Trace?.Name ?? record.Category ?? "Diagnostic event");
        return $"{title}\n{stamp} · {SourceName(record.Reference.Source)}";
    }

    internal static string Details(EvidenceRecord record) => Summary(record) + "\n" + Explanation(record);

    internal static string Explanation(EvidenceRecord record)
    {
        var summary = string.Empty;
        if (record.Audit is { } audit)
        {
            summary = audit.Initiator switch
            {
                SecurityAuditInitiator.TypedCommand => "Started by a typed command.",
                SecurityAuditInitiator.VoiceCommand => "Started by a voice command.",
                SecurityAuditInitiator.LocalUser => "Started by a local user.",
                SecurityAuditInitiator.System => "Started by the system.",
                SecurityAuditInitiator.ModelSuggestion => "Started from a model suggestion.",
                _ => string.Empty,
            };
            if (record.AuthorityProvenance?.RequestedAudit is { } request)
            { summary += $"\nOriginal request: {ActionName(request.ActionId)} ({request.Outcome})."; }
            if (record.AuthorityProvenance?.InteractionOutcome is { } decision)
            { summary += $"\nRecorded decision: {decision}."; }
            summary += audit.ReasonCode switch
            {
                "credential-like-content" => "\nThe message looked like it contained sign-in details.",
                "approve-all" => "\nThe approval policy allowed automatic approval.",
                "provider.unavailable" or "providerunavailable" => "\nThe provider was unavailable.",
                null => string.Empty,
                _ => "\nChoose View raw data to see the recorded reason code.",
            };
            if (audit.Outcome == SecurityAuditOutcome.Requested) { summary += "\nA request is not approval or completion."; }
            if (record.Reference.Source != EvidenceSource.AuthorityAudit) { summary += "\nThis copy isn't a committed interaction receipt."; }
            if (summary.Length == 0) { summary = "No further explanation was recorded for this action."; }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(record.Text)) { summary += "\n" + record.Text; }
            summary += "\nThis observation doesn't prove an action was approved.";
        }
        if (record.ContentOmitted) { summary += "\nSome content was omitted to fit the page."; }
        if (record.Retention == EvidenceSegmentStatus.ExpiredButPresent) { summary += "\nPast its deletion date, but still present."; }
        return summary.TrimStart('\n');
    }

    private static string ActionName(string action) => action switch
    {
        "conversation.submit" => "Submit a message",
        "conversation.terminal" => "Message outcome",
        "conversation.recovery" => "Recover a conversation",
        "conversation.credential-rejected" => "Message safety check",
        "conversation.draft.save" => "Save unsent text",
        "conversation.draft.clear" => "Clear unsent text",
        "approval.automatic" => "Automatic approval",
        "approval.revoke-exact" => "Revoke permission",
        "file-access.decide" => "File access decision",
        "session.file.replace" => "Replace a conversation file",
        "session.create.routing-control" => "Create a session for routing requests",
        "session.retention.delete" => "Delete a conversation",
        "session.retention.archive" => "Archive a conversation",
        "host.query.version" => "Check the app version",
        _ => action.Replace('.', ' ').Replace('-', ' '),
    };
}
