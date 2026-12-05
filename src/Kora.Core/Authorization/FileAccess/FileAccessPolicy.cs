using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;

namespace Kora.Core.Authorization.FileAccess;

/// <summary>Fail-closed precedence: protected, then Never, then allow, then Deny suppression, then Approve all, then review.</summary>
public static class FileAccessPolicy
{
    public static FileAccessEvaluation Evaluate(FileAccessRequest request, HostRequest run, WorkSessionAuthorization session,
        FileAccessLocations locations, IEnumerable<FileAccessRule> rules, SessionPermissionLevel level)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(rules);
        if (!Enum.IsDefined(level)) { throw new InvalidDataException("The session permission level is unknown."); }
        if (locations.IsProtected(request.Target)) { return new(FileAccessEvaluationKind.DeniedProtected); }
        // Stable order keeps the deciding rule deterministic when several rules match.
        var applicable = rules.Where(rule => rule.Matches(request) && rule.IsApplicable(run, session))
            .OrderBy(rule => rule.CreatedAt).ThenBy(rule => rule.Id.Value).ToArray();
        if (applicable.FirstOrDefault(rule => rule.Effect == FileAccessRuleEffect.Never) is { } never)
        { return new(FileAccessEvaluationKind.DeniedNever, never); }
        if (level != SessionPermissionLevel.ApproveAll
            && applicable.FirstOrDefault(rule => rule.Effect == FileAccessRuleEffect.Allow) is { } allow)
        { return new(FileAccessEvaluationKind.Allowed, allow); }
        if (applicable.FirstOrDefault(rule => rule.Effect == FileAccessRuleEffect.Deny) is { } deny)
        { return new(FileAccessEvaluationKind.DeniedSuppressed, deny); }
        return level == SessionPermissionLevel.ApproveAll && !locations.IsBroad(request.TargetScope)
            ? new(FileAccessEvaluationKind.AutomaticallyAllowed)
            : new(FileAccessEvaluationKind.ReviewRequired);
    }

    /// <summary>
    /// Re-checks an opened handle's final location: it must be exactly the evaluated target, outside protected
    /// locations and, where a rule decided, still inside that active rule's scope.
    /// </summary>
    public static bool AdmitsFinalLocation(FileAccessRequest request, FileAccessLocation final, FileAccessLocations locations,
        FileAccessRule? rule)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(final);
        ArgumentNullException.ThrowIfNull(locations);
        return !locations.IsProtected(final) && request.Target.IsSame(final)
            && (rule is null || rule.IsActive && rule.Scope.Covers(final));
    }
}
