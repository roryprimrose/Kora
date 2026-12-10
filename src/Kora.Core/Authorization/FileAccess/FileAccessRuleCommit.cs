using System.Collections.Immutable;

using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Core.Authorization.FileAccess;

/// <summary>
/// Changed or new rules plus the typed terminal audit committed with them. This is the single authoritative
/// transition check shared by every store implementation.
/// </summary>
public sealed record FileAccessRuleCommit(ImmutableArray<FileAccessRule> Rules, FileAccessAuditAction Action,
    SecurityAuditOutcome Outcome, string ReasonCode, SecurityAuditInitiator Initiator = SecurityAuditInitiator.System,
    ImmutableArray<FileAccessRule> ReviewedRules = default)
{
    public string ActionId => Action switch
    {
        FileAccessAuditAction.Decide => "file-access.decide",
        FileAccessAuditAction.Use => "file-access.use",
        FileAccessAuditAction.Deny => "file-access.deny",
        FileAccessAuditAction.Automatic => "file-access.automatic",
        FileAccessAuditAction.ReleaseRun => "file-access.release-run",
        FileAccessAuditAction.ContentRevoke => "file-access.content-revoke",
        FileAccessAuditAction.Revoke => "file-access.revoke",
        FileAccessAuditAction.Narrow => "file-access.narrow",
        FileAccessAuditAction.RevokeBatch => "file-access.revoke-batch",
        _ => throw new InvalidDataException("The file-access audit action is unknown."),
    };

    public void Validate(FileAccessRuleSnapshot before, HostRequest request, FileAccessRuleSelector selector)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(selector);
        _ = ActionId;
        _ = SecurityAuditEvent.ValidateReasonCode(ReasonCode);
        if (Rules.IsDefault || Rules.Any(rule => rule is null) || !Enum.IsDefined(Outcome) || Outcome == SecurityAuditOutcome.Requested
            || !Enum.IsDefined(Initiator)
            || Rules.Select(rule => rule.Id).Distinct().Count() != Rules.Length)
        { throw new InvalidDataException("The file-access transition is malformed."); }
        if (Action == FileAccessAuditAction.RevokeBatch)
        {
            if (ReviewedRules.IsDefaultOrEmpty || ReviewedRules.Length != selector.RuleIds.Length
                || ReviewedRules.Any(rule => rule is null || !rule.IsActive || !selector.RuleIds.Contains(rule.Id))
                || ReviewedRules.Select(rule => rule.Id).Distinct().Count() != ReviewedRules.Length
                || request.InvocationId is not null || request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || Initiator != (request.Origin == RequestOrigin.ActivatedVoice
                    ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser)
                || Outcome is not (SecurityAuditOutcome.Succeeded or SecurityAuditOutcome.Denied)
                || Outcome == SecurityAuditOutcome.Denied && (!Rules.IsEmpty || !string.Equals(ReasonCode, "file-access-preview-changed", StringComparison.Ordinal))
                || Outcome == SecurityAuditOutcome.Succeeded && (!string.Equals(ReasonCode, FileAccessRule.RemovedReason, StringComparison.Ordinal)
                    || before.Rules.Length != ReviewedRules.Length
                    || ReviewedRules.Any(rule => !before.Rules.Contains(rule))
                    || !Rules.SequenceEqual(ReviewedRules.Select(rule => rule.End(FileAccessRule.RemovedReason)))))
            { throw new InvalidDataException("File-access batch removal requires the complete exact original-user review."); }
            foreach (var rule in ReviewedRules) { rule.Validate(); }
        }
        else if (!ReviewedRules.IsDefault)
        { throw new InvalidDataException("Only a batch removal may carry a file-access review."); }
        foreach (var rule in Rules)
        {
            rule.Validate();
            if (!selector.Selects(rule)) { throw new InvalidDataException("The file-access transition escaped its selected rules."); }
            var previous = before.Rules.FirstOrDefault(existing => existing.Id == rule.Id);
            if (previous is null)
            {
                if (rule.Revision.Value != 1 || !rule.IsActive || rule.UseCount > 1 || !before.Session.IsActive
                    || rule.SessionId != request.SessionId || before.Session.SessionId != request.SessionId
                    || rule.SessionGeneration != before.Session.Generation
                    || rule.RunId is not null && !Nullable.Equals(rule.RunId, request.InvocationId))
                { throw new InvalidDataException("A new file-access rule must belong to the current active session and run."); }
                continue;
            }
            if (previous == rule || !previous.IsActive || rule.Revision.Value != checked(previous.Revision.Value + 1)
                || rule.Effect != previous.Effect || rule.Lifetime != previous.Lifetime || rule.Script != previous.Script
                || rule.Access != previous.Access || rule.SessionId != previous.SessionId
                || rule.SessionGeneration != previous.SessionGeneration || !Nullable.Equals(rule.RunId, previous.RunId)
                || rule.CreatorChannel != previous.CreatorChannel || rule.CreatedAt != previous.CreatedAt
                || rule.UseCount < previous.UseCount
                || rule.Scope != previous.Scope && !rule.Scope.IsStrictlyWithin(previous.Scope))
            { throw new InvalidDataException("A file-access rule changed its immutable provenance or broadened."); }
        }
    }
}
