using Kora.Application.Mcp;
using Kora.Core.Mcp;

namespace Kora;

/// <summary>Private admitted metadata and saved/effective projections, never an invocation grant.</summary>
internal sealed record McpDisplayedServer(McpCapabilityManagerView View, string SourceLabel,
    string ScopeLabel, bool IsEffective, string? UnavailableReason = null)
{
    internal long SourceRevision { get; init; }
    internal McpAccessStatus? AccessStatus { get; init; }

    internal McpAccessAction? AccessAction => UnavailableReason is not null ? null : AccessStatus switch
    {
        McpAccessStatus.SignedIn or McpAccessStatus.SignInExpired or McpAccessStatus.Unavailable => McpAccessAction.SignOut,
        McpAccessStatus.SignInRequired when IsEffective && View.ServerIncluded => McpAccessAction.SignIn,
        McpAccessStatus.Unknown or McpAccessStatus.Public or McpAccessStatus.Unsupported
            when IsEffective && View.ServerIncluded => McpAccessAction.Check,
        _ => null,
    };

    internal IEnumerable<McpCapabilityRow> Rows => View.Items.Select(capability =>
    {
        var selected = View.Selection.IsEnabled(View.ServerId, capability.Kind, capability.Id);
        return new McpCapabilityRow(View.ServerId, View.ServerName, SourceLabel, ScopeLabel, capability,
            selected, selected && IsEffective && capability.UnavailableReason is null,
            UnavailableReason ?? capability.UnavailableReason);
    });

    internal static McpDisplayedServer FromInventory(McpCapabilityInventory inventory, bool selected, bool effective) =>
        new(McpCapabilityManagerView.FromInventory(inventory) with { ServerIncluded = selected },
            inventory.Source.SourcePath, inventory.Source.Scope is { } scope ? scope.ToString() : "External", effective)
        { SourceRevision = inventory.Source.SourceControlRevision };

    public override string ToString() => nameof(McpDisplayedServer);
}