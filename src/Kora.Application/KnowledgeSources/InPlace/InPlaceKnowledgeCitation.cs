using Kora.Core.Context;

namespace Kora.Application.KnowledgeSources.InPlace;

/// <summary>
/// One cited location. <see cref="Heading"/>, <see cref="Excerpt"/> and line numbers are present only when the original
/// file was re-read and matched <see cref="Digest"/> exactly.
/// </summary>
internal sealed record InPlaceKnowledgeCitation(Guid SourceId, long Generation, LocalFileMetadata File,
    string RelativePath, string Digest, int Start, int Length, string? Heading, InPlaceCitationStatus Status,
    string? Excerpt, int? StartLine, int? EndLine);
