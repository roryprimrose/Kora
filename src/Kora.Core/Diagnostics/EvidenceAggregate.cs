namespace Kora.Core.Diagnostics;

public sealed record EvidenceAggregate(
    long Count, bool Complete, int PagesRead, IReadOnlyDictionary<string, long> Groups,
    EvidencePageStatus Status, string? Cursor);
