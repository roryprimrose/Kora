namespace Kora.Core.Authorization.FileAccess;

public enum FileAccessResolutionStatus
{
    Resolved,
    InvalidPath,
    Unsupported,
    NotFound,
    KindMismatch,
}
