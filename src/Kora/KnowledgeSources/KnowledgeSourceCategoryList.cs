using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Markup.Xaml.Styling;

using Kora.Controls;
using Kora.Core.KnowledgeSources;

namespace Kora.KnowledgeSources;

/// <summary>
/// Knowledge sources are always user-provided, regardless of the folder's location.
/// Keep the same group and list so focus and expansion survive inventory updates.
/// </summary>
internal sealed class KnowledgeSourceCategoryList : UserControl
{
    private readonly ListBox list;
    private readonly Expander group;
    private readonly TextBlock empty;
    private readonly string? emptyText;
    private IReadOnlyList<KnowledgeSource>? items;
    private string filter = string.Empty;
    private bool updating;

    internal KnowledgeSourceCategoryList(IDataTemplate itemTemplate, IReadOnlyList<ComponentCategoryAction> addActions)
    {
        Styles.Add(new StyleInclude(new Uri("avares://Kora/")) { Source = new Uri("avares://Kora/Controls/ContentGroupStyles.axaml") });
        list = new ListBox { SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle, ItemTemplate = itemTemplate, IsVisible = false };
        AutomationProperties.SetName(list, "User knowledge sources");
        list.SelectionChanged += (_, _) => { if (!updating) { SelectionChanged?.Invoke(this, EventArgs.Empty); } };
        empty = ComponentCategories.EmptyNote(addActions.Count > 0);
        emptyText = empty.Text;
        group = ComponentCategories.Group(ComponentCategory.User, 0, new StackPanel { Children = { list, empty } }, addActions);
        Content = group;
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

    /// <summary>Replaces the listed sources; null hides the group until the list is loaded again.</summary>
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
            var members = items?.Where(Matches).ToArray() ?? [];
            var previous = list.ItemCount;
            list.SelectedItems?.Clear();
            list.ItemsSource = members.Length == 0 ? null : members;
            foreach (var source in reloaded ? [] : selected.Where(members.Contains)) { list.SelectedItems?.Add(source); }
            list.IsVisible = members.Length > 0;
            empty.IsVisible = members.Length == 0;
            empty.Text = filter.Length > 0 ? "Nothing here matches your search." : emptyText;
            ComponentCategories.SetCount(group, previous, members.Length);
            IsVisible = items is not null;
        }
        finally { updating = false; }
        if ((reloaded && selected.Count > 0) || !selected.SequenceEqual(SelectedItems)) { SelectionChanged?.Invoke(this, EventArgs.Empty); }
    }

    private bool Matches(KnowledgeSource source) => filter.Length == 0
        || source.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || source.Folder.CanonicalPath.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || ComponentCategories.Label(ComponentCategory.User).Contains(filter, StringComparison.OrdinalIgnoreCase)
        || source.State.ToString().Contains(filter, StringComparison.OrdinalIgnoreCase);

    internal IReadOnlyList<KnowledgeSource> SelectedItems =>
        list.SelectedItems?.OfType<KnowledgeSource>().ToArray() ?? [];

    internal KnowledgeSource? SelectedItem
    {
        get => list.SelectedItem as KnowledgeSource;
        set
        {
            var before = SelectedItems;
            updating = true;
            try
            {
                list.SelectedItems?.Clear();
                if (value is not null && list.Items.Contains(value)) { list.SelectedItem = value; }
            }
            finally { updating = false; }
            if (!before.SequenceEqual(SelectedItems)) { SelectionChanged?.Invoke(this, EventArgs.Empty); }
        }
    }
}
