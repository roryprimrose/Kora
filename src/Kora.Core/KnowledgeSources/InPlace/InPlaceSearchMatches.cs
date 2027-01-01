namespace Kora.Core.KnowledgeSources.InPlace;

internal sealed record InPlaceSearchMatches(IReadOnlyList<InPlaceSearchHit> Hits, int TotalMatches);
