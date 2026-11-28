using Kora.Core.Screen;
using Kora.Core.Tools;
using Kora.Tools.Screen;

namespace Kora.Tools.SystemInventory;

/// <summary>Lists Windows services with status and start type, ordered by display name.</summary>
public sealed class SystemListServices(ISystemInventorySource source)
{
    public Task<CapabilityReply> ExecuteAsync(InventoryQuery query, CancellationToken cancellationToken) =>
        InventoryPaging.ExecuteAsync(source.GetServicesAsync, query,
            record => [record.Name, record.DisplayName],
            records => records.OrderBy(record => record.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(record => record.Name, StringComparer.Ordinal),
            record => record with
            {
                Name = ScreenText.Bound(record.Name, InventoryPaging.NameLength),
                DisplayName = ScreenText.Bound(record.DisplayName, InventoryPaging.NameLength),
                Status = ScreenText.Bound(record.Status, InventoryPaging.NameLength),
                StartType = ScreenText.Bound(record.StartType, InventoryPaging.NameLength),
            },
            page => new(Services: page), cancellationToken);
}
