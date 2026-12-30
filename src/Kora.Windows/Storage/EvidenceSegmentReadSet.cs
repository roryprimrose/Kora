using System.Runtime.ExceptionServices;

namespace Kora.Windows.Storage;

internal sealed record EvidenceSegmentReadSet(
    string StoreIdentity, long InventoryGeneration, IReadOnlyList<EvidenceSegmentReadView> Segments)
{
    internal static bool ParallelChecks(int count) => count > 2 && Environment.ProcessorCount > 1;

    // The caller keeps the store gate until all independent checks have joined, including on failure.
    internal static void CheckSegments(int count, Action<int> check, out int failedIndex, CancellationToken token)
    {
        failedIndex = 0;
        if (!ParallelChecks(count))
        {
            for (; failedIndex < count; failedIndex++)
            {
                token.ThrowIfCancellationRequested();
                check(failedIndex);
            }
            return;
        }

        var failures = new ExceptionDispatchInfo?[count];
        Parallel.For(0, count, new ParallelOptions
        {
            CancellationToken = token, MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 8),
        }, (index, state) =>
        {
            try { check(index); }
            catch (Exception exception)
            {
                failures[index] = ExceptionDispatchInfo.Capture(exception);
                state.Stop();
            }
        });
        token.ThrowIfCancellationRequested();
        failedIndex = Array.FindIndex(failures, failure => failure is not null);
        if (failedIndex >= 0) { failures[failedIndex]!.Throw(); }
    }
}
