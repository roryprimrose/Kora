namespace Kora.Application.KnowledgeSources.InPlace;

internal sealed record InPlaceKnowledgeSource(Guid Id, string Name, string RootPath, long Generation, int IndexedFiles,
    InPlaceCoverage Coverage);
