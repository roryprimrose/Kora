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
    internal static string? Category(EvidenceRecord record) => record.Audit?.Category switch
    {
        SecurityAuditCategory.ConfigurationWrite => "Settings change",
        SecurityAuditCategory.ResourceWrite => "Resource change",
        SecurityAuditCategory.ApplicationExecution => "Application action",
        SecurityAuditCategory.ScriptExecution => "Script execution",
        SecurityAuditCategory.SecurityApproval => "Security approval",
        SecurityAuditCategory.ProtectedOperation => "Protected operation",
        _ when record.Reference.Source == EvidenceSource.Span => "Operation",
        _ when record.Reference.Source == EvidenceSource.Link => "Connection",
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
        if (record.Reference.Source == EvidenceSource.Span && record.Outcome == HostOperationOutcome.Completed)
        { return "Step finished"; }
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
        _ when record.Reference.Source == EvidenceSource.Span => "KoraMutedForegroundBrush",
        _ when record.Outcome == HostOperationOutcome.Completed => "KoraSuccessBrush",
        _ => "KoraMutedForegroundBrush",
    };

    internal static string CopyDetails(EvidenceRecord record, string statement)
    {
        var lines = new List<string>
        {
            "Statement: " + statement, "Category: " + (Category(record) ?? "Unknown"), "Related to: " + Context(record),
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
            LinkedView.Diagnostics when record.Reference.Source == EvidenceSource.AuthorityAudit =>
                IsRetainedAuthorityAudit(record)
                    ? "Selected audit: " + AuditRecordDetails.SelectedSummary(record)
                    : "Choose Back to results to check the original audit.",
            LinkedView.Request or LinkedView.Diagnostics or LinkedView.Trace or LinkedView.Segment => Statement(record),
            _ => throw new ArgumentOutOfRangeException(nameof(link)),
        };
    }

    internal static string Summary(EvidenceRecord record)
    {
        var severity = Severity(record);
        return (severity.Length == 0 ? string.Empty : severity + ": ") + Statement(record) + "\n" + Metadata(record);
    }

    internal static string Statement(EvidenceRecord record, EvidenceRecord? startingAudit = null)
    {
        if (record.Audit is not null)
        {
            var details = AuditRecordDetails.Create(record);
            var reason = details.Sections.FirstOrDefault(section =>
                string.Equals(section.Heading, "Reason", StringComparison.Ordinal))?.Text;
            return details.Summary + (reason is null ? string.Empty : " " + reason);
        }
        return Explanation(record, startingAudit);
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

    private static string? StepName(EvidenceRecord record) => record.Trace?.Name switch
    {
        "host.startup" => "Kora startup",
        "session.request" => "Conversation request handling",
        "policy.evaluate" => "Internal step",
        "runtime.request" => "Service request handling",
        "tool.invoke" => "Tool call",
        // Both reads and writes use this activity.
        "storage.commit" => "Storage access",
        "presentation.update" => "Window update",
        "evidence.query" => "Activity search",
        "retention.run" => "Retention check",
        "recovery.reconcile" => "Recovery check",
        _ => null,
    };

    internal static string Title(EvidenceRecord record) => record.Audit is { } audit
        ? ActionName(audit.ActionId)
        : record.Reference.Source == EvidenceSource.Link
            ? StepName(record) is { } step ? "Related " + (step is "Kora startup" ? step : step.ToLowerInvariant()) : "Related operation"
        : record.Reference.Source == EvidenceSource.Span
            ? StepName(record) ?? "Application step"
        : KnownDiagnostic(record) is { } known ? known
        : !string.IsNullOrWhiteSpace(record.Text) ? DiagnosticMessage(record)
            : UnidentifiedDiagnostic(record, "no message is available on this page.");

    private static string UnidentifiedDiagnostic(EvidenceRecord record, string limitation)
    {
        var context = StepName(record) is { } step and not "Internal step" ? step
            : DiagnosticArea(record.Category) ?? SourceName(record.Reference.Source);
        return context + ": " + limitation;
    }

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
        : record.Level is "Trace" or "Debug" or "Information" or "Warning" or "Error" or "Critical" ? record.Level
        : record.Reference.Source is EvidenceSource.Span or EvidenceSource.Link ? string.Empty : "Level not recorded";

    internal static string Time(EvidenceRecord record) => LocalTimeDisplay.Format(record.CommittedUtc ?? record.ObservedUtc);

    internal static string Metadata(EvidenceRecord record)
    {
        var stamp = Time(record);
        return (stamp.Length == 0 ? string.Empty : stamp + " · ") + SourceName(record.Reference.Source);
    }

    internal static string Details(EvidenceRecord record)
    {
        if (record.Audit is null) { return Summary(record); }
        var details = AuditRecordDetails.Create(record);
        return string.Join('\n', new[] { details.Summary }.Concat(details.Sections.Select(section => section.Text))
            .Append(details.Metadata));
    }

    internal static string Explanation(EvidenceRecord record, EvidenceRecord? startingAudit = null)
    {
        if (record.Audit is not null) { return Statement(record); }
        var explanation = record.Reference.Source switch
        {
            EvidenceSource.Link => Title(record) + ".",
            EvidenceSource.Span => StepExplanation(record, startingAudit),
            _ => Title(record),
        };
        var lines = new List<string> { explanation };
        if (record.ContentOmitted) { lines.Add("Some content did not fit on this page."); }
        if (record.Retention == EvidenceSegmentStatus.ExpiredButPresent)
        { lines.Add("Past its deletion date, but still present."); }
        else if (record.Retention is EvidenceSegmentStatus.MissingOrRemoved or EvidenceSegmentStatus.Unavailable or EvidenceSegmentStatus.RetentionUnknown)
        { lines.Add("The retained evidence is incomplete or unavailable."); }
        return string.Join("\n", lines);
    }

    private static bool IsRetainedAuthorityAudit(EvidenceRecord record) =>
        record is { Reference.Source: EvidenceSource.AuthorityAudit, Host: not null, Audit: { } audit,
            Retention: EvidenceSegmentStatus.Present, ContentOmitted: false, AuthorityProvenance: { } provenance }
        && record.Reference.Id.Value == audit.CorrelationId && record.CorrelationId == audit.CorrelationId
        && record.ApprovalId == audit.ApprovalId && record.AuditSequence == provenance.Sequence
        && (audit.AutomaticApproval is null || audit.AutomaticApproval.Request == record.Host)
        && TraceSnapshot.IsValidW3CId(provenance.TraceId, 32) && TraceSnapshot.IsValidW3CId(provenance.SpanId, 16);

    private static bool MatchesAuthorityStep(EvidenceRecord step, EvidenceRecord origin) =>
        step.Trace is { Source: "Kora.Application", Name: "policy.evaluate" } trace
        && origin.AuthorityProvenance is { } provenance
        && step.Host == origin.Host && step.CorrelationId == origin.CorrelationId && step.ApprovalId == origin.ApprovalId
        && string.Equals(trace.TraceId, provenance.TraceId, StringComparison.Ordinal)
        && string.Equals(trace.SpanId, provenance.SpanId, StringComparison.Ordinal);

    internal static bool HasOnlyStepTiming(EvidenceRecord step, EvidenceRecord origin) =>
        step is { Reference.Source: EvidenceSource.Span, Trace.Name: "policy.evaluate", Outcome: HostOperationOutcome.Completed,
            Retention: EvidenceSegmentStatus.Present, ContentOmitted: false, Audit: null }
        && IsRetainedAuthorityAudit(origin) && !MatchesAuthorityStep(step, origin);

    private static string StepExplanation(EvidenceRecord step, EvidenceRecord? original)
    {
        // A policy span alone does not identify an audit write or the action's outcome.
        if (step is { Outcome: HostOperationOutcome.Completed, ContentOmitted: false, Retention: EvidenceSegmentStatus.Present }
            && original is not null && IsRetainedAuthorityAudit(original) && MatchesAuthorityStep(step, original))
        {
            return original.Audit!.Outcome switch
            {
                SecurityAuditOutcome.Requested => "Kora recorded the request, not its outcome.",
                SecurityAuditOutcome.Denied => "Kora recorded the denial.",
                SecurityAuditOutcome.Failed => "Kora recorded the failure.",
                SecurityAuditOutcome.Cancelled => "Kora recorded the cancellation.",
                SecurityAuditOutcome.Unknown => "Kora recorded an unconfirmed outcome.",
                _ when original.AuthorityProvenance!.InteractionOutcome == HostInteractionOutcome.Approved
                    || original.Audit.ActionId is "approval.automatic" =>
                    "Kora recorded the approval, not completion of the action.",
                _ => "Kora recorded the audit entry.",
            };
        }
        if (step is { Outcome: HostOperationOutcome.Completed, ContentOmitted: false, Retention: EvidenceSegmentStatus.Present,
                Host: not null, Trace: { Source: "Kora.Application", Name: "policy.evaluate" } trace }
            && original is { Reference.Source: EvidenceSource.Audit, Audit: { } audit, ContentOmitted: false,
                Retention: EvidenceSegmentStatus.Present, Category: "Kora.Application.Auditing.LoggerSecurityAuditLog" }
            && original.EventId == (audit.Outcome is SecurityAuditOutcome.Failed or SecurityAuditOutcome.Denied ? 151 : 150)
            && original.Host == step.Host && original.Trace == trace
            && TraceSnapshot.IsValidW3CId(trace.TraceId, 32) && TraceSnapshot.IsValidW3CId(trace.SpanId, 16)
            && original.CorrelationId == audit.CorrelationId && step.CorrelationId == audit.CorrelationId
            && original.ApprovalId == audit.ApprovalId && step.ApprovalId == audit.ApprovalId)
        {
            return audit.Outcome switch
            {
                SecurityAuditOutcome.Failed when audit.ActionId is "configuration.speech-input-profile" =>
                    "Kora recorded the failed speech input change. Only the logging step finished.",
                SecurityAuditOutcome.Failed => "The action failed. Kora finished recording the failure.",
                SecurityAuditOutcome.Denied => "The action was blocked. Kora finished recording the decision.",
                SecurityAuditOutcome.Cancelled => "Kora finished recording the cancellation. Earlier effects may remain.",
                SecurityAuditOutcome.Requested => "Kora recorded the request. This does not confirm the action ran.",
                SecurityAuditOutcome.Unknown => "Kora recorded an unconfirmed outcome.",
                _ => "Kora finished recording the audit entry. This is not a second action.",
            };
        }
        var name = Title(step);
        return step.Outcome switch
        {
            HostOperationOutcome.Completed => name + " finished.",
            HostOperationOutcome.Failed => name + " failed.",
            HostOperationOutcome.Cancelled => name + " was cancelled.",
            _ => name + " was not confirmed.",
        };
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
        var message = new StringBuilder();
        foreach (var token in MessageParser.Parse(record.Text!).Tokens)
        {
            if (token is TextToken literal) { message.Append(literal.Text); continue; }
            if (token is not PropertyToken property || property.Destructuring != Destructuring.Default
                || property.Alignment is not null || property.Format is not (null or "l")
                || EvidenceFieldPolicy.IsSensitive(property.PropertyName))
            {
                return UnidentifiedDiagnostic(record, "the message contains a field Kora can't show.");
            }
            if (!record.Properties.TryGetValue(property.PropertyName, out var value))
            { return UnidentifiedDiagnostic(record, "a field needed to show the message is missing."); }
            if (!TryDisplayValue(property.PropertyName, value, out var text))
            { return UnidentifiedDiagnostic(record, "the message contains a value Kora can't show."); }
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
                or "DeviceType" or "CallState":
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

    private static readonly Dictionary<string, string> AppearanceChanges = Kora.Core.Configuration.AppearanceOptionRegistry.Options
        .ToDictionary(option => option.AuditAction, option => option.Description + " change", StringComparer.Ordinal);

    internal static string ActionName(string action) => action switch
    {
        "conversation.submit" => "Submit a message",
        "conversation.execution" => "Process a message",
        "conversation.answer" => "Message reply",
        "conversation.terminal" => "Message outcome",
        "conversation.recovery" => "Recover a conversation",
        "conversation.credential-rejected" => "Message safety check",
        "conversation.draft.save" => "Save unsent text",
        "conversation.draft.clear" => "Clear unsent text",
        "conversation.cancel-request" => "Request cancellation of a message",
        "conversation.check-in" => "Check on work in progress",
        "conversation.check-in-answer" => "Reply to a progress check",
        "conversation.kora-entry" => "Saving a Kora message",
        "conversation.voice-readback" => "Reading a message aloud",
        "configuration.assistant-name" => "Assistant name change",
        "configuration.microphone" => "Microphone change",
        "configuration.listening-enabled" => "Enabling listening",
        "configuration.voice-consent" => "Microphone permission change",
        "configuration.voice-selection" => "Voice selection",
        "configuration.speech-provider" => "Speech service change",
        "configuration.speech-summary-words" or "configuration.speech-summary-sentences" => "Spoken summary limit change",
        "configuration.speech-text" => "Speech text display change",
        "configuration.speech-caption-dismissal-delay" => "Caption display time change",
        "configuration.speech-caption-placement" => "Caption position change",
        "configuration.speech-caption-word-emphasis" => "Caption highlighting change",
        "configuration.manual-call" => "Manual call status change",
        "configuration.call-aware-policy" => "Call behavior change",
        "configuration.manual-startup-presentation" => "Startup display change",
        "configuration.presence-position" => "Presence position change",
        "configuration.reduced-motion" => "Reduced motion change",
        "configuration.muted-output-visual-fallback" => "Visual replies while muted",
        "configuration.call-voice-activation-voice-enablement" => "Voice activation during calls",
        "configuration.model-execution" => "AI service access change",
        "configuration.provider-profile" or "configuration.provider-profile.model" => "Default model change",
        "configuration.provider-profile.reasoning" => "Model reasoning change",
        "configuration.provider-profile.context" => "Model context change",
        "configuration.preapproved-uri" => "Preapproved web address change",
        "configuration.routing-advice" => "Request routing advice change",
        "configuration.ordinary-turn-deadline" or "configuration.conversation-execution-maximum" => "Message time limit change",
        "configuration.queue-active-budget-minutes" or "configuration.queue-execution-slots"
            or "configuration.queue-pending-lifetime-minutes" or "configuration.queue-pending-per-session" => "Pending work limit change",
        "configuration.speech-input-profile" => "Change speech input",
        "configuration.audio-output" => "Speaker change",
        "configuration.playback-volume" => "Playback volume change",
        "configuration.listening-disabled" => "Listening preference change",
        "configuration.foreground-ptt-shortcut" => "Push-to-talk shortcut change",
        "configuration.global-ptt-shortcut" => "System-wide push-to-talk shortcut change",
        "configuration.in-call-feedback" => "Call feedback change",
        "configuration.communication-activity" => "Call detection change",
        "configuration.automatic-voice-replies" => "Automatic spoken reply change",
        "configuration.windows-speech-rate" => "Windows voice speed change",
        "configuration.voice-capture-timing" => "Voice timing change",
        "configuration.voice-routing" => "Voice routing change",
        "configuration.markdown-display" => "Markdown display change",
        "configuration.detail-presentation" => "Details display change",
        "configuration.response-output" => "Reply output change",
        "configuration.provider-mode" => "AI service mode change",
        "configuration.start-at-logon" => "Startup at sign-in change",
        "configuration.session-retention" => "Conversation retention change",
        "configuration.sqlite-diagnostic-retention" => "Diagnostic retention change",
        "configuration.audit-retention" => "Audit retention change",
        "configuration.notices-quiet-hours" => "Quiet hours change",
        "configuration.prompt-submission-defaults" => "Message submission settings change",
        "configuration.artifact-sources" => "Customization source change",
        "configuration.knowledge-capture-limits" => "Knowledge source limits change",
        "model.turn" => "AI request",
        "model.policy" => "AI permission check",
        "model.context.local" => "Local context request",
        "model.app-profile" => "Default AI settings",
        "model.copilot.sign-in" => "GitHub Copilot sign-in",
        "model.copilot.sign-out" => "GitHub Copilot sign-out",
        "model.copilot.catalogue-refresh" => "GitHub Copilot model list refresh",
        "model.copilot.credential-use" => "Using the saved GitHub Copilot sign-in",
        "model.copilot.credential-rejected" => "Removal of rejected GitHub Copilot sign-in",
        "model.copilot.lease-renew" or "model.copilot.token-refresh" => "GitHub Copilot sign-in renewal",
        "model.claude.sign-in" => "Claude sign-in",
        "model.claude.sign-out" => "Claude sign-out",
        "model.claude.catalogue-refresh" => "Claude model list refresh",
        "model.claude.credential-use" => "Using the saved Claude sign-in",
        "model.claude.credential-rejected" => "Removal of rejected Claude sign-in",
        "model.claude.lease-renew" => "Claude sign-in renewal",
        "model.selection" => "Model selection",
        "model.handoff" => "AI service handoff",
        "model.copilot.transmission" => "Sending to GitHub Copilot",
        "model.claude.transmission" => "Sending to Claude",
        "network.open-external-browser" => "Opening a web page in the browser",
        "network.get-web-page" => "Reading a web page",
        "network.summarize-web-result" => "Web page summary",
        "result.exact-answer.export" => "Answer export",
        "clipboard.explain" => "Clipboard explanation",
        "clipboard.source-use" => "Permission to use clipboard text",
        "file.answer.local" or "file.answer.selected-revision" => "Answer from a file",
        "file.preview.admit" or "folder.preview.admit" => "Permission to use a preview",
        "file.preview.local" or "file.preview.select" or "file.preview.refresh" => "File preview",
        "folder.preview.select" or "folder.preview.refresh" => "Folder preview",
        "file.search.local" or "file.search.selected-revision" => "File search",
        "folder.answer.local" or "folder.answer.review" or "folder.answer.selected-revision" => "Answer from a folder",
        "folder.search.local" or "folder.search.selected-revision" => "Folder search",
        "attachment.catalogue.prepare" or "attachment.catalogue.search" => "Attachment search",
        "definition.instruction.save" => "Saving instructions",
        "definition.instruction.delete" => "Deleting instructions",
        "definition.instruction.rename" or "definition.instruction.recover-rename" => "Renaming instructions",
        "definition.prompt.prepare" => "Preparing a prompt",
        "definition.prompt.save" => "Saving a prompt",
        "definition.prompt.delete" => "Deleting a prompt",
        "definition.prompt.rename" or "definition.prompt.recover-rename" => "Renaming a prompt",
        "definition.agent.create" => "Creating an agent",
        "definition.agent.update" => "Updating an agent",
        "definition.owned-skill.create" => "Creating a skill",
        "definition.owned-skill.delete" => "Deleting a skill",
        "definition.owned-skill.rename" or "definition.owned-skill.recover-rename" => "Renaming a skill",
        "definition.use.allow" or "definition.use.disable" => "Permission to use a customization",
        "skills.source.register" or "skills.source.unregister" => "Skill source change",
        "skills.read-consent" => "Permission to read shared skills",
        "skills.references.read" or "skills.selected.read" => "Reading skill files",
        "skills.revision.invoke" or "skills.owned-revision.invoke" or "skills.tool-revision.invoke"
            or "skills.mcp-revision.invoke" or "skills.observation-step.invoke" => "Skill request",
        "skills.revision.enable" or "skills.owned-revision.enable" or "skills.tool-revision.enable" => "Enabling a skill",
        "agents.revision.invoke" => "Agent request",
        "mcp.use" or "mcp.exchange" => "MCP tool request",
        "mcp.process.launch" => "Starting an MCP server",
        "mcp.process.cleanup" => "Stopping an MCP server",
        "details.offer.admit" => "Permission to show details",
        "details.offer.read" => "Reading details",
        "details.offer.retire" => "Withdrawing an offer of details",
        "details.offer.complete" => "Saving the result of a details offer",
        "call.manual.on" or "call.manual.off" => "Manual call status change",
        "local-event.defer" => "Postponing a notice",
        "local-event.dismiss" => "Dismissing a notice",
        "local-event.observe" => "Checking for local notices",
        "local-event.routine-quiet.clear" or "local-event.routine-quiet.on" => "Temporary quiet setting change",
        "local-event.suppression" or "local-event.quiet-suppression" => "Withholding a notice",
        "local-model.install" => "On-device AI installation",
        "powershell.install" => "PowerShell installation",
        "copilot.cli.install" => "GitHub Copilot CLI installation",
        "speech-provider.install" => "Speech service installation",
        "speech-provider.remove" => "Speech service removal",
        "application.restart" => "Restarting Kora",
        "computer.restart" or "power.restart" => "Computer restart request",
        "computer.shutdown" or "power.shutdown" => "Computer shutdown request",
        "session.lock" => "Locking Windows",
        "script.run" => "Script run",
        "maintenance.check" => "Update check",
        "maintenance.start-installer" => "Starting setup",
        "maintenance.open-release" => "Opening the release page",
        "maintenance.settings" or "maintenance.channel" or "maintenance.interval" => "Update settings change",
        "maintenance.snooze" => "Postponing an update",
        "maintenance.review" => "Update review",
        "speech.interrupt" => "Stopping speech",
        "speech.read-once" or "speech.call-once" => "Reading a reply aloud",
        "speech.call-once.review" => "Review of speech during a call",
        "approval.cancel-reply" => "Cancellation of an approval reply",
        "approval.automatic" => "Automatic approval",
        "approval.present" => "Approval review",
        "approval.confirm" => "Approval confirmation",
        "approval.consume" => "Use of an approval",
        "approval.revoke" or "approval.revoke-exact-batch" => "Permission withdrawal",
        "approval.tool-grant" => "Tool permission",
        "approval.web-page-access" or "approval.web-page-once" => "Web page permission",
        "approval.mcp-once" or "approval.mcp-revalidate" or "approval.mcp-declined" => "MCP tool permission review",
        "file-access.automatic" => "Automatic file permission",
        "file-access.deny" => "File access refusal",
        "file-access.use" => "Use of a file permission",
        "file-access.narrow" => "File permission restriction",
        "file-access.revoke" or "file-access.revoke-batch" or "file-access.content-revoke" => "File permission withdrawal",
        "file-access.release-run" => "Release of temporary file access",
        "question.create" => "New question",
        "question.cancel" => "Question cancellation",
        "question.draft" => "Draft answer",
        "question.review" or "question.voice-review" => "Answer review",
        "question.revise" => "Answer change",
        "question.submit" or "question.voice-submit" => "Answer submission",
        "queue.enqueue.version" or "queue.enqueue.fixed-read" => "Adding a request to pending work",
        "queue.admit.version" or "queue.admit.fixed-read" => "Permission to start pending work",
        "queue.receipt.version" or "queue.receipt.fixed-read" => "Saving the result of pending work",
        "queue.cancel-selected" => "Pending work cancellation",
        "queue.clear" => "Clearing pending work",
        "queue.remove" => "Removing a pending item",
        "queue.move-up" or "queue.move-down" => "Pending work order change",
        "queue.pause" => "Pausing pending work",
        "queue.resume" => "Resuming pending work",
        "queue.requeue-expired" => "Replacement of expired pending work",
        "automation.create" => "Automation creation",
        "automation.edit" => "Automation change",
        "automation.delete" => "Automation deletion",
        "automation.pause" => "Pausing an automation",
        "automation.resume" => "Resuming an automation",
        "automation.runnow" => "Manual automation request",
        "automation.claim" => "Reserving a scheduled run",
        "automation.skip" => "Skipping a scheduled run",
        "automation.missed" => "Recording a missed automation",
        "automation.bind" => "Linking an automation to a conversation",
        "automation.finish" => "Saving an automation result",
        "automation.interrupted" => "Recording an interrupted automation",
        "memory.mutate" => "Conversation memory change",
        "memory.context.read" => "Reading conversation memories",
        "authority.snapshot" => "Conversation permission check",
        "sessions.get" => "Reading conversation details",
        "sessions.list" => "Listing conversations",
        "session.output.visible" => "Recording a visible reply",
        "session.reply.delivery" => "Reply delivery",
        "session.bundled.fixed.admit" => "Permission to use a built-in action",
        "session.context.local.admit" => "Permission to use local context",
        "session.instruction-scope.apply" or "session.instruction-scope.stop" => "Conversation instruction change",
        "task.admit.version" => "Permission to check the app version",
        "task.wait.version" => "Waiting to check the app version",
        "task.cancel.wait" => "Cancelling a waiting request",
        "session.create" or "session.create.named" => "New conversation",
        "session.create.bundled-control" or "session.create.shared-skill-control" or "session.create.owned-skill-control" => "Creating a conversation for skills",
        "session.create.instruction-control" => "Creating a conversation for instructions",
        "session.create.automation-control" => "Creating a conversation for automations",
        "session.create.manual-call-control" => "Creating a conversation for call controls",
        "session.create.maintenance-control" => "Creating a conversation for updates",
        "session.create.exact-grant-control" => "Creating a conversation for permissions",
        "session.create.diagnostic-retention-control" or "session.create.audit-retention-control" => "Creating a conversation for retention settings",
        "session.permission.set" => "Conversation permission change",
        "session.answer-review.set" => "Answer review change",
        "session.answer-context.read" => "Reading conversation context",
        "session.done" => "Marking a conversation as Done",
        "session.resume" => "Restoring a conversation",
        "session.remove" => "Conversation removal",
        "session.disposition" => "Conversation status change",
        "session.notice.record" => "Saving a conversation notice",
        "session.notice.change" => "Conversation notice change",
        "session.retention.perpetual" => "Conversation expiry change",
        "session.retention.apply-now" or "session.retention.apply-now.cancelled" => "Applying conversation retention",
        "session.source.bind" => "Adding a knowledge source to a conversation",
        "session.source.detach" => "Removing a knowledge source from a conversation",
        "session.source.open" => "Opening a knowledge source",
        "session.file.attach" => "Attaching a file",
        "session.file.remove" or "session.file.remove-review" or "session.file.remove-current" or "session.file.remove-metadata" => "Attachment removal",
        "session.file.read" => "Reading an attachment",
        "session.file.search" or "session.file.search.local" => "Attachment search",
        "session.attachment.answer.local" or "session.attachment.answer.review" => "Answer from an attachment",
        "approval.revoke-exact" => "Revoke permission",
        "file-access.decide" => "File access decision",
        "session.file.replace" => "Replace a conversation file",
        "session.create.routing-control" => "Create a session for routing requests",
        "session.create.logon-startup-control" => "Create a conversation for startup settings",
        "session.create.audio-control" => "Create a conversation for audio controls",
        "session.provider-profile" => "Change AI settings",
        "session.logs.read" => "Reading conversation logs",
        "session.request-audit.read" => "Reading the message audit",
        "session.metadata.search" => "Conversation search",
        "session.conversation.open" => "Opening a conversation",
        "session.retention.preview" => "Conversation retention preview",
        "retention.audit-impact-preview" => "Audit retention preview",
        "retention.diagnostic-impact-preview" => "Diagnostic retention preview",
        "session.title.placeholder" => "Create a conversation with a temporary name",
        "session.title.provisional" => "Name a conversation from its first message",
        "session.title.generated" => "Apply a suggested conversation name",
        "session.rename" => "Rename a conversation",
        "session.retention.delete" => "Delete a conversation",
        "session.retention.archive" => "Archive a conversation",
        "host.query.version" => "Check the app version",
        _ => AppearanceChanges.GetValueOrDefault(action, "Unidentified action"),
    };
}
