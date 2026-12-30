using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

using Kora.Controls;
using Kora.Core.Customizations;
using Kora.Core.Mcp;

namespace Kora;

internal sealed partial class CustomizationView
{
    private readonly McpCapabilityRows capabilityRows = new();
    private readonly StackPanel capabilityCatalogue = new() { Spacing = 8 };
    internal readonly ComboBox CapabilityCategory = new()
    {
        ItemsSource = new[] { "All capabilities", "Tools", "Resources", "Prompts" },
        SelectedIndex = 0,
    };
    internal readonly NamedTextBlock CapabilityCount = new();
    internal McpCapabilityRow? SelectedCapability => capabilityRows.Selected;
    internal McpCapabilityCategory? SelectedCapabilityCategory => CapabilityCategory.SelectedIndex switch
    {
        1 => McpCapabilityCategory.Tools,
        2 => McpCapabilityCategory.Resources,
        3 => McpCapabilityCategory.Prompts,
        _ => null,
    };
    private Action? manageCapability;
    private Action? capabilityPermissions;
    private Action<McpDisplayedServer>? reviewServer;
    private Action<McpDisplayedServer, McpAccessAction>? changeMcpAccess;
    private Action? cancelMcpAccess;
    private bool mcpAccessPending;
    private IReadOnlyList<McpDisplayedServer> capabilityServers = [];
    private bool capabilityPrivacyClosed;
    private bool capabilitySnapshotActive;
    private readonly Button manageCapabilityButton = new() { Content = "Review selected server capabilities", IsVisible = false };
    private readonly Button capabilityPermissionsButton = new() { Content = "Saved permissions", IsVisible = false };
    private readonly TextBlock capabilitySelection = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    private readonly Button cancelMcpAccessButton = new() { Content = "Cancel MCP access", IsVisible = false };

    internal void SetCapabilityMetadata(IReadOnlyList<McpDisplayedServer> servers, Action manage,
        Action? permissions = null, Action<McpDisplayedServer>? review = null,
        Action<McpDisplayedServer, McpAccessAction>? changeAccess = null, Action? cancelAccess = null)
    {
        if (capabilityPrivacyClosed) { return; }
        capabilitySnapshotActive = servers.Count > 0;
        manageCapability = manage;
        capabilityPermissions = permissions;
        reviewServer = review;
        changeMcpAccess = changeAccess;
        cancelMcpAccess = cancelAccess;
        capabilityServers = servers;
        capabilityRows.SetSnapshot(servers.SelectMany(server => server.Rows));
        RenderCapabilityMetadata();
    }

    internal void SetMcpAccessPending(bool pending)
    {
        if (capabilityPrivacyClosed) { return; }
        mcpAccessPending = pending;
        cancelMcpAccessButton.IsEnabled = pending;
        RenderCapabilityMetadata();
    }

    private void BindCapabilityMetadata(Action<string> run, Panel browseTop, Panel root)
    {
        AutomationProperties.SetName(CapabilityCategory, "MCP capability category; filtering does not connect or discover");
        AutomationProperties.SetName(CapabilityCount, "Matching admitted MCP capability count");
        CapabilityCategory.IsVisible = false;
        CapabilityCategory.SelectionChanged += (_, _) => run("Filter");
        manageCapabilityButton.Click += (_, _) => manageCapability?.Invoke();
        capabilityPermissionsButton.Click += (_, _) => capabilityPermissions?.Invoke();
        cancelMcpAccessButton.Click += (_, _) =>
        {
            if (!cancelMcpAccessButton.IsEnabled || !mcpAccessPending) { return; }
            cancelMcpAccessButton.IsEnabled = false;
            Status.Text = "MCP access cancellation requested. Kora is waiting for the operation to stop.";
            cancelMcpAccess?.Invoke();
        };
        browseTop.Children.Add(CapabilityCategory);
        browseTop.Children.Add(capabilitySelection);
        browseTop.Children.Add(manageCapabilityButton);
        browseTop.Children.Add(capabilityPermissionsButton);
        browseTop.Children.Add(cancelMcpAccessButton);
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(CapabilityCount);
        panel.Children.Add(capabilityCatalogue);
        root.Children.Add(panel);
    }

