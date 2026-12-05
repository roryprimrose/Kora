namespace Kora.Core.Authorization.FileAccess;

/// <summary>The host-owned card model: which scopes and answers are offered and whether an answer covers the request.</summary>
public sealed class FileAccessReview
{
    private static readonly FileAccessDecision[] OnceOnly =
        [FileAccessDecision.AllowOnce, FileAccessDecision.NeverAllow, FileAccessDecision.Deny];
    private static readonly FileAccessDecision[] WithoutSession =
        [FileAccessDecision.AllowOnce, FileAccessDecision.AllowAlways, FileAccessDecision.NeverAllow, FileAccessDecision.Deny];
    private static readonly FileAccessDecision[] All = Enum.GetValues<FileAccessDecision>();
    private readonly FileAccessLocations locations;

    public FileAccessReview(FileAccessRequest request, FileAccessLocations locations, bool sessionAvailable)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(locations);
        Request = request;
        this.locations = locations;
        SessionAvailable = sessionAvailable;
    }

    public FileAccessRequest Request { get; }
    public bool SessionAvailable { get; }
    public FileAccessScope? ParentScope => Request.Target.Parent is { } parent ? new(parent, FileAccessCoverage.Subtree) : null;

    /// <summary>The parent folder for a file request, or the requested folder itself.</summary>
    public FileAccessLocation PickerStart => Request.TargetKind == FileAccessTargetKind.File ? Request.Target.Parent! : Request.Target;

    public IReadOnlyList<FileAccessDecision> DecisionsFor(FileAccessScope scope) =>
        locations.IsBroad(scope) ? OnceOnly : SessionAvailable ? All : WithoutSession;

    /// <summary>The persisted effect and lifetime, also used as the channel scope: Never is as durable as Always.</summary>
    public static (FileAccessRuleEffect Effect, OperationGrantScope Lifetime) RuleFor(FileAccessDecision decision) => decision switch
    {
        FileAccessDecision.AllowOnce => (FileAccessRuleEffect.Allow, OperationGrantScope.Once),
        FileAccessDecision.AllowSession => (FileAccessRuleEffect.Allow, OperationGrantScope.Session),
        FileAccessDecision.AllowAlways => (FileAccessRuleEffect.Allow, OperationGrantScope.Perpetual),
        FileAccessDecision.NeverAllow => (FileAccessRuleEffect.Never, OperationGrantScope.Perpetual),
        FileAccessDecision.Deny => (FileAccessRuleEffect.Deny, OperationGrantScope.Session),
        _ => throw new InvalidDataException("The file-access decision is unknown."),
    };

    public FileAccessAnswerError Validate(FileAccessAnswer answer, out FileAccessScope? scope)
    {
        ArgumentNullException.ThrowIfNull(answer);
        scope = null;
        if (!Enum.IsDefined(answer.Decision) || !Enum.IsDefined(answer.Choice)) { return FileAccessAnswerError.DecisionNotOffered; }
        if (answer.Decision == FileAccessDecision.Deny)
        {
            scope = new(Request.Target, FileAccessCoverage.Exact);
            return FileAccessAnswerError.None;
        }
        FileAccessScope candidate;
        switch (answer.Choice)
        {
            case FileAccessScopeChoice.Target:
                candidate = Request.TargetScope;
                break;
            case FileAccessScopeChoice.ParentFolder:
                if (ParentScope is not { } parent) { return FileAccessAnswerError.ScopeNotOffered; }
                candidate = parent;
                break;
            default:
                if (answer.OtherFolder is not { } other) { return FileAccessAnswerError.OtherFolderMissing; }
                if (!other.Contains(Request.Target)) { return FileAccessAnswerError.OtherFolderOutsideRequest; }
                if (locations.IsProtected(other)) { return FileAccessAnswerError.OtherFolderProtected; }
                candidate = new(other, FileAccessCoverage.Subtree);
                break;
        }
        if (!DecisionsFor(candidate).Contains(answer.Decision)) { return FileAccessAnswerError.DecisionNotOffered; }
        scope = candidate;
        return FileAccessAnswerError.None;
    }
}
