using System.Globalization;

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

using Kora.Core.Customizations;
using Kora.Core.Dependencies;

namespace Kora.Controls;

/// <summary>
/// Builds the shared category groups used by every component list: each category is always shown, with a count pill,
/// and offers its add actions from a + button and a context menu on the heading.
/// </summary>
internal static class ComponentCategories
{
    internal static IReadOnlyList<ComponentCategory> All { get; } = Enum.GetValues<ComponentCategory>();

    internal static string Label(ComponentCategory category) => category == ComponentCategory.BuiltIn ? "Built-in" : category.ToString();

    internal static ComponentCategory From(CustomizationScope scope) => scope switch
    {
        CustomizationScope.BuiltIn => ComponentCategory.BuiltIn,
        CustomizationScope.Kora => ComponentCategory.Kora,
        CustomizationScope.User => ComponentCategory.User,
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unknown customization scope."),
    };

    /// <summary>Classifies a folder as Kora when it is under Kora's app data, User when under the profile, otherwise Other.</summary>
    internal static ComponentCategory ForFolder(string path, IReadOnlyList<string> koraRoots, string userProfile)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(koraRoots);
        if (koraRoots.Any(root => IsUnder(path, root))) { return ComponentCategory.Kora; }
        return IsUnder(path, userProfile) ? ComponentCategory.User : ComponentCategory.Other;
    }

    internal static Func<string, ComponentCategory> FolderClassifier(IApplicationDataPaths? paths)
    {
        string[] roots = paths is null ? [] : [paths.LocalRoot, paths.RoamingRoot];
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return path => ForFolder(path, roots, profile);
    }

    /// <summary>
    /// Creates one category group. Empty groups start collapsed but stay listed so every category and its count is visible.
    /// A category that accepts new items also gets an add (+) button at the right of its heading, like VS Code.
    /// </summary>
    internal static Control Group(ComponentCategory category, int count, Control content, IReadOnlyList<ComponentCategoryAction> addActions)
    {
        var group = Expander(category, count, content, addActions);
        if (addActions.Count == 0) { return group; }
        var label = Label(category);
        var add = new Button
        {
            Content = "+",
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Tag = category,
        };
        add.Classes.Add("content-group-add");
        AutomationProperties.SetName(add, "Add to " + label);
        ToolTip.SetTip(add, addActions.Count == 1 ? addActions[0].Caption : "Add to " + label);
        add.Click += (_, _) =>
        {
            if (addActions.Count == 1) { addActions[0].Run(); }
            else { group.ContextMenu!.Open(add); }
        };
        return new Panel { Children = { group, add } };
    }

    /// <summary>The category group inside a control returned by <see cref="Group"/>.</summary>
    internal static Expander GroupExpander(Control group) => group as Expander ?? ((Panel)group).Children.OfType<Expander>().Single();

    /// <summary>
    /// Updates a group's count in place. A group that gains its first item opens; one that becomes empty closes.
    /// Otherwise the person's open or closed choice is kept.
    /// </summary>
    internal static void SetCount(Expander group, int previous, int count)
    {
        ArgumentNullException.ThrowIfNull(group);
        var category = (ComponentCategory)group.Tag!;
        group.Header = Header(category, count);
        AutomationProperties.SetName(group, Label(category) + " (" + count.ToString(CultureInfo.InvariantCulture) + ")");
        if ((previous == 0) != (count == 0)) { group.IsExpanded = count > 0; }
    }

    private static StackPanel Header(ComponentCategory category, int count)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        header.Children.Add(new TextBlock { Text = Label(category), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var badge = new Border { Child = new TextBlock { Text = count.ToString(CultureInfo.InvariantCulture) } };
        badge.Classes.Add("count-badge");
        header.Children.Add(badge);
        return header;
    }

    private static Expander Expander(ComponentCategory category, int count, Control content, IReadOnlyList<ComponentCategoryAction> addActions)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(addActions);
        var label = Label(category);
        var group = new Expander
        {
            Header = Header(category, count),
            IsExpanded = count > 0,
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Tag = category,
        };
        group.Classes.Add("content-group");
        AutomationProperties.SetName(group, label + " (" + count.ToString(CultureInfo.InvariantCulture) + ")");
        if (addActions.Count > 0)
        {
            var menu = new ContextMenu();
            foreach (var action in addActions)
            {
                var item = new MenuItem { Header = action.Caption };
                item.Click += (_, _) => action.Run();
                menu.Items.Add(item);
            }
            group.ContextMenu = menu;
            AutomationProperties.SetHelpText(group, "Open the context menu on this heading to add to " + label + ".");
        }
        return group;
    }

    /// <summary>The short note shown inside an empty category.</summary>
    internal static TextBlock EmptyNote(bool canAdd) => new()
    {
        Text = canAdd ? "None yet. Choose + to add one." : "None.",
        TextWrapping = TextWrapping.Wrap,
        Margin = new(8, 2, 0, 2),
        [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("KoraMutedForegroundBrush"),
    };

    private static bool IsUnder(string path, string? root)
    {
        if (string.IsNullOrWhiteSpace(root)) { return false; }
        var trimmed = Path.TrimEndingDirectorySeparator(root);
        return path.Equals(trimmed, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(trimmed + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