    private void RenderCapabilityMetadata()
    {
        if (capabilityPrivacyClosed) { return; }
        var visibleCategory = Kind == CustomizationKind.McpServer && capabilitySnapshotActive;
        CapabilityCategory.IsVisible = visibleCategory;
        capabilityCatalogue.IsVisible = visibleCategory;
        CapabilityCount.IsVisible = visibleCategory;
        cancelMcpAccessButton.IsVisible = Kind == CustomizationKind.McpServer && mcpAccessPending && cancelMcpAccess is not null;
        if (!visibleCategory)
        {
            manageCapabilityButton.IsVisible = capabilityPermissionsButton.IsVisible = capabilitySelection.IsVisible = false;
            capabilitySelection.Text = string.Empty;
            capabilityCatalogue.Children.Clear();
            if (Kind == CustomizationKind.McpServer)
            {
                CapabilityCount.IsVisible = true;
                CapabilityCount.Text = "No current server list. Choose Refresh to check configured servers.";
            }
            else { CapabilityCount.Text = string.Empty; }
            return;
        }
        capabilityRows.ApplyFilter(Search.Text, SelectedCapabilityCategory);
        capabilityCatalogue.Children.Clear();
        var visible = capabilityRows.Visible.ToLookup(row => row.ServerId, StringComparer.Ordinal);
        foreach (var server in capabilityServers)
        {
            var view = server.View;
            var group = visible[view.ServerId];
            if (!group.Any() && (view.Items.Length != 0 || !CustomizationMetadataMatch.Matches(
                Search.Text, view.ServerName, server.SourceLabel, server.ScopeLabel))) { continue; }
            var rows = new StackPanel { Spacing = 4 };
            if (server.UnavailableReason is { } reason)
            { rows.Children.Add(new TextBlock { Text = reason, TextWrapping = Avalonia.Media.TextWrapping.Wrap }); }
            else if (reviewServer is not null)
            {
                var edit = new Button { Content = view.HasInventory ? "Edit selections" : "Review server switch" };
                edit.Click += (_, _) => reviewServer?.Invoke(server);
                rows.Children.Add(edit);
            }
            if (server.UnavailableReason is null && server.AccessStatus is { } status && changeMcpAccess is not null)
            {
                rows.Children.Add(new TextBlock
                {
                    Text = McpAccessPresentation.StatusText(status, server.IsEffective && view.ServerIncluded),
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                });
                if (server.AccessAction is { } action)
                {
                    var caption = McpAccessPresentation.ActionLabel(action);
                    var access = new Button { Content = caption, IsEnabled = !mcpAccessPending };
                    AutomationProperties.SetName(access, caption + " for " + view.ServerName);
                    access.Click += (_, _) =>
                    {
                        if (!capabilityPrivacyClosed && !mcpAccessPending && access.IsEffectivelyVisible
                            && ReferenceEquals(TopLevel.GetTopLevel(access), owner))
                        { changeMcpAccess?.Invoke(server, action); }
                    };
                    rows.Children.Add(access);
                }
            }
            if (!view.HasInventory)
            {
                rows.Children.Add(new TextBlock
                {
                    Text = "No capabilities have been discovered for this server. Open Tools in a conversation and choose Manage server capabilities.",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                });
            }
            if (!server.IsEffective && view.ServerIncluded)
            {
                rows.Children.Add(new TextBlock
                {
                    Text = "Check that the source is switched on, then choose Refresh.",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                });
            }
            foreach (var category in Enum.GetValues<McpCapabilityCategory>())
            {
                if (!view.HasInventory || SelectedCapabilityCategory is { } filter && category != filter) { continue; }
                var choices = new StackPanel { Spacing = 4 };
                foreach (var row in group.Where(item => item.Capability.Category == category))
                {
                    var button = new Button
                    {
                        Content = row.Capability.Kind + ": " + row.Label,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                    };
                    ToolTip.SetTip(button, row.SourceLabel + "\n" + row.Capability.Id);
                    button.Click += (_, _) =>
                    {
                        capabilityRows.Select(row);
                        ShowCapabilitySelection();
                    };
                    choices.Children.Add(button);
                }
                var summary = view.Summary(category, view.Selection);
                if (choices.Children.Count == 0)
                { rows.Children.Add(new TextBlock { Text = summary, TextWrapping = Avalonia.Media.TextWrapping.Wrap }); }
                else
                {
                    rows.Children.Add(new Expander { Header = summary, IsExpanded = true, Content = choices });
                }
            }
            capabilityCatalogue.Children.Add(new Expander
            {
                Header = view.ServerName + (server.IsEffective ? " · On" : view.ServerIncluded ? " · Source off" : " · Off"),
                IsExpanded = true,
                Content = rows,
            });
        }
        if (capabilityCatalogue.Children.Count == 0)
        {
            capabilityCatalogue.Children.Add(new TextBlock
            {
                Text = capabilityRows.Total == 0 ? "No capability metadata has passed the required checks. External discovery requires a separate review in Sessions."
                    : "No capabilities match this filter.",
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
        }
        CapabilityCount.Text = capabilityRows.CountText;
        ShowCapabilitySelection();
    }

    private void ShowCapabilitySelection()
    {
        var selected = SelectedCapability is { } candidate && capabilityRows.Visible.Contains(candidate) ? candidate : null;
        manageCapabilityButton.IsEnabled = selected is not null;
        manageCapabilityButton.IsVisible = selected is not null;
        capabilityPermissionsButton.IsVisible = selected is not null && capabilityPermissions is not null;
        capabilitySelection.IsVisible = selected is not null;
        capabilitySelection.Text = selected is null ? string.Empty
            : selected.ServerName + ": " + selected.Label
                + (selected.AvailabilityReason is { } reason ? "\n" + reason : string.Empty);
    }

    private void ClearCapabilityMetadata()
    {
        capabilityPrivacyClosed = true;
        capabilitySnapshotActive = false;
        capabilityRows.ClearPrivate();
        capabilityCatalogue.Children.Clear();
        CapabilityCount.Text = string.Empty;
        capabilitySelection.Text = string.Empty;
        manageCapabilityButton.IsVisible = capabilityPermissionsButton.IsVisible = capabilitySelection.IsVisible = false;
        manageCapability = null;
        capabilityPermissions = null;
        reviewServer = null;
        changeMcpAccess = null;
        cancelMcpAccess = null;
        mcpAccessPending = false;
        cancelMcpAccessButton.IsVisible = false;
        capabilityServers = [];
        CapabilityCategory.SelectedIndex = 0;
    }
}