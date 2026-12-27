using System.Globalization;
using System.Text;
using Kora.Application.Presentation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Interaction;
using Serilog.Parsing;
using static Kora.EvidenceViewModel;

namespace Kora;

internal static partial class ActivityDisplay
{
    internal static string Category(EvidenceRecord record) => record.Audit?.Category switch
    {
        SecurityAuditCategory.ConfigurationWrite => "Settings change",
        SecurityAuditCategory.ResourceWrite => "Resource change",
        SecurityAuditCategory.ApplicationExecution => "Application action",
        SecurityAuditCategory.ScriptExecution => "Script execution",
        SecurityAuditCategory.SecurityApproval => "Security approval",
        SecurityAuditCategory.ProtectedOperation => "Protected operation",
        _ => DiagnosticArea(record.Category),
    };

    internal static string Context(EvidenceRecord record) => record.Host is null ? "Application activity" : "Session activity";

    // Keep the row name aligned with the visible metadata without adding IDs or raw fields.
    internal static string RowName(EvidenceRecord record, string statement, bool starting)
    {
        var (level, result) = RowLabels(record);
        var parts = new[] { starting ? "Starting record" : null, statement, level, result, Time(record) }
            .Select(part => SingleLine(part).TrimEnd('.'))
            .Where(part => part.Length != 0);
        return string.Join(". ", parts) + ".";

        static string SingleLine(string? text) => string.Join(' ',
            (text ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    // The unchanged result is always kept; a separate level label is added only when the result doesn't already show it.
    internal static (string? Level, string Result) RowLabels(EvidenceRecord record)
    {
        var result = Result(record);
        if (!IsLogRecord(record)) { return (null, result); }

        var level = record.Level is "Trace" or "Debug" or "Information" or "Warning" or "Error" or "Critical"
            ? record.Level : "Level not recorded";
        return (string.Equals(result, level, StringComparison.Ordinal) ? null : level, result);
    }

    private static bool IsLogRecord(EvidenceRecord record) => record.Audit is null
        && record.Reference.Source is EvidenceSource.Log or EvidenceSource.DailyLog;

    internal static string Result(EvidenceRecord record)
    {
        if (record.Audit is { Outcome: SecurityAuditOutcome.Succeeded }
            && record.AuthorityProvenance?.InteractionOutcome is { } stage) { return AuditRecordDetails.InteractionStage(stage); }
        return record.Audit?.Outcome == SecurityAuditOutcome.Unknown ? "Unconfirmed" : Outcome(record) is { Length: > 0 } outcome
            ? outcome : "Unconfirmed";
    }

    internal static string RowBandBrush(EvidenceRecord record) => IsLogRecord(record) ? record.Level switch
    {
        "Critical" or "Error" => "KoraErrorBrush",
        "Warning" => "KoraWarningBrush",
        "Information" => "KoraAccentBrush",
        _ => "KoraMutedForegroundBrush",
    } : record.Audit?.Outcome switch
    {
        SecurityAuditOutcome.Failed or SecurityAuditOutcome.Denied => "KoraErrorBrush",
        SecurityAuditOutcome.Cancelled => "KoraWarningBrush",
        SecurityAuditOutcome.Succeeded when record.AuthorityProvenance?.InteractionOutcome is null => "KoraSuccessBrush",
        SecurityAuditOutcome.Requested => "KoraAccentBrush",
        not null => "KoraMutedForegroundBrush",
        _ when record.Reference.Source == EvidenceSource.Link => "KoraMutedForegroundBrush",
        _ when record.Level is "Error" or "Critical" || record.Outcome == HostOperationOutcome.Failed => "KoraErrorBrush",
        _ when record.Level is "Warning" || record.Outcome == HostOperationOutcome.Cancelled => "KoraWarningBrush",
        _ when record.Outcome == HostOperationOutcome.Completed => "KoraSuccessBrush",
        _ => "KoraMutedForegroundBrush",
    };

    internal static string CopyDetails(EvidenceRecord record, string statement)
    {
        var lines = new List<string>
        {
            "Statement: " + statement, "Category: " + Category(record), "Related to: " + Context(record),
            "Result: " + Result(record), "Time (local): " + Time(record), "Source: " + SourceName(record.Reference.Source),
            $"Record ID: {record.Reference.Id.Value:D}", "Retention: " + record.Retention,
        };
        if (record.Audit is { } audit)
        {
            lines.Add("Action: " + audit.ActionId);
            lines.Add("Initiator: " + audit.Initiator);
            lines.Add($"Audit ID: {audit.CorrelationId:D}");
            if (Guid.TryParseExact(audit.TargetId, "D", out var target)) { lines.Add($"Target ID: {target:D}"); }
        }
        if (record.Host is { } host)
        {
            lines.Add($"Session ID: {host.SessionId.Value:D}");
            lines.Add($"Request ID: {host.RequestId.Value:D}");
            lines.Add($"Work item ID: {host.TaskId.Value:D}");
        }
        if (AffectedConversation(record) is { } affected) { lines.Add($"Affected session ID: {affected.Value:D}"); }
        if (record.AuditSequence is { } sequence) { lines.Add("Commit sequence: " + sequence.ToString(CultureInfo.InvariantCulture)); }
        if (record.EventId is { } eventId) { lines.Add("Event ID: " + eventId.ToString(CultureInfo.InvariantCulture)); }
        if (record.ContentOmitted) { lines.Add("Record limits: Some content did not fit on this page."); }
        if (record.AuthorityProvenance is { } provenance)
        {
            lines.Add("Trace ID: " + provenance.TraceId);
            lines.Add("Span ID: " + provenance.SpanId);
            lines.Add("Commit digest: " + provenance.CommitDigest);
            lines.Add("Intent revision: " + provenance.IntentRevision.Value.ToString(CultureInfo.InvariantCulture));
            lines.Add("Session generation: " + provenance.SessionGeneration.Value.ToString(CultureInfo.InvariantCulture));
        }
        else if (record.Trace is { } trace)
        {
            lines.Add("Trace ID: " + trace.TraceId);
            lines.Add("Span ID: " + trace.SpanId);
        }
        lines.Add("Raw fields, message templates, scopes and private payloads are not included.");
        return string.Join(Environment.NewLine, lines);
    }

    private static readonly MessageTemplateParser MessageParser = new();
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
        var summary = string.Empty;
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
            LinkedView.Request or LinkedView.Diagnostics or LinkedView.Trace or LinkedView.Segment => Statement(record),
            _ => throw new ArgumentOutOfRangeException(nameof(link)),
        };
    }

    internal static string Summary(EvidenceRecord record)
    {
        var severity = Severity(record);
        return (severity.Length == 0 ? string.Empty : severity + ": ") + Statement(record) + "\n" + Metadata(record);
    }

    internal static string Statement(EvidenceRecord record)
    {
        if (record.Audit is not null)
        {
            var details = AuditRecordDetails.Create(record);
            var reason = details.Sections.FirstOrDefault(section =>
                string.Equals(section.Heading, "Reason", StringComparison.Ordinal))?.Text;
            return details.Summary + (reason is null ? string.Empty : " " + reason);
        }
        return Explanation(record);
    }

    internal static HostId<SessionIdentity>? AffectedConversation(EvidenceRecord record)
    {
        if (record.Reference.Source != EvidenceSource.AuthorityAudit
            || record.Audit?.ActionId is not ("session.retention.archive" or "session.retention.delete")
            || record.AuthorityProvenance is not { } provenance) { return null; }
        var changes = provenance.Changes.Where(change => string.Equals(change.Kind, "session", StringComparison.Ordinal)).ToArray();
        return changes.Length == 1 && Guid.TryParseExact(changes[0].Id, "D", out var id) && id != Guid.Empty
            ? new HostId<SessionIdentity>(id) : null;
    }

    internal static string Title(EvidenceRecord record) => record.Audit is { } audit
        ? ActionName(audit.ActionId)
        : record.Reference.Source == EvidenceSource.Link
            ? record.Trace?.Name is "presentation.update" ? "Related window update" : "Related operation"
        : record.Reference.Source == EvidenceSource.Span
            ? record.Trace?.Name is "presentation.update" ? "Window update" : "Recorded operation"
        : KnownDiagnostic(record) is { } known ? known
        : !string.IsNullOrWhiteSpace(record.Text) ? DiagnosticMessage(record)
            : record.EventName ?? "Diagnostic record";

    internal static string Outcome(EvidenceRecord record)
    {
        var outcome = record.Reference.Source == EvidenceSource.Link ? "Linked"
            : record.Audit?.Outcome.ToString() ?? record.Outcome?.ToString() ?? Severity(record);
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
        var explanation = record.Reference.Source switch
        {
            EvidenceSource.Link when record.Trace?.Name is "presentation.update" =>
                "This record links to an update of Kora's windows. A link does not confirm that the update succeeded.",
            EvidenceSource.Link => "This record links two recorded operations. A link does not confirm either operation's result.",
            EvidenceSource.Span when record.Trace?.Name is "presentation.update" => record.Outcome switch
            {
                HostOperationOutcome.Completed =>
                    "Kora recorded a completed window update. This does not confirm that every window was shown.",
                HostOperationOutcome.Failed =>
                    "Kora recorded a failed window update. This record does not identify why it failed.",
                _ => "Kora recorded a window update. Its completion is not confirmed by this record.",
            },
            _ => Title(record),
        };
        var lines = new List<string> { explanation };
        if (record.Reference.Source == EvidenceSource.Span && record.Trace?.Name is not "presentation.update")
        {
            lines[0] = record.Outcome switch
            {
                HostOperationOutcome.Completed => "Kora completed a recorded operation. Its purpose isn't described in this record.",
                HostOperationOutcome.Failed => "A Kora operation failed. Its purpose and cause aren't described in this record.",
                HostOperationOutcome.Cancelled => "A Kora operation was cancelled. Earlier effects aren't confirmed as undone.",
                _ => "A Kora operation was recorded. Its purpose and completion aren't confirmed by this record.",
            };
        }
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
        if (record.Text is { } template) { lines.Add("Message template: " + template); }
        if (record.Outcome is { } outcome) { lines.Add("Recorded outcome: " + outcome); }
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

    private static string DiagnosticMessage(EvidenceRecord record)
    {
        if (record.Text is "Sessions workspace failed; exception type {ExceptionType}."
            or "Native Sessions workspace failed; exception type {ExceptionType}.")
        { return "A conversation operation failed. This record does not identify which operation or why."; }
        var message = new StringBuilder();
        foreach (var token in MessageParser.Parse(record.Text!).Tokens)
        {
            if (token is TextToken literal) { message.Append(literal.Text); continue; }
            if (token is not PropertyToken property || property.Destructuring != Destructuring.Default
                || property.Alignment is not null || property.Format is not (null or "l")
                || EvidenceFieldPolicy.IsSensitive(property.PropertyName)
                || !record.Properties.TryGetValue(property.PropertyName, out var value)
                || !TryDisplayValue(property.PropertyName, value, out var text))
            {
                return record.Level is "Error" or "Critical"
                    ? "An application error was recorded. Its message details are unavailable."
                    : "An application event was recorded. Its message details are unavailable.";
            }
            message.Append(text);
        }
        return message.ToString();
    }

    private static bool TryDisplayValue(string name, EvidenceValue value, out string text)
    {
        text = string.Empty;
        var canonical = value.CanonicalValue;
        if (canonical is null || canonical.Length > 1024 || canonical is "[redacted]") { return false; }
        switch (value.Kind)
        {
            case EvidenceValueKind.Text when name is "Operation" or "Readiness" or "Status" or "Outcome"
                or "Reason" or "StartupPhase" or "DeviceType" or "DependencyId" or "CallState":
                if (canonical.Any(character => char.IsControl(character) || character is '{' or '}' or '[' or ']')
                    || Guid.TryParse(canonical, out _)) { return false; }
                text = canonical;
                return canonical.Length != 0;
            case EvidenceValueKind.Boolean when canonical is "true" or "false":
                text = canonical;
                return true;
            case EvidenceValueKind.WholeNumber when decimal.TryParse(canonical, NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var number):
                text = number.ToString(CultureInfo.InvariantCulture);
                return true;
            case EvidenceValueKind.Real when double.TryParse(canonical, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var realNumber) && double.IsFinite(realNumber):
                text = realNumber.ToString(CultureInfo.InvariantCulture);
                return true;
            case EvidenceValueKind.Timestamp when DateTimeOffset.TryParseExact(canonical, "O",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var timestamp):
                text = LocalTimeDisplay.Format(timestamp);
                return true;
            default:
                return false;
        }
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
        "session.title.placeholder" => "Create a conversation with a temporary name",
        "session.title.provisional" => "Name a conversation from its first message",
        "session.title.generated" => "Apply a suggested conversation name",
        "session.rename" => "Rename a conversation",
        "session.retention.delete" => "Delete a conversation",
        "session.retention.archive" => "Archive a conversation",
        "host.query.version" => "Check the app version",
        _ => action.Replace('.', ' ').Replace('-', ' '),
    };
}
