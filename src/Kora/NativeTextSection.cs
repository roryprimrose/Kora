using Kora.Core.Presentation.MarkdownStrikethrough;
using Kora.CodeHighlighting;
using System.Collections.Immutable;

namespace Kora;

internal sealed record NativeTextSection(string Text, NativeTextStyle Style)
{
    internal NativeClipboardNode? FormattedBlock { get; init; }
    internal IReadOnlyList<MarkdownStrikethroughSpan> Strikethrough { get; init; } = [];
    internal CodeSource? Code { get; init; }
    internal string? HeadingId { get; init; }
    internal int HeadingLevel { get; init; }
    internal ImmutableArray<NativeDocumentLink> Links { get; init; } = [];
    internal IReadOnlyList<GuideLink> GuideLinks { get; init; } = [];
    internal string GuideListPrefix { get; init; } = string.Empty;
    internal NativeTablePart? Table { get; init; }
    internal IReadOnlyList<NativeExternalDocumentLink> ExternalLinks { get; init; } = [];
    internal NativeImagePart? Image { get; init; }
}
