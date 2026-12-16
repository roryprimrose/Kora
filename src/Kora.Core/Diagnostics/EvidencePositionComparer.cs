namespace Kora.Core.Diagnostics;

public sealed class EvidencePositionComparer : IComparer<EvidencePosition>
{
    public static EvidencePositionComparer Instance { get; } = new();

    private EvidencePositionComparer() { }

    public int Compare(EvidencePosition? x, EvidencePosition? y)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        var comparison = x.CommittedTicks.CompareTo(y.CommittedTicks);
        if (comparison == 0) { comparison = x.Source.CompareTo(y.Source); }
        if (comparison == 0) { comparison = string.CompareOrdinal(x.Id, y.Id); }
        return comparison == 0 ? x.Ordinal.CompareTo(y.Ordinal) : comparison;
    }
}
