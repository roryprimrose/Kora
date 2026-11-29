using Kora.Core.Screen;
using Kora.Core.Tools;
using Kora.Tools.Screen;

namespace Kora.Tools.SystemInventory;

/// <summary>Lists windowed applications and their window titles with the foreground window first.</summary>
public sealed class SystemListApplications(ISystemInventorySource source)
{
    public Task<CapabilityReply> ExecuteAsync(InventoryQuery query, CancellationToken cancellationToken) =>
        InventoryPaging.ExecuteAsync(source.GetApplicationsAsync, query,
            record => [record.ApplicationName, record.ProcessName, record.Title],
            records => records.OrderByDescending(record => record.IsForeground)
                .ThenBy(record => record.ApplicationName, StringComparer.OrdinalIgnoreCase),
            record => record with
            {
                ApplicationName = ScreenText.Bound(record.ApplicationName, InventoryPaging.NameLength),
                ProcessName = ScreenText.Bound(record.ProcessName, InventoryPaging.NameLength),
                Title = ScreenText.Bound(record.Title, InventoryPaging.TitleLength),
            },
            page => new(Applications: page), cancellationToken);
}
