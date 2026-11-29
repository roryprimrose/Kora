using Kora.Core.Tools;

namespace Kora.Tools.SystemInventory;

/// <summary>Filters, orders, bounds and pages one complete native inventory snapshot within the reply byte limit.</summary>
internal static class InventoryPaging
{
    internal const int NameLength = 64;
    internal const int DescriptionLength = 96;
    internal const int TitleLength = 120;
    internal const string UnavailableReason = "inventory-unavailable";
    internal const string OutOfRangeReason = "page-out-of-range";

    internal static async Task<CapabilityReply> ExecuteAsync<T>(
        Func<CancellationToken, Task<IReadOnlyList<T>>> read,
        InventoryQuery query,
        Func<T, IEnumerable<string?>> searchable,
        Func<IEnumerable<T>, IEnumerable<T>> order,
        Func<T, T> bound,
        Func<InventoryPage<T>, ScreenToolResult> project,
        CancellationToken cancellationToken)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Offset < 0 || query.Count is < 1 or > ScreenTools.MaximumInventoryRecords)
        { throw new ArgumentOutOfRangeException(nameof(query), "The inventory query is outside the admitted page bounds."); }
        IReadOnlyList<T> snapshot;
        try { snapshot = await read(cancellationToken).ConfigureAwait(false); }
        catch (InvalidOperationException) { return new(CapabilityOutcome.Unavailable, UnavailableReason); }
        var matching = query.Filter is { } filter
            ? snapshot.Where(record => searchable(record).Any(value =>
                value is not null && value.Contains(filter, StringComparison.OrdinalIgnoreCase))).ToArray()
            : [.. snapshot];
        if (query.Offset > 0 && query.Offset >= matching.Length)
        { return new(CapabilityOutcome.Unavailable, OutOfRangeReason); }
        List<T> records = [.. order(matching).Skip(query.Offset).Take(query.Count).Select(bound)];
        while (true)
        {
            var end = query.Offset + records.Count;
            var reply = new CapabilityReply(CapabilityOutcome.Succeeded, ScreenTools.ListReason, Screen: project(
                new([.. records], matching.Length, end < matching.Length ? end : null)));
            if (CapabilityReplyWire.IsWithinLimit(reply)) { return reply; }
            records.RemoveAt(records.Count - 1);
        }
    }
}
