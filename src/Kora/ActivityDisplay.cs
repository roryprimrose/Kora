using Kora.Application.Presentation;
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
        var count = page.Records.Count;
        var summary = count == 0 ? string.Empty : $"{count} {(count == 1 ? "record" : "records")}.";
        if (EvidenceViewModel.HasUnavailableSource(page, query.Source))
        {
            summary += linked
                ? " Some sources are unavailable. These results are incomplete. Choose Back to results."
                : " Some sources are unavailable. These results are incomplete. Choose Refresh for a fresh search.";
        }
        else
        {
            summary += page.Status switch
            {
                EvidencePageStatus.ScanLimitReached => " Search reached its scan limit. There may be more matches.",
                EvidencePageStatus.Partial => " Results are incomplete. Missing records don't confirm an outcome.",
                EvidencePageStatus.MissingOrRemoved => " The linked record is missing or was removed.",
                EvidencePageStatus.Available when linked && count == 0 && page.Cursor is null =>
                    " No records match this connection. Choose Back to results.",
                EvidencePageStatus.Available when count == 0 && page.Cursor is null =>
                    query.RequestId is not null ? " No matching records were found for this request."
                        : " No matches. Change the filters, then choose Refresh.",
                EvidencePageStatus.Available => string.Empty,
                _ => " These results are incomplete. " + (linked ? "Choose Back to results." : "Choose Refresh for a fresh search."),
            };
        }
        if (page.Records.Any(record => record.ContentOmitted)) { summary += " Some content didn't fit on this page."; }
        if (page.DailyReport is { IngestionGaps: > 0 }) { summary += " Saved activity has recorded gaps. These results are incomplete."; }
        if (page.Cursor is not null) { summary += " More records are available."; }
        return summary.TrimStart();
    }

    internal static string Relationship(LinkedView link, EvidenceRecord record)
    {
        return link switch
        {
            LinkedView.Request or LinkedView.Diagnostics or LinkedView.Trace or LinkedView.Segment => Title(record),
            _ => throw new ArgumentOutOfRangeException(nameof(link)),
        };
    }

    internal static string Summary(EvidenceRecord record)
    {
        var outcome = record.Audit is not null ? Outcome(record) : record.Outcome?.ToString() ?? string.Empty;
        var severity = Severity(record);
        return (severity.Length == 0 ? string.Empty : severity + ": ") + Title(record)
            + (record.Audit is null && record.EventName is { } name ? " · " + name : string.Empty)
            + (outcome.Length == 0 ? string.Empty : ": " + outcome) + "\n" + Metadata(record);
    }

    internal static string Title(EvidenceRecord record) => record.Audit is { } audit
        ? ActionName(audit.ActionId)
        : !string.IsNullOrWhiteSpace(record.Text) ? record.Text
            : record.EventName ?? record.Trace?.Name ?? record.Category ?? "Diagnostic event";

    internal static string Outcome(EvidenceRecord record)
    {
        var outcome = record.Audit?.Outcome.ToString() ?? record.Outcome?.ToString() ?? Severity(record);
        if (record.AuthorityProvenance?.InteractionOutcome is { } stage)
        {
            var interaction = AuditRecordDetails.InteractionStage(stage);
            if (!string.Equals(outcome, interaction, StringComparison.Ordinal)) { outcome += " · " + interaction; }
        }
        return outcome;
    }

    internal static string Severity(EvidenceRecord record) => record.Audit is not null ? string.Empty
        : record.Level ?? (record.Reference.Source is EvidenceSource.Span or EvidenceSource.Link ? "Operation" : "Observation");

    internal static string Time(EvidenceRecord record) => LocalTimeDisplay.Format(record.CommittedUtc ?? record.ObservedUtc);

    internal static string Metadata(EvidenceRecord record)
    {
        var stamp = Time(record);
        return (stamp.Length == 0 ? string.Empty : stamp + " · ") + SourceName(record.Reference.Source);
    }

    internal static string Details(EvidenceRecord record) => Summary(record) + "\n" + Explanation(record);

    internal static string Explanation(EvidenceRecord record)
    {
        if (record.Audit is not null) { return AuditRecordDetails.Create(record).Summary; }
        var lines = new List<string> { Title(record) };
        if (record.Reference.Source == EvidenceSource.Span && record.Outcome is { } outcome)
        { lines.Add("Recorded operation: " + outcome + "."); }
        if (record.ContentOmitted) { lines.Add("Some content did not fit on this page."); }
        if (record.Retention == EvidenceSegmentStatus.ExpiredButPresent)
        { lines.Add("Past its deletion date, but still present."); }
        else if (record.Retention is EvidenceSegmentStatus.MissingOrRemoved or EvidenceSegmentStatus.Unavailable or EvidenceSegmentStatus.RetentionUnknown)
        { lines.Add("The retained evidence is incomplete or unavailable."); }
        return string.Join("\n", lines);
    }

    internal static string References(EvidenceRecord record)
    {
        var lines = new List<string> { SourceName(record.Reference.Source), $"Record: {record.Reference.Id.Value:D}", $"Retention: {record.Retention}" };
        if (Time(record) is { Length: > 0 } time) { lines.Add(time); }
        if (record.EventName is { } name) { lines.Add("Event: " + name); }
        if (record.EventId is { } id) { lines.Add("Event ID: " + id); }
        if (record.Category is { } category) { lines.Add("Source: " + category); }
        if (record.Level is { } level) { lines.Add("Severity: " + level); }
        if (record.ExceptionType is { } exception) { lines.Add("Exception type: " + exception); }
        if (record.Host is { } host)
        {
            lines.Add($"Conversation: {host.SessionId.Value:D}");
            lines.Add($"Request: {host.RequestId.Value:D}");
            lines.Add($"Work item: {host.TaskId.Value:D}");
        }
        if (record.Trace is { } trace) { lines.Add($"Operation: {trace.Name}\nTrace: {trace.TraceId}\nSpan: {trace.SpanId}"); }
        foreach (var property in record.Properties)
        { lines.Add($"{property.Key} ({property.Value.Kind}): {property.Value.CanonicalValue}"); }
        if (record.Scopes is { } scopes)
        {
            foreach (var scope in scopes)
            {
                foreach (var property in scope)
                { lines.Add($"Scope {property.Key} ({property.Value.Kind}): {property.Value.CanonicalValue}"); }
            }
        }
        return string.Join("\n", lines);
    }

    internal static string ActionName(string action) => action switch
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
        "session.create.logon-startup-control" => "Create a conversation for startup settings",
        "session.create.audio-control" => "Create a conversation for audio controls",
        "session.provider-profile" => "Change AI settings",
        "session.retention.delete" => "Delete a conversation",
        "session.retention.archive" => "Archive a conversation",
        "host.query.version" => "Check the app version",
        _ => action.Replace('.', ' ').Replace('-', ' '),
    };
}
