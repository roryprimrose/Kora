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
/// Builds the shared category groups used by every component list, including groups with no matching items.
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

    internal static ComponentCategory ForFolder(string path, IReadOnlyList<string> koraRoots)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(koraRoots);
        return koraRoots.Any(root => IsUnder(path, root)) ? ComponentCategory.Kora : ComponentCategory.User;
    }

    internal static Func<string, ComponentCategory> FolderClassifier(IApplicationDataPaths? paths)
    {
        string[] roots = paths is null ? [] : [paths.LocalRoot, paths.RoamingRoot];
        return path => ForFolder(path, roots);
    }

    internal static Expander Group(ComponentCategory category, int count, Control content,
        IReadOnlyList<ComponentCategoryAction> addActions, ComponentCategoryLocations? locations = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(addActions);
        var group = new Expander
        {
            Classes = { "content-group", "component-category" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsExpanded = count > 0,
            Content = content,
            Tag = category,
        };
        group.Header = new ComponentCategoryHeader(group, category, addActions, locations);
        SetCount(group, count, count);
        return group;
    }

    /// <summary>
    /// Updates a group's count in place. A group that gains its first item opens; one that becomes empty closes.
    /// Otherwise the person's open or closed choice is kept.
    /// </summary>
    internal static void SetCount(Expander group, int previous, int count)
    {
        ArgumentNullException.ThrowIfNull(group);
        var category = (ComponentCategory)group.Tag!;
        var number = count.ToString(CultureInfo.InvariantCulture);
        var name = Label(category) + " (" + number + ")";
        ((ComponentCategoryHeader)group.Header!).SetCount(number, name);
        AutomationProperties.SetName(group, name);
        if ((previous == 0) != (count == 0)) { group.IsExpanded = count > 0; }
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
