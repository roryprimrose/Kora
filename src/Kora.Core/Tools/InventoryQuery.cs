namespace Kora.Core.Tools;

/// <summary>Validated paging and filter input for the inventory tools.</summary>
public sealed record InventoryQuery(int Offset, int Count, string? Filter)
{
    public const int MaximumFilterLength = 64;
}
