using Kora.Application.Presentation;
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
        if (Reason(audit) is { } reason) { sections.Add(new("Reason", reason)); }
        var provenance = record.AuthorityProvenance;
        if (Decision(record) is { } decision) { sections.Add(new("Decision", decision)); }
        if (provenance?.RequestedAudit is { } request
            && !string.Equals(request.ActionId, audit.ActionId, StringComparison.Ordinal))
        { sections.Add(new("Linked request", ActivityDisplay.ActionName(request.ActionId) + ": " + request.Outcome + ".")); }
        if (provenance?.QueueMoveReceipt is { } move)
        { sections.Add(new("Pending work", move.Up ? "Moved up one place." : "Moved down one place.")); }
        if (provenance?.QueueCancelReceipt is { } cancel)
        { sections.Add(new("Pending work", $"Pending items in the cancellation: {cancel.Entries.Length}.")); }
        if (provenance?.QueueRequeueReceipt is not null)
        { sections.Add(new("Pending work", "An expired pending item was replaced by a fresh item, without replaying its request.")); }
        if (Approval(audit) is { } approval) { sections.Add(new("Approval", approval)); }
        if (record.ContentOmitted)
        { sections.Add(new("Record limits", "Some content did not fit on this page.")); }
        if (record.Retention != EvidenceSegmentStatus.Present)
        {
            sections.Add(new("Retention", record.Retention switch
            {
                EvidenceSegmentStatus.ExpiredButPresent => "Past its deletion date, but still present.",
                EvidenceSegmentStatus.MissingOrRemoved => "Linked evidence is missing or was removed. The action outcome cannot be inferred from its absence.",
                EvidenceSegmentStatus.RetentionUnknown => "Kora couldn't verify which records were kept.",
                EvidenceSegmentStatus.Unavailable => "Some saved records are unavailable.",
                _ => throw new ArgumentOutOfRangeException(nameof(record)),
            }));
        }
        if (record.Reference.Source != EvidenceSource.AuthorityAudit)
        { sections.Add(new("Source", "Diagnostic audit copy, not a committed interaction receipt.")); }
        return new(ActivityDisplay.ActionName(audit.ActionId), audit.Outcome.ToString(), SummaryFor(record),
            ActivityDisplay.Metadata(record), sections, TechnicalReferences(record, audit));
    }

    internal static string SelectedSummary(EvidenceRecord record)
    {
        var audit = record.Audit!;
        if (audit is { ActionId: "approval.automatic", Outcome: SecurityAuditOutcome.Succeeded, AutomaticApproval: { } automatic })
        {
            return ActivityDisplay.ActionName(automatic.ActionId) + ": " + Approval(audit)
                + " Approval does not confirm completion.";
        }
        var summary = SummaryFor(record);
        if (Decision(record) is { } decision) { summary += " " + decision; }
        if (Approval(audit) is { } approval) { summary += " " + approval; }
        if (Reason(audit) is { } reason && !(audit is { AutomaticApproval: not null, ReasonCode: "approve-all" }))
        { summary += " " + reason; }
        return summary;
    }

    private static string? Decision(EvidenceRecord record)
    {
        if (record.AuthorityProvenance?.InteractionOutcome is not { } decision
            || record.Audit!.Outcome == SecurityAuditOutcome.Succeeded) { return null; }
        return decision switch
        {
            HostInteractionOutcome.Approved => "Allowed. This is a recorded approval, not confirmation that the operation finished.",
            HostInteractionOutcome.Presented => "Shown for review.",
            HostInteractionOutcome.Drafted => "A draft was prepared.",
            HostInteractionOutcome.Answered => "An answer was recorded.",
            HostInteractionOutcome.Consumed => "The recorded decision was used.",
            _ => InteractionStage(decision) + ".",
        };
    }

    private static string? Approval(SecurityAuditEvent audit)
    {
        if (audit.AutomaticApproval is not { } automatic) { return null; }
        var effect = automatic.Effect switch
        {
            HostOperationEffect.BoundedRead => "Limited read",
            HostOperationEffect.BoundedWrite => "Limited write",
            HostOperationEffect.VoiceOrCallSettings => "Voice or call settings",
            _ => throw new ArgumentOutOfRangeException(nameof(audit)),
        };
        return $"Approved under Approve all: {effect}. This is a past decision, not current permission.";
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
            "conversation.execution" => "processing a message",
            "conversation.answer" => "the reply to a message",
            "configuration.speech-input-profile" => "a speech input change",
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
            return named + ": " + InteractionStage(stage) + ".";
        }
        if (audit.ActionId is "configuration.speech-input-profile" && audit.Outcome == SecurityAuditOutcome.Failed)
        { return "The speech input change failed."; }
        if (audit.Outcome == SecurityAuditOutcome.Denied
            && audit.ActionId is "conversation.credential-rejected" or "conversation.answer" or "conversation.terminal")
        { return "The message was blocked."; }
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
                "configuration.speech-input-profile" => "Kora saved the speech input choice.",
                "conversation.submit" => "Kora accepted a message for processing.",
                "conversation.execution" => "Kora prepared to send the message.",
                "conversation.answer" => "Kora saved the reply.",
                "conversation.cancel-request" => "Kora accepted the cancellation request. Work may still be running.",
                "approval.automatic" => "Kora approved the request automatically.",
                "host.query.version" => "Kora checked the app version.",
                "session.done" => "Kora marked a conversation as Done.",
                "session.resume" => "Kora restored a conversation to Active.",
                "conversation.draft.save" => "Kora saved a conversation's unsent text.",
                "conversation.draft.clear" => "Kora cleared a conversation's saved unsent text.",
                _ => null,
            };
            if (completed is not null) { return completed; }
        }
        return audit.Outcome switch
        {
            SecurityAuditOutcome.Requested when char.IsUpper(subject[0]) => Initiator(audit.Initiator) + " requested: " + subject + ".",
            SecurityAuditOutcome.Requested => Initiator(audit.Initiator) + " requested " + subject + ".",
            SecurityAuditOutcome.Succeeded => named + " succeeded.",
            SecurityAuditOutcome.Failed => named + " failed.",
            SecurityAuditOutcome.Denied => named + " was not allowed.",
            SecurityAuditOutcome.Cancelled => named + " was cancelled.",
            SecurityAuditOutcome.Unknown => named + " was not confirmed.",
            _ => throw new ArgumentOutOfRangeException(nameof(record)),
        };
    }

    private static string? Reason(SecurityAuditEvent audit)
    {
        if (audit.ActionId is "configuration.speech-input-profile" && audit.Outcome == SecurityAuditOutcome.Failed
            && SpeechInputReason(audit.ReasonCode) is { } reason) { return reason; }
        if (audit.ActionId is "conversation.answer" or "conversation.terminal" or "model.turn"
            && audit.Outcome is SecurityAuditOutcome.Denied or SecurityAuditOutcome.Failed)
        {
            var modelReason = audit.ReasonCode is "copilotsessionunavailable"
                ? ConversationMessageStatus.CopilotSessionUnavailable : ModelReason(audit.ReasonCode);
            if (modelReason is not null) { return modelReason; }
        }
        if (audit.ActionId is "conversation.answer" or "conversation.terminal" or "conversation.recovery" or "model.turn"
            && audit.Outcome == SecurityAuditOutcome.Unknown)
        { return UnconfirmedModelReason(audit.ReasonCode); }
        var scriptRun = string.Equals(audit.ActionId, "script.run", StringComparison.Ordinal);
        return audit.ReasonCode switch
        {
            "approve-all" when !string.Equals(audit.ActionId, "approval.automatic", StringComparison.Ordinal) => "The permission policy allowed automatic approval.",
            "credential-like-content" when string.Equals(audit.ActionId, "conversation.credential-rejected", StringComparison.Ordinal)
                && audit.Outcome == SecurityAuditOutcome.Denied =>
                "The message appeared to contain sign-in details.",
            "provider.unavailable" or "providerunavailable" => "The AI service was unavailable.",
            "access-denied" => "Access was denied.",
            "io-error" => "A required read or write failed.",
            "preference-write-not-confirmed" or "preference-write-unconfirmed" or "preference-unconfirmed" or "preference-not-confirmed"
                or "quiet-hours-write-unconfirmed" or "startup-presentation-write-unconfirmed" or "startup-write-unconfirmed"
                or "microphone-change-unconfirmed" or "persistence-failed"
                when audit.Category == SecurityAuditCategory.ConfigurationWrite =>
                "Kora couldn't confirm the saved value. Check the setting before changing it again.",
            "preference-write-not-confirmed" => "The preference write was not confirmed.",
            "no-change" when audit.Outcome == SecurityAuditOutcome.Cancelled => "The choice was already in effect.",
            "user-cancelled" when audit.Outcome == SecurityAuditOutcome.Cancelled => "The user chose to cancel.",
            "review-unconfirmed" => "Kora couldn't confirm the review.",
            "host-admission-changed" => "The conditions needed to continue changed.",
            "registration-only-no-execution" => "Only registration was recorded. Nothing was run as part of registration.",
            "speech-release-unconfirmed" => "Kora couldn't confirm that speech output stopped.",
            "script-host-failed" => "The script service failed. Check the recorded outcome before running the script again.",
            "script-timed-out" when scriptRun => "The script reached its time limit. Check its effects before running it again.",
            "script-invalid" when scriptRun => "The script contains errors. Correct them before running it.",
            "script-host-unavailable" when scriptRun => "PowerShell was unavailable. Check the PowerShell installation.",
            "script-completed-with-errors" when scriptRun => "The script reported errors. Check its effects before running it again.",
            "question-expired" => "The question expired before the answer could be used.",
            "question-conflict" => "The question changed. Check the current question in the conversation.",
            "session-not-active" => "The conversation was no longer active. Check its state in Sessions.",
            "grant-not-found" => "Kora couldn't find the saved permission.",
            "grant-conflict" or "exact-grant-preview-changed" or "exact-grant-batch-preview-changed" or "file-access-preview-changed" =>
                "The permissions changed. Review the current permissions before making another change.",
            "screen-tool-permission-denied" => "Kora didn't have permission to read the screen.",
            "screen-tool-permission-revoked" => "Permission to read the screen was withdrawn.",
            "screenshot-retention-failed" => "Kora couldn't save the screenshot.",
            "submitted-work-release-unconfirmed" or "stop-receipt-unconfirmed" => "Kora couldn't confirm that work stopped. Check work before submitting again.",
            "capture-release-unconfirmed" => "Kora couldn't confirm the microphone was released. Check microphone access in Windows.",
            "content-limit-exceeded" => "The content exceeded the size limit.",
            "unsupported-content-type" => "Kora can't read this content format.",
            "redirect-limit-exceeded" => "The web page redirected too many times. Check the destination address.",
            "installer-start-outcome-unconfirmed" => "Check whether setup is already running before starting it again.",
            "navigation-outcome-unknown" => "Check whether the destination opened before opening it again.",
            _ => null,
        };
    }

    internal static string? ModelReason(string? code) => code switch
    {
        "egressnotadmitted" or "localevidencenotdisclosable" => "Sharing the requested information wasn't permitted.",
        "savedaccountunavailable" or "providersigninrequired" => "Check the selected service's sign-in in Settings > Models.",
        "providercatalogueunavailable" or "providercatalogueexpired" => "Kora couldn't check the available models. Refresh the service in Settings > Models.",
        "savedmodelchanged" or "savedoptionunavailable" => "The selected model or one of its options changed. Choose an available model in the chat.",
        "providerdisabled" => "This AI service is off. Choose another model or check Settings > Models.",
        "envelopelimitexceeded" => "The request was too large. Reduce the information included in the message.",
        "providerbusy" => "The AI service was busy. Check work to see what's running.",
        "contextexpired" => "The information needed for the request expired.",
        "contextmissing" or "contextmismatch" => "Information needed for the request was missing or had changed.",
        "sessionnotadmitted" or "hostadmissionclosed" => "Kora couldn't confirm permission to continue in this conversation.",
        "policychanged" or "invalidpolicy" => "The rules for this request changed or couldn't be verified.",
        "unregisteredmodel" or "qualificationpending" or "generationnotenabled" => "The selected model was unavailable. Check Settings > Models.",
        "toolusenotpermitted" => "The request didn't have permission to use the tool.",
        "toolloopbudgetexceeded" => "The request reached its tool use limit.",
        "toolresultrejected" => "Kora couldn't use the tool result.",
        "invalidproviderresponse" => "Kora couldn't verify the AI reply.",
        "deadlineexceeded" => "The request reached its time limit. Check work before sending another request.",
        "handoffreviewrequired" or "handoffreviewstale" => "Review the transfer to the other AI service again.",
        _ => null,
    };

    internal static string? UnconfirmedModelReason(string? code) => code switch
    {
        "hostinterrupted" => "Processing was interrupted. Check work before sending another request.",
        "invalidproviderresponse" or "toolresultrejected" => ModelReason(code) + " Check work before sending another request.",
        "provideroutcome" => "The AI service may have received the request. Check work before sending another request.",
        _ => null,
    };

    internal static string? SpeechInputReason(string? code) => code switch
    {
        "profile-review-unconfirmed" => "Kora couldn't confirm the review of the speech input change. Check the current choice in Settings > Speech & audio. You can keep typing.",
        "profile-review-revalidation-unconfirmed" => "Kora couldn't recheck the reviewed choice. Check the current choice in Settings > Speech & audio.",
        "profile-saved-preference-changed" => "The saved speech input choice changed. Review the current choice in Settings > Speech & audio.",
        "profile-assistant-name-changed" => "The assistant name changed during the review. Check the current name before changing speech input.",
        "profile-unavailable" => "The selected speech input profile was unavailable. Check Settings > Speech & audio or keep typing.",
        "profile-runtime-generation-changed" => "The active speech input changed during the review. Check Settings > Speech & audio.",
        "profile-policy-admission-changed" => "Permission to change speech input changed during the review. You can keep typing.",
        "profile-native-name-unavailable" => "The assistant name was unavailable for automatic listening. Check the name or keep typing.",
        "profile-availability-unconfirmed" => "Kora couldn't check whether the selected speech input was available. You can keep typing.",
        "profile-native-admission-unconfirmed" => "Kora couldn't confirm the requirements for automatic listening. You can keep typing.",
        "profile-retirement-unconfirmed" => "Kora couldn't confirm that the previous speech input stopped. Check Settings > Speech & audio before switching again.",
        "profile-selection-unconfirmed" or "input-or-evidence-unavailable" => "Kora couldn't confirm the speech input choice. Check Settings > Speech & audio or keep typing.",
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
