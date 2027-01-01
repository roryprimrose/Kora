namespace Kora.Application.KnowledgeSources.InPlace;

internal sealed record InPlaceReconcileResult(InPlaceKnowledgeSource Source, int Added, int Updated, int Unchanged,
    int Removed, int SkippedEntries, IReadOnlyList<InPlaceKnowledgeIssue> Issues, int TotalIssues);
