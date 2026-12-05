using System.Text.Json.Serialization;

using Kora.Core.Hosting;

namespace Kora.Core.Authorization.FileAccess;

/// <summary>
/// One persisted file-access rule. Allow binds the exact script set; Never binds the skill source so a
/// script cannot shed a restriction by changing itself; Deny suppresses one identical request per session.
/// </summary>
public sealed record FileAccessRule(
    HostId<ApprovalIdentity> Id,
    HostRevision Revision,
    FileAccessRuleEffect Effect,
    OperationGrantScope Lifetime,
    FileAccessScriptIdentity Script,
    FileAccessKind Access,
    FileAccessScope Scope,
    HostId<SessionIdentity> SessionId,
    HostRevision SessionGeneration,
    HostId<InvocationIdentity>? RunId,
    RequestOrigin CreatorChannel,
    DateTimeOffset CreatedAt,
    OperationGrantStatus Status = OperationGrantStatus.Active,
    long UseCount = 0,
    string? EndReason = null,
    DateTimeOffset? LastUsedAt = null)
{
    public const string ContentChangedReason = "script-content-changed";
    public const string RunEndedReason = "run-ended";
    public const string RemovedReason = "user-removed";

    [JsonIgnore]
    public bool IsActive => Status == OperationGrantStatus.Active;

    public void Validate()
    {
        Id.Validate();
        SessionId.Validate();
        RunId?.Validate();
        if (Script is null || Scope is null || Revision.Value <= 0 || SessionGeneration.Value <= 0 || UseCount < 0
            || !Enum.IsDefined(Effect) || !Enum.IsDefined(Lifetime) || !Enum.IsDefined(Access) || !Enum.IsDefined(Status)
            || CreatorChannel is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || (RunId is not null) != (Effect == FileAccessRuleEffect.Allow && Lifetime == OperationGrantScope.Once)
            || Effect == FileAccessRuleEffect.Never && Lifetime != OperationGrantScope.Perpetual
            || Effect == FileAccessRuleEffect.Deny && (Lifetime != OperationGrantScope.Session
                || Scope.Coverage != FileAccessCoverage.Exact || UseCount != 0)
            || Status == OperationGrantStatus.Consumed && RunId is null
            || (Status == OperationGrantStatus.Active) != (EndReason is null)
            || EndReason is { } reason && (reason.Length is < 1 or > 128
                || reason.Any(c => c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-')))
            || LastUsedAt is not null && UseCount == 0)
        {
            throw new InvalidDataException("Invalid persisted file-access rule.");
        }
    }

    /// <summary>Subject, access and scope match; lifetime applicability is checked separately.</summary>
    public bool Matches(FileAccessRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var subject = Effect == FileAccessRuleEffect.Never ? Script.IsSameSource(request.Script) : Script == request.Script;
        return IsActive && subject && Access == request.Access && Scope.Covers(request.Target);
    }

    /// <summary>Perpetual rules apply in any session; Session and Once rules only to their exact live generation and run.</summary>
    public bool IsApplicable(HostRequest run, WorkSessionAuthorization session)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(session);
        if (!session.IsActive || session.SessionId != run.SessionId) { return false; }
        if (Lifetime == OperationGrantScope.Perpetual) { return true; }
        if (SessionId != run.SessionId || SessionGeneration != session.Generation) { return false; }
        return Lifetime == OperationGrantScope.Session || Nullable.Equals(RunId, run.InvocationId);
    }

    public FileAccessRule RecordUse(DateTimeOffset at) => Next() with { UseCount = checked(UseCount + 1), LastUsedAt = at };

    public FileAccessRule End(string reason)
    {
        var status = string.Equals(reason, RunEndedReason, StringComparison.Ordinal)
            ? OperationGrantStatus.Consumed : OperationGrantStatus.Revoked;
        var ended = Next() with { Status = status, EndReason = reason };
        ended.Validate();
        return ended;
    }

    public FileAccessRule Narrow(FileAccessScope narrower)
    {
        ArgumentNullException.ThrowIfNull(narrower);
        if (Effect == FileAccessRuleEffect.Deny || !narrower.IsStrictlyWithin(Scope))
        { throw new InvalidOperationException("Only a strictly narrower scope inside the current rule can be applied in place."); }
        return Next() with { Scope = narrower };
    }

    private FileAccessRule Next()
    {
        Validate();
        if (!IsActive) { throw new InvalidOperationException("Ended file-access rules cannot change or be restored."); }
        return this with { Revision = new(checked(Revision.Value + 1)) };
    }
}
