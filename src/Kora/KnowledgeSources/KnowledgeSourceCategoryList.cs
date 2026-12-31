using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Markup.Xaml.Styling;

using Kora.Controls;
using Kora.Core.KnowledgeSources;

namespace Kora.KnowledgeSources;

/// <summary>
/// Lists knowledge sources under the shared Built-in, Kora, User and Other categories. Each category has its own
/// toggle-selection list; together they behave as one selection, so a question can still use sources from two categories.
/// The groups and lists are created once and updated in place, so focus and open/closed choices survive a reload.
/// </summary>
internal sealed class KnowledgeSourceCategoryList : UserControl
{
    private readonly Func<string, ComponentCategory> categorize;
    private readonly List<Category> categories = [];
    private IReadOnlyList<KnowledgeSource>? items;
    private string filter = string.Empty;
    private bool updating;

    internal KnowledgeSourceCategoryList(Func<string, ComponentCategory> categorize, IDataTemplate itemTemplate,
        IReadOnlyList<ComponentCategoryAction> addActions)
    {
        this.categorize = categorize;
        Styles.Add(new StyleInclude(new Uri("avares://Kora/")) { Source = new Uri("avares://Kora/Controls/ContentGroupStyles.axaml") });
        var groups = new StackPanel { Spacing = 4 };
        foreach (var category in ComponentCategories.All)
        {
            // Folders a person chooses are User or Other; Kora and Built-in sources aren't added from this list.
            var actions = category is ComponentCategory.User or ComponentCategory.Other ? addActions : [];
            var list = new ListBox { SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle, ItemTemplate = itemTemplate, IsVisible = false };
            AutomationProperties.SetName(list, ComponentCategories.Label(category) + " knowledge sources");
            list.SelectionChanged += (_, _) => { if (!updating) { SelectionChanged?.Invoke(this, EventArgs.Empty); } };
            var empty = ComponentCategories.EmptyNote(actions.Count > 0);
            var group = ComponentCategories.Group(category, 0, new StackPanel { Children = { list, empty } }, actions);
            categories.Add(new(category, list, empty, ComponentCategories.GroupExpander(group), empty.Text ?? string.Empty));
            groups.Children.Add(group);
        }
        Content = groups;
        IsVisible = false;
        AutomationProperties.SetName(this, "Knowledge sources");
    }

    internal event EventHandler? SelectionChanged;

    internal int ItemCount => items?.Count ?? 0;

    /// <summary>Shows only sources whose name, folder, category or state contains this text; counts follow the matches.</summary>
    internal string Filter
    {
        get => filter;
        set
        {
            var text = value.Trim();
            if (string.Equals(text, filter, StringComparison.Ordinal)) { return; }
            filter = text;
            Render();
        }
    }

    /// <summary>Replaces the listed sources; null hides the categories until the list is loaded again.</summary>
    internal IReadOnlyList<KnowledgeSource>? ItemsSource
    {
        get => items;
        set
        {
            items = value;
            Render(reloaded: true);
        }
    }

    // Selected sources that still match stay selected, so typing a search doesn't lose a question's sources.
    private void Render(bool reloaded = false)
    {
        var selected = SelectedItems;
        updating = true;
        try
        {
            foreach (var entry in categories)
            {
                var label = ComponentCategories.Label(entry.Kind);
                var members = items?.Where(source => categorize(source.Folder.CanonicalPath) == entry.Kind
                    && Matches(source, label)).ToArray() ?? [];
                var previous = entry.List.ItemCount;
                entry.List.ItemsSource = members.Length == 0 ? null : members;
                foreach (var source in reloaded ? [] : members.Where(selected.Contains)) { entry.List.SelectedItems?.Add(source); }
                entry.List.IsVisible = members.Length > 0;
                entry.Empty.IsVisible = members.Length == 0;
                entry.Empty.Text = filter.Length > 0 ? "Nothing here matches your search." : entry.EmptyText;
                ComponentCategories.SetCount(entry.Group, previous, members.Length);
            }
            IsVisible = items is not null;
        }
        finally { updating = false; }
        if ((reloaded && selected.Count > 0) || !selected.SequenceEqual(SelectedItems)) { SelectionChanged?.Invoke(this, EventArgs.Empty); }
    }

    private bool Matches(KnowledgeSource source, string category) => filter.Length == 0
        || source.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || source.Folder.CanonicalPath.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || category.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || source.State.ToString().Contains(filter, StringComparison.OrdinalIgnoreCase);

    internal IReadOnlyList<KnowledgeSource> SelectedItems =>
        categories.SelectMany(entry => entry.List.SelectedItems?.OfType<KnowledgeSource>() ?? []).ToArray();

    internal KnowledgeSource? SelectedItem
    {
        get
        {
            var selected = SelectedItems;
            return selected.Count == 0 ? null : selected[0];
        }
        set
        {
            var before = SelectedItems;
            updating = true;
            try
            {
                foreach (var entry in categories)
                {
                    entry.List.SelectedItems?.Clear();
                    if (value is not null && entry.List.ItemsSource is IEnumerable<KnowledgeSource> members && members.Contains(value))
                    { entry.List.SelectedItem = value; }
                }
            }
            finally { updating = false; }
            if (!before.SequenceEqual(SelectedItems)) { SelectionChanged?.Invoke(this, EventArgs.Empty); }
        }
    }

    private sealed record Category(ComponentCategory Kind, ListBox List, TextBlock Empty, Expander Group, string EmptyText);
}
