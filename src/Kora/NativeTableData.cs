using System.Collections.Immutable;

using Avalonia.Media;

namespace Kora;

internal sealed record NativeTableData(
    int Number, ImmutableArray<string> Headers, ImmutableArray<ImmutableArray<string>> Rows)
{
    internal ImmutableArray<TextAlignment> Alignments { get; init; } = [];
}
