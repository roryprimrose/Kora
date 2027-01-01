namespace Kora.Application.KnowledgeSources.InPlace;

internal sealed record InPlaceSearchResult(InPlaceKnowledgeSource Source, IReadOnlyList<InPlaceKnowledgeCitation> Citations,
    int TotalMatches)
{
    public bool Truncated => Citations.Count < TotalMatches;
}
