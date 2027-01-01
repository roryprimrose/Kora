namespace Kora.Core.KnowledgeSources.InPlace;

/// <summary>Character location of one indexed chunk. Heading text is derived only from a verified re-read.</summary>
internal sealed record InPlaceChunk(int Start, int Length);
