using Kora.Core.Context;
using Kora.Core.KnowledgeSources;

namespace Kora.Application.KnowledgeSources.InPlace;

/// <summary>
/// Working bounds for the first in-place indexing slice only. They are not product rules and are independent of
/// the copied-snapshot capture limits. Exceeding one reports partial coverage rather than success.
/// </summary>
internal sealed record InPlaceKnowledgeLimits(int MaximumFiles, int MaximumDirectories, int MaximumDirectoryDepth,
    int MaximumEntriesPerDirectory, int MaximumPostings)
{
    public const int MaximumNameCharacters = 80;
    public const int MaximumReportedIssues = 32;
    public static readonly TimeSpan MaximumReconcileTime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MaximumSearchTime = KnowledgeSourcePolicy.MaximumOperationTime;
    public static InPlaceKnowledgeLimits Default { get; } = new(10_000, 2_000, 16, 4_096, 4_000_000);
    public static long MaximumFileBytes => LocalFilePolicy.MaximumBytes;
}
