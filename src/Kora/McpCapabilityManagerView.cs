using System.Collections.Immutable;

using Kora.Application.Mcp;
using Kora.Core.Mcp;

namespace Kora;

/// <summary>Native presentation data, separate from an external discovery receipt or connection authority.</summary>
internal sealed record McpCapabilityManagerView(string ServerId, string ServerName,
    ImmutableArray<McpCapability> Items, McpCapabilitySelection Selection,
    McpServerCapabilities Capabilities, bool ServerIncluded, bool HasInventory = true)
{
    internal static McpCapabilityManagerView FromInventory(McpCapabilityInventory inventory) =>
        new(inventory.ServerId, inventory.ServerName, inventory.Items, inventory.Selection, inventory.Capabilities, true);

    internal string Summary(McpCapabilityCategory category, McpCapabilitySelection selection)
    {
        var offered = category switch
        {
            McpCapabilityCategory.Tools => Capabilities.Tools,
            McpCapabilityCategory.Resources => Capabilities.Resources,
            McpCapabilityCategory.Prompts => Capabilities.Prompts,
            _ => throw new InvalidOperationException("Unknown MCP category."),
        };
        var known = Items.Where(item => item.Category == category).ToArray();
        if (known.Length == 0) { return category + (offered ? ": None found" : ": Not offered"); }
        var selected = known.Count(item => selection.IsEnabled(ServerId, item.Kind, item.Id));
        var unavailable = known.Count(item => item.UnavailableReason is not null);
        var state = selected == 0 ? "None" : selected == known.Length ? "All" : "Some";
        return category + ": " + state + " (" + selected + " of " + known.Length + ")"
            + (unavailable == 0 ? string.Empty : " · " + unavailable + " unavailable");
    }

    public override string ToString() => nameof(McpCapabilityManagerView);
}