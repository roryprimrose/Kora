namespace Kora.Core.Authorization.FileAccess;

/// <summary>The host's typed evaluation; <see cref="Rule"/> identifies the deciding rule where one exists.</summary>
public sealed record FileAccessEvaluation(FileAccessEvaluationKind Kind, FileAccessRule? Rule = null)
{
    public bool IsDenied => Kind is FileAccessEvaluationKind.DeniedProtected or FileAccessEvaluationKind.DeniedNever
        or FileAccessEvaluationKind.DeniedSuppressed;

    public string ReasonCode => Kind switch
    {
        FileAccessEvaluationKind.DeniedProtected => "protected-resource",
        FileAccessEvaluationKind.DeniedNever => "never-rule",
        FileAccessEvaluationKind.DeniedSuppressed => "denied-this-session",
        FileAccessEvaluationKind.Allowed => "rule-allowed",
        FileAccessEvaluationKind.AutomaticallyAllowed => "approve-all",
        _ => "review-required",
    };
}
