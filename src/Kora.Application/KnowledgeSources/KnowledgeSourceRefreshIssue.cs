namespace Kora.Application.KnowledgeSources;

internal enum KnowledgeSourceRefreshIssue
{
    None,
    Busy,
    Missing,
    AccessDenied,
    Replaced,
    FolderContents,
    Interrupted,
    Unverified,
}
