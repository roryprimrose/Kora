using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Interaction;

namespace Kora;

internal sealed record AuditRecordDetails(string Action, string Result, string Summary, string Metadata,
    IReadOnlyList<AuditDetailSection> Sections, string References)
{
    internal static AuditRecordDetails Create(EvidenceRecord record)
    {
        var audit = record.Audit ?? throw new ArgumentException("A typed audit record is required.", nameof(record));
        var sections = new List<AuditDetailSection>();
        if (Reason(audit.ReasonCode) is { } reason) { sections.Add(new("Reason", reason)); }
        var provenance = record.AuthorityProvenance;
        if (provenance?.InteractionOutcome is { } decision)
        {
            sections.Add(new("Decision", decision switch
            {
                HostInteractionOutcome.Approved => "Allowed. This is a recorded approval, not confirmation that the operation finished.",
                HostInteractionOutcome.Presented => "Shown for review.",
                HostInteractionOutcome.Drafted => "A draft was prepared.",
                HostInteractionOutcome.Answered => "An answer was recorded.",
                HostInteractionOutcome.Consumed => "The recorded decision was used.",
                _ => InteractionStage(decision) + ".",
            }));
        }
        if (provenance?.RequestedAudit is { } request
            && !string.Equals(request.ActionId, audit.ActionId, StringComparison.Ordinal))
        { sections.Add(new("Linked request", ActivityDisplay.ActionName(request.ActionId) + ": " + request.Outcome + ".")); }
        if (provenance?.QueueMoveReceipt is { } move)
        { sections.Add(new("Pending work", $"The move receipt places the item {(move.Up ? "before" : "after")} its adjacent item.")); }
        if (provenance?.QueueCancelReceipt is { } cancel)
        { sections.Add(new("Pending work", $"The cancellation receipt includes {cancel.Entries.Length} pending items.")); }
        if (provenance?.QueueRequeueReceipt is not null)
        { sections.Add(new("Pending work", "An expired pending item was replaced by a fresh item, without replaying its request.")); }
        if (audit.AutomaticApproval is { } automatic)
        {
            var effect = automatic.Effect switch
            {
                HostOperationEffect.BoundedRead => "Limited read",
                HostOperationEffect.BoundedWrite => "Limited write",
                HostOperationEffect.VoiceOrCallSettings => "Voice or call settings",
                _ => throw new ArgumentOutOfRangeException(nameof(record)),
            };
            sections.Add(new("Approval", $"Approve all allowed automatic approval for: {effect}. This is a past decision, not current permission."));
        }
        if (record.ContentOmitted)
        { sections.Add(new("Record limits", "Some content did not fit on this page.")); }
        if (record.Retention != EvidenceSegmentStatus.Present)
        {
            sections.Add(new("Retention", record.Retention switch
            {
                EvidenceSegmentStatus.ExpiredButPresent => "Past its deletion date, but still present.",
                EvidenceSegmentStatus.MissingOrRemoved => "Linked evidence is missing or was removed. The action outcome cannot be inferred from its absence.",
                EvidenceSegmentStatus.RetentionUnknown => "Retention was not confirmed; complete evidence is not established.",
                EvidenceSegmentStatus.Unavailable => "Retained evidence is unavailable; complete evidence is not established.",
                _ => throw new ArgumentOutOfRangeException(nameof(record)),
            }));
        }
        if (record.Reference.Source != EvidenceSource.AuthorityAudit)
        { sections.Add(new("Source", "Diagnostic audit copy, not a committed interaction receipt.")); }
        return new(ActivityDisplay.ActionName(audit.ActionId), audit.Outcome.ToString(), SummaryFor(record),
            ActivityDisplay.Metadata(record), sections, TechnicalReferences(record, audit));
    }

    private static string SummaryFor(EvidenceRecord record)
    {
        var audit = record.Audit!;
        var subject = audit.ActionId switch
        {
            "session.provider-profile" => record.AuthorityProvenance?.Changes.Any(change =>
                string.Equals(change.Kind, "session-provider-profile", StringComparison.Ordinal)) == true
                && audit.Outcome == SecurityAuditOutcome.Requested
                    ? "saving a conversation's AI settings" : "a change to a conversation's AI settings",
            "session.title.placeholder" => "a new conversation with a temporary name",
            "session.create.named" or "session.create" => "a new conversation",
            "session.title.provisional" => "a conversation name based on its first message",
            "session.title.generated" => "an automatically suggested conversation name",
            "session.rename" => "a conversation name change",
            "session.retention.archive" => "archiving a conversation",
            "session.retention.delete" => "deleting a conversation",
            "session.create.logon-startup-control" => "a control conversation for startup settings",
            "session.create.audio-control" => "a control conversation for audio controls",
            "session.create.routing-control" => "a control conversation for routing requests",
            "approval.automatic" => "automatic approval",
            "conversation.submit" => "a message submission",
            "conversation.draft.save" => "saving unsent text",
            "conversation.draft.clear" => "clearing unsent text",
            _ => ActivityDisplay.ActionName(audit.ActionId),
        };
        var named = char.ToUpperInvariant(subject[0]) + subject[1..];
        if (audit.Outcome == SecurityAuditOutcome.Succeeded && record.AuthorityProvenance?.InteractionOutcome is { } stage)
        {
            if (stage == HostInteractionOutcome.Approved) { return named + " was allowed. This receipt records approval, not completion."; }
            if (stage == HostInteractionOutcome.Presented) { return named + " was shown for review."; }
            if (stage == HostInteractionOutcome.Drafted) { return "A draft was prepared for " + subject + "."; }
        }
        if (audit.Outcome == SecurityAuditOutcome.Succeeded && audit.ActionId is
            "session.create.logon-startup-control" or "session.create.audio-control" or "session.create.routing-control")
        {
            return "Kora created " + subject.Replace("a control conversation", "a conversation", StringComparison.Ordinal)
                + ". This record does not confirm a change to those settings.";
        }
        if (audit.Outcome == SecurityAuditOutcome.Succeeded)
        {
            var completed = audit.ActionId switch
            {
                "session.retention.archive" => audit.Initiator == SecurityAuditInitiator.System
                    ? "Kora automatically archived a conversation." : "Kora archived a conversation.",
                "session.retention.delete" => audit.Initiator == SecurityAuditInitiator.System
                    ? "Kora automatically deleted a conversation." : "Kora deleted a conversation.",
                "session.title.placeholder" => "Kora created a new conversation with a temporary name.",
                "session.create.named" or "session.create" => "Kora created a conversation.",
                "session.title.provisional" => "Kora named a conversation from its first message.",
                "session.title.generated" => "Kora applied an automatically suggested conversation name.",
                "session.rename" => "Kora renamed a conversation.",
                "session.provider-profile" => "Kora changed a conversation's AI settings. The changed values aren't included in this record.",
                "conversation.draft.save" => "Kora saved a conversation's unsent text.",
                "conversation.draft.clear" => "Kora cleared a conversation's saved unsent text.",
                _ => null,
            };
            if (completed is not null) { return completed; }
        }
        return audit.Outcome switch
        {
            SecurityAuditOutcome.Requested => Initiator(audit.Initiator) + " requested " + subject + ".",
            SecurityAuditOutcome.Succeeded => named + " was recorded as successful.",
            SecurityAuditOutcome.Failed => named + " failed.",
            SecurityAuditOutcome.Denied => named + " was not allowed.",
            SecurityAuditOutcome.Cancelled => named + " was cancelled; earlier effects are not confirmed as undone.",
            SecurityAuditOutcome.Unknown => named + " was not confirmed.",
            _ => throw new ArgumentOutOfRangeException(nameof(record)),
        };
    }

    private static string? Reason(string? code) => code switch
    {
        "approve-all" => "The permission policy allowed automatic approval.",
        "credential-like-content" => "The message appeared to contain sign-in details.",
        "provider.unavailable" or "providerunavailable" => "The AI service was unavailable.",
        "access-denied" => "Access was denied.",
        "io-error" => "A required read or write failed.",
        "preference-write-not-confirmed" => "The preference write was not confirmed.",
        _ => null,
    };

    private static string Initiator(SecurityAuditInitiator initiator) => initiator switch
    {
        SecurityAuditInitiator.TypedCommand => "A typed command",
        SecurityAuditInitiator.VoiceCommand => "A voice command",
        SecurityAuditInitiator.LocalUser => "A local user",
        SecurityAuditInitiator.System => "Kora",
        SecurityAuditInitiator.ModelSuggestion => "A model suggestion",
        _ => throw new ArgumentOutOfRangeException(nameof(initiator)),
    };

    private static string ChangeName(string kind) => kind switch
    {
        "session" => "Conversation state",
        "metadata" => "Conversation details",
        "session-permission" => "Conversation permission policy",
        "session-provider-profile" => "Conversation AI settings",
        "conversation-draft" => "Unsent conversation text",
        "conversation-message" => "Conversation message",
        "grant" => "Permission record",
        "question" => "Question record",
        "task" => "Work item",
        "queue" or "queue-order" => "Pending work",
        "file-access-rule" => "File access rule",
        _ => kind.Replace('.', ' ').Replace('-', ' '),
    };

    internal static string InteractionStage(HostInteractionOutcome outcome) => outcome switch
    {
        HostInteractionOutcome.Presented => "Shown",
        HostInteractionOutcome.Drafted => "Draft prepared",
        HostInteractionOutcome.Answered => "Answer recorded",
        HostInteractionOutcome.Approved => "Allowed",
        HostInteractionOutcome.Consumed => "Used",
        HostInteractionOutcome.Conflict => "Conflicting change",
        _ => outcome.ToString(),
    };

    private static string TechnicalReferences(EvidenceRecord record, SecurityAuditEvent audit)
    {
        var lines = new List<string>
        {
            ActivityDisplay.Metadata(record), $"Action: {audit.ActionId}", $"Target: {audit.TargetId}",
            $"Initiator: {audit.Initiator}", $"Category: {audit.Category}", $"Outcome: {audit.Outcome}",
            $"Record: {record.Reference.Id.Value:D}", $"Audit event: {audit.CorrelationId:D}",
        };
        if (ActivityDisplay.AffectedConversation(record) is { } affected)
        { lines.Add($"Affected conversation: {affected.Value:D}"); }
        if (audit.ReasonCode is { } reason) { lines.Add("Reason code: " + reason); }
        if (record.AuditSequence is { } sequence) { lines.Add($"Commit sequence: {sequence}"); }
        if (record.Host is { } host)
        {
            lines.Add($"Conversation: {host.SessionId.Value:D}");
            lines.Add($"Work item: {host.TaskId.Value:D}");
            lines.Add($"Request: {host.RequestId.Value:D}");
        }
        if (audit.ApprovalId is { } approval) { lines.Add($"Approval: {approval:D}"); }
        if (audit.AutomaticApproval is not null)
        { lines.Add("Individual grants were not evaluated. This audit does not grant permission now."); }
        if (record.AuthorityProvenance is { } provenance)
        {
            lines.Add($"Trace: {provenance.TraceId}\nSpan: {provenance.SpanId}");
            lines.Add($"Commit digest: {provenance.CommitDigest}");
            lines.Add($"Intent revision: {provenance.IntentRevision}\nConversation generation: {provenance.SessionGeneration}");
            if (provenance.RequestedAudit is { } request)
            { lines.Add($"Linked requested audit: {request.ActionId}; {request.Outcome}; {request.CorrelationId:D}"); }
            if (provenance.InteractionOutcome is { } outcome) { lines.Add($"Interaction outcome: {outcome}"); }
            if (provenance.QuestionId is { } question) { lines.Add($"Question: {question.Value:D}"); }
            if (provenance.GrantId is { } grant) { lines.Add($"Permission: {grant.Value:D}"); }
            if (provenance.GrantRevision is { } revision) { lines.Add($"Permission revision: {revision}"); }
            if (provenance.RequestedGrants is { } grants)
            {
                foreach (var requestedGrant in grants)
                { lines.Add($"Requested permission: {requestedGrant.Id}; revision {requestedGrant.Revision}; digest {requestedGrant.Digest}"); }
            }
            foreach (var change in provenance.Changes)
            { lines.Add($"{ChangeName(change.Kind)} ({change.Kind}): {change.Id}; revision {change.Revision}; digest {change.Digest}"); }
        }
        else if (record.Trace is { } trace) { lines.Add($"Trace: {trace.TraceId}\nSpan: {trace.SpanId}"); }
        return string.Join("\n", lines);
    }
}
