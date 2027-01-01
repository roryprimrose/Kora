using System.Globalization;

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace Kora.Controls;

/// <summary>Header actions are siblings of the toggle so they work independently of expansion.</summary>
internal sealed class ComponentCategoryHeader : Grid
{
    private readonly TextBlock count = new();
    private readonly ToggleButton toggle = new() { Name = "ExpanderHeader", Classes = { "content-group-header", "component-category-toggle" } };

    internal ComponentCategoryHeader(Expander group, ComponentCategory category,
        IReadOnlyList<ComponentCategoryAction> addActions, ComponentCategoryLocations? locations)
    {
        ColumnDefinitions = new("Auto,*,Auto,Auto");
        var label = ComponentCategories.Label(category);
        toggle.Bind(ToggleButton.IsCheckedProperty, new Binding(nameof(Expander.IsExpanded)) { Source = group, Mode = BindingMode.TwoWay });
        toggle.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                new Border { Classes = { "count-badge" }, Child = count },
            },
        };
        Children.Add(toggle);
        SetColumnSpan(toggle, 2);
        if (category == ComponentCategory.BuiltIn) { return; }

        var menu = new ContextMenu();
        if (addActions.Count > 0)
        {
            var add = ActionButton(category, "content-group-add", "+", "Add to " + label, 3);
            if (addActions.Count == 1)
            {
                ToolTip.SetTip(add, addActions[0].Caption);
                add.Click += (_, _) => addActions[0].Run();
            }
            else
            {
                var choices = new MenuFlyout();
                foreach (var action in addActions) { choices.Items.Add(MenuAction(action.Caption, action.Run)); }
                add.Flyout = choices;
            }
            foreach (var action in addActions) { menu.Items.Add(MenuAction(action.Caption, action.Run)); }
        }
        if (locations is not null && category == ComponentCategory.User)
        {
            var caption = locations.IsFile ? "Manage configuration files" : "Manage folders";
            var icon = new PathIcon { Data = WorkbenchIcons.Settings, Width = 14, Height = 14 };
            var manage = ActionButton(category, "content-group-manage", icon, caption, 2);
            AutomationProperties.SetAutomationId(manage, "UserManageLocations");
            manage.Click += (_, _) => locations.Open(manage, false);
            menu.Items.Add(MenuAction(caption, () => locations.Open(manage, false)));
        }
        if (locations is { UnavailableCount: > 0 })
        {
            SetColumnSpan(toggle, 1);
            var noun = locations.IsFile ? "file" : "folder";
            var caption = locations.UnavailableCount.ToString(CultureInfo.InvariantCulture) + " " + noun
                + (locations.UnavailableCount == 1 ? " unavailable" : "s unavailable");
            var warning = ActionButton(category, "content-group-warning",
                new TextBlock { Text = caption, TextWrapping = TextWrapping.Wrap }, caption, 1);
            AutomationProperties.SetAutomationId(warning, label + "LocationIssues");
            var help = "Review unavailable " + label + " " + noun + "s";
            AutomationProperties.SetHelpText(warning, help);
            ToolTip.SetTip(warning, help);
            warning.Click += (_, _) => locations.Open(warning, true);
            menu.Items.Add(MenuAction(help, () => locations.Open(warning, true)));
        }
        if (menu.Items.Count > 0)
        {
            group.ContextMenu = menu;
            AutomationProperties.SetHelpText(toggle, "Open the context menu for " + label + " actions.");
        }
    }

    internal void SetCount(string number, string name)
    {
        count.Text = number;
        AutomationProperties.SetName(toggle, name);
    }

    private Button ActionButton(ComponentCategory category, string style, object content, string name, int column)
    {
        var button = new Button { Classes = { style }, Content = content, Tag = category, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        SetColumn(button, column);
        // Actions are declared right to left, but Tab follows the visible order after the toggle.
        Children.Insert(1, button);
        return button;
    }

    private static MenuItem MenuAction(string caption, Action run)
    {
        var item = new MenuItem { Header = caption };
        item.Click += (_, _) => run();
        return item;
    }
}
