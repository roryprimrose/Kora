namespace Kora.Core.Tools;

public sealed record InventoryPage<T>(IReadOnlyList<T> Records, int TotalRecords, int? NextOffset);
