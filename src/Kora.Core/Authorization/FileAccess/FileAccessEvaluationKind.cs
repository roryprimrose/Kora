namespace Kora.Core.Authorization.FileAccess;

public enum FileAccessEvaluationKind
{
    DeniedProtected,
    DeniedNever,
    DeniedSuppressed,
    Allowed,
    AutomaticallyAllowed,
    ReviewRequired,
}
