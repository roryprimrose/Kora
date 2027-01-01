namespace Kora.Core.KnowledgeSources.InPlace;

internal sealed record InPlaceExcerpt(string Text, int StartLine, int EndLine, string? Heading);
