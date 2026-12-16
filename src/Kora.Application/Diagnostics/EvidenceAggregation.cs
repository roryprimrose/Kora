using System.Globalization;

using Kora.Core.Diagnostics;

namespace Kora.Application.Diagnostics;

/// <summary>Bounded snapshot-wide totals; partial scans are explicitly lower bounds, never exact counts.</summary>
public sealed class EvidenceAggregation(DurableEvidenceQuery reader)
{
    public const int MaximumPages = 128;
    public const int MaximumGroups = 128;

    public async ValueTask<EvidenceAggregate> ReadAsync(EvidenceQuery query, EvidenceGrouping grouping,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!Enum.IsDefined(grouping)) { throw new ArgumentOutOfRangeException(nameof(grouping)); }
        var groups = new Dictionary<string, long>(StringComparer.Ordinal);
        long count = 0;
        string? cursor = null;
        var complete = true;
        var pages = 0;
        EvidencePage page;
        do
        {
            page = await reader.QueryAsync(query, cursor, token).ConfigureAwait(false);
            pages++;
            complete &= page.Status == EvidencePageStatus.Available && page.UnavailableSources.Count == 0;
            foreach (var record in page.Records)
            {
                var key = Key(record, grouping);
                if (!groups.ContainsKey(key) && groups.Count == MaximumGroups)
                {
                    return new(count, false, pages, groups, EvidencePageStatus.ScanLimitReached, null);
                }
                groups[key] = groups.GetValueOrDefault(key) + 1;
                count++;
            }
            cursor = page.Cursor;
        } while (cursor is not null && pages < MaximumPages);
        token.ThrowIfCancellationRequested();
        return new(count, complete && cursor is null, pages, groups,
            cursor is not null ? EvidencePageStatus.ScanLimitReached :
                !complete && page.Status == EvidencePageStatus.Available ? EvidencePageStatus.Partial : page.Status, cursor);
    }

    private static string Key(EvidenceRecord record, EvidenceGrouping grouping) => grouping switch
    {
        EvidenceGrouping.Level => record.Level ?? "Not recorded",
        EvidenceGrouping.Source => record.Reference.Source.ToString(),
        EvidenceGrouping.Action => record.Audit?.ActionId ?? "Not recorded",
        EvidenceGrouping.Outcome => record.Audit?.Outcome.ToString() ?? record.Outcome?.ToString() ?? "Not recorded",
        EvidenceGrouping.Day => (record.CommittedUtc ?? record.ObservedUtc)?.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            ?? "Not recorded",
        _ => throw new ArgumentOutOfRangeException(nameof(grouping)),
    };
}
