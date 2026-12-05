namespace Kora.Core.Authorization.FileAccess;

public enum FileAccessAnswerError
{
    None,
    ScopeNotOffered,
    OtherFolderMissing,
    OtherFolderOutsideRequest,
    OtherFolderProtected,
    DecisionNotOffered,
}
