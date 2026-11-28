using Kora.Core.Screen;
using Kora.Core.Tools;
using Kora.Tools.Screen;

namespace Kora.Tools.SystemInventory;

/// <summary>Lists running processes with basic detail only; no command lines, paths or user names.</summary>
public sealed class SystemListProcesses(ISystemInventorySource source)
{
    public Task<CapabilityReply> ExecuteAsync(InventoryQuery query, CancellationToken cancellationToken) =>
        InventoryPaging.ExecuteAsync(source.GetProcessesAsync, query,
            record => [record.Name, record.Description, record.WindowTitle],
            records => records.OrderBy(record => record.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(record => record.ProcessId),
            record => record with
            {
                Name = ScreenText.Bound(record.Name, InventoryPaging.NameLength),
                Description = record.Description is { } description
                    ? ScreenText.Bound(description, InventoryPaging.DescriptionLength) : null,
                WindowTitle = record.WindowTitle is { } title ? ScreenText.Bound(title, InventoryPaging.TitleLength) : null,
            },
            page => new(Processes: page), cancellationToken);
}
