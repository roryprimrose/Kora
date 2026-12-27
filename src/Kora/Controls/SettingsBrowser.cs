using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Metadata;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Kora.Controls;

public sealed class SettingsBrowser : UserControl, IDisposable
{
    private readonly TextBox search = new()
    {
        PlaceholderText = "Search settings by ID, title, description or value",
        MaxWidth = 440,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
    };
    private readonly Button clearSearch = new()
    {
        Name = "ClearSettingsSearch",
        Content = "x",
        Width = 28,
        Height = 28,
        MinWidth = 0,
        MinHeight = 0,
        Padding = new(0),
        Margin = new(0, 0, 2, 0),
        Background = Brushes.Transparent,
        BorderThickness = new(0),
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        IsEnabled = false,
    };
    private readonly TreeView navigation = new();
    private readonly StackPanel pages = new() { Spacing = 16 };
    private readonly TextBlock resultStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ScrollViewer results;
    private readonly Grid body;
    private readonly List<SettingsCardLayout> cardLayouts = [];
    private bool narrowLayout;
    private readonly List<Entry> entries = [];
    private readonly Dictionary<string, Entry> settingsById = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<TreeViewItem, Scope> scopes = [];
    private readonly List<(Control Control, Scope Scope)> context = [];
    private readonly List<TextBlock> observedText = [];
    private bool initialized;
    private bool disposed;
    private bool filtering;
    private string? appliedQuery;
    // Unfiltered All settings shows pages progressively so the first frame does not lay out every page at once.
    private int revealedPages = int.MaxValue;

    public SettingsBrowser()
    {
        Styles.Add(new Style(selector => selector.OfType<TreeViewItem>())
        {
            Setters = { new Setter(ForegroundProperty, new DynamicResourceExtension("KoraMutedForegroundBrush")) },
        });
        Styles.Add(new Style(selector => selector.OfType<TreeViewItem>().Class(":selected"))
        {
            Setters = { new Setter(ForegroundProperty, new DynamicResourceExtension("KoraForegroundBrush")) },
        });
        AutomationProperties.SetName(search, "Search settings");
        AutomationProperties.SetName(clearSearch, "Clear settings search");
        ToolTip.SetTip(clearSearch, "Clear settings search");
        search.InnerRightContent = clearSearch;
        AutomationProperties.SetName(navigation, "Settings sections");
        AutomationProperties.SetName(resultStatus, "Settings search results");
        search.Name = "SettingsFilter";
        navigation.Name = "SettingsSections";
        results = new ScrollViewer
        {
            Content = pages,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        body = new Grid { ColumnDefinitions = new("210,*"), ColumnSpacing = 16 };
        body.Children.Add(navigation);
        Grid.SetColumn(results, 1);
        body.Children.Add(results);
        // The result count and search share one row so the settings list starts higher.
        var header = new Grid { ColumnSpacing = 16 };
        header.ColumnDefinitions.Add(new(1, GridUnitType.Star));
        header.ColumnDefinitions.Add(new(1, GridUnitType.Star) { MaxWidth = search.MaxWidth });
        resultStatus.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(search, 1);
        header.Children.Add(search);
        header.Children.Add(resultStatus);
        var layout = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 12 };
        layout.Children.Add(header);
        Grid.SetRow(body, 1);
        layout.Children.Add(body);
        Content = layout;
        SizeChanged += OnSizeChanged;
        search.TextChanged += OnSearchChanged;
        clearSearch.Click += OnClearSearch;
        navigation.SelectionChanged += OnSelectionChanged;
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs args)
    {
        var narrow = args.NewSize.Width < 800;
        if (narrow == narrowLayout) { return; }
        narrowLayout = narrow;
        body.ColumnDefinitions = narrow ? new("*,0") : new("210,*");
        body.RowDefinitions = narrow ? new("120,*") : new("*");
        body.ColumnSpacing = narrow ? 0 : 16;
        body.RowSpacing = narrow ? 12 : 0;
        Grid.SetColumn(results, narrow ? 0 : 1);
        Grid.SetRow(results, narrow ? 1 : 0);
    }

    [Content]
    public AvaloniaList<SettingsPage> Items { get; } = [];

    public event EventHandler? SelectionChanged;
    public event EventHandler? ResultsChanged;

    public SettingsPage? SelectedItem
    {
        get => SelectedScope.Page;
        set
        {
            Initialize();
            var wasRevealed = IsFullyRevealed;
            navigation.SelectedItem = scopes.Single(pair =>
                ReferenceEquals(pair.Value.Page, value) && pair.Value.Group.Length == 0).Key;
            CompleteNavigationReveal(wasRevealed);
        }
    }

    public int SelectedIndex
    {
        get => SelectedItem is { } page ? Items.IndexOf(page) : -1;
        set => SelectedItem = value == -1 ? null : Items[value];
    }

    public string Filter
    {
        get => search.Text ?? string.Empty;
        set => search.Text = value;
    }

    public int MatchCount { get; private set; }
    internal TextBox SearchField => search;
    internal TreeView SectionTree => navigation;
    internal bool ShowingOverview { get; private set; }
    internal string SelectedGroup => SelectedScope.Group;
    internal IReadOnlyCollection<string> SettingIds => settingsById.Keys;
    internal string? ExactSettingId
    {
        get
        {
            var query = Filter.Trim();
            var entry = FindSetting(query);
            return entry?.Id;
        }
    }
    public bool IsSettingVisible(string id) => FindSetting(id) is { } entry
        && entry.Control.IsVisible && entry.Page.IsVisible;
    private Scope SelectedScope => navigation.SelectedItem is TreeViewItem item && scopes.TryGetValue(item, out var scope)
        ? scope : new(null, string.Empty);

    public void Initialize()
    {
        if (initialized) { return; }
        initialized = true;
        var all = AddNode(navigation.Items, "All settings", new(null, string.Empty));
        all.IsExpanded = true;
        foreach (var page in Items)
        {
            pages.Children.Add(page);
            var node = AddNode(all.Items, page.Header, new(page, string.Empty));
            var groups = new HashSet<string>(StringComparer.Ordinal);
            var controls = page.GetLogicalDescendants().OfType<Control>().ToArray();
            foreach (var control in controls)
            {
                var group = SettingsSearch.GetGroup(control);
                var id = SettingsSearch.GetId(control);
                if (group.Length > 0 && groups.Add(group))
                { AddNode(node.Items, group, new(page, group)); }
                if (id.Length == 0)
                {
                    if (group.Length > 0) { context.Add((control, new(page, group))); }
                    continue;
                }
                if (control.GetLogicalAncestors().OfType<Control>().TakeWhile(parent => !ReferenceEquals(parent, page))
                    .Any(parent => SettingsSearch.GetId(parent).Length > 0))
                { continue; }
                if (control is Border { Child: Grid grid } && control.Classes.Contains("settings-card")
                    && grid.ColumnDefinitions.Count == 3 && grid.ColumnDefinitions[1].Width == new GridLength(300))
                { cardLayouts.Add(new(grid)); }
                var labels = control.GetLogicalDescendants().OfType<TextBlock>().ToArray();
                var text = labels
                    .Where(block => block.Classes.Contains("settings-title") || block.Classes.Contains("settings-description")
                        || block.FontSize >= 18)
                    .ToArray();
                if (text.Length == 0) { text = labels.Take(2).ToArray(); }
                if (control is TextBlock block) { text = [block]; }
                if (id.Any(char.IsWhiteSpace))
                { throw new InvalidOperationException("A settings row must have exactly one setting ID."); }
                var entry = new Entry(control, page, group, id, text);
                entries.Add(entry);
                if (!settingsById.TryAdd(id, entry))
                { throw new InvalidOperationException("Settings contains a duplicate row ID: " + id); }
                control.PropertyChanged += OnEntryChanged;
                foreach (var label in text)
                {
                    label.PropertyChanged += OnLabelChanged;
                    observedText.Add(label);
                }
            }
        }
        revealedPages = Math.Min(1, Items.Count);
        navigation.SelectedItem = all;
        ApplyFilter();
        ScheduleNextPageReveal();
    }

    /// <summary>Gets whether every page has been revealed; until then, unrevealed settings are reported as not visible.</summary>
    internal bool IsFullyRevealed => revealedPages >= Items.Count;

    private void ScheduleNextPageReveal()
    {
        if (!disposed && !IsFullyRevealed)
        { Dispatcher.UIThread.Post(RevealNextPage, DispatcherPriority.Background); }
    }

    private void RevealNextPage()
    {
        if (disposed || IsFullyRevealed) { return; }
        revealedPages++;
        ApplyFilter();
        ScheduleNextPageReveal();
    }

    internal void BindSettingIdCopy(Func<string, Task> copy, Action<Exception> reportFailure)
    {
        foreach (var entry in entries)
        {
            foreach (var button in entry.Control.GetLogicalDescendants().OfType<SettingActionsButton>())
            {
                if (!button.CanCopySettingId) { continue; }
                button.BindSettingIdCopy(entry.Id, copy, reportFailure);
            }
        }
    }

    public void ShowFilter(string query)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var wasRevealed = IsFullyRevealed;
        SelectedItem = null;
        Filter = query;
        appliedQuery = null;
        ApplyFilter();
        CompleteNavigationReveal(wasRevealed);
        results.Offset = default;
        search.Focus();
    }

    /// <summary>Shows the page that owns a setting and scrolls the setting to the top of the results.</summary>
    public void RevealSetting(string id)
    {
        Initialize();
        var entry = FindSetting(id) ?? throw new InvalidOperationException("Settings does not define the setting: " + id);
        Filter = string.Empty;
        if (!SettingsSearch.GetShowInGroup(entry.Control)) { ShowFilter(entry.Id); }
        else if (!SettingsSearch.GetShowInOverview(entry.Control)) { ShowGroup(entry.Page, entry.Group); }
        else { SelectedItem = entry.Page; }
        // The page becomes visible in this pass; its card position is only known after layout.
        Dispatcher.UIThread.Post(() =>
        {
            if (disposed || !entry.Control.IsVisible) { return; }
            if (entry.Control.TranslatePoint(default, pages) is { } position)
            {
                results.Offset = new Vector(results.Offset.X, Math.Max(0, position.Y - pages.Spacing));
            }
        }, DispatcherPriority.Loaded);
    }

    public void ShowGroup(SettingsPage page, string group)
    {
        Initialize();
        var wasRevealed = IsFullyRevealed;
        Filter = string.Empty;
        scopes.Single(pair => ReferenceEquals(pair.Value.Page, page) && pair.Value.Group.Length == 0).Key.IsExpanded = true;
        navigation.SelectedItem = scopes.Single(pair =>
            ReferenceEquals(pair.Value.Page, page) && string.Equals(pair.Value.Group, group, StringComparison.Ordinal)).Key;
        CompleteNavigationReveal(wasRevealed);
    }

    // Navigation callers act on the destination immediately, so newly revealed pages need templates and layout now.
    private void CompleteNavigationReveal(bool wasRevealed)
    {
        if (!wasRevealed && IsFullyRevealed) { UpdateLayout(); }
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        SizeChanged -= OnSizeChanged;
        foreach (var card in cardLayouts) { card.Dispose(); }
        cardLayouts.Clear();
        search.TextChanged -= OnSearchChanged;
        clearSearch.Click -= OnClearSearch;
        navigation.SelectionChanged -= OnSelectionChanged;
        foreach (var entry in entries) { entry.Control.PropertyChanged -= OnEntryChanged; }
        foreach (var label in observedText) { label.PropertyChanged -= OnLabelChanged; }
    }

    private SectionTreeItem AddNode(ItemCollection items, string title, Scope scope)
    {
        var node = new SectionTreeItem { Header = title };
        AutomationProperties.SetName(node, title);
        scopes.Add(node, scope);
        items.Add(node);
        return node;
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs args)
    {
        clearSearch.IsEnabled = !string.IsNullOrEmpty(search.Text);
        ApplyFilter();
    }

    private void OnClearSearch(object? sender, RoutedEventArgs args)
    {
        search.Text = string.Empty;
        search.Focus();
    }
    private void OnEntryChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == SettingsSearch.NeedsAttentionProperty) { UpdateSectionWarnings(); }
        if (args.Property == SettingsSearch.ValueProperty || args.Property == SettingsSearch.ShowInOverviewProperty
            || args.Property == SettingsSearch.ShowInGroupProperty) { ApplyFilter(); }
    }

    private void UpdateSectionWarnings()
    {
        // A collapsed or unselected section can still contain a match. Don't navigate or re-run the search.
        var affected = new HashSet<Scope>();
        foreach (var entry in entries)
        {
            if (!entry.MatchesFilter || !SettingsSearch.GetNeedsAttention(entry.Control)) { continue; }
            affected.Add(new(entry.Page, entry.Group));
            affected.Add(new(entry.Page, string.Empty));
        }
        foreach (var (node, scope) in scopes)
        {
            var warning = scope.Page is null ? affected.Count > 0 : affected.Contains(scope);
            if (node.Classes.Contains("needs-attention") == warning) { continue; }
            node.Classes.Set("needs-attention", warning);
            AutomationProperties.SetName(node, warning ? $"{node.Header}, needs attention" : (string)node.Header!);
        }
    }

    private void OnLabelChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TextBlock.TextProperty) { ApplyFilter(); }
    }
    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (!ReferenceEquals(args.Source, navigation)) { return; }
        ApplyFilter();
        results.Offset = default;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyFilter()
    {
        if (!initialized || disposed || filtering) { return; }
        filtering = true;
        try
        {
            var query = Filter.Trim();
            // Route a new search once. Tree selection and live value changes only refresh its results.
            var newSearch = !string.Equals(appliedQuery, query, StringComparison.Ordinal);
            appliedQuery = query;
            var exact = FindSetting(query);
            // Model settings moved in the tree, not in the public command and deep-link contract.
            var providerPath = query.Equals("settings.providers", StringComparison.OrdinalIgnoreCase)
                || query.Equals("Providers", StringComparison.OrdinalIgnoreCase);
            var modelPath = query.Equals("settings.models.default-model", StringComparison.OrdinalIgnoreCase)
                || query.Equals("Default model", StringComparison.OrdinalIgnoreCase)
                || query.Equals("Default service and model", StringComparison.OrdinalIgnoreCase)
                || query.Equals("For new chats", StringComparison.OrdinalIgnoreCase);
            // Setup now spans Input and Output. Select their common page but match only the old IDs.
            const string speechSetup = "settings.speech-audio.setup";
            var speechSetupPath = query.Equals(speechSetup, StringComparison.OrdinalIgnoreCase)
                || query.Equals("speech-audio.setup", StringComparison.OrdinalIgnoreCase);
            var path = speechSetupPath ? "settings.speech-audio"
                : providerPath ? "settings.models" : modelPath ? "settings.models.for-new-chats" : query;
            var (namespaceNode, namespaceScope) = scopes.FirstOrDefault(pair =>
                path.Length > 0 && (string.Equals(pair.Value.Namespace, path, StringComparison.OrdinalIgnoreCase)
                || pair.Value.Page is not null && pair.Value.Group.Length == 0
                    && string.Equals(pair.Value.Namespace["settings.".Length..], path, StringComparison.OrdinalIgnoreCase)));
            // These public paths also find rows that moved to a different visual group.
            var movedRowsNamespace = namespaceScope?.Namespace is { } searched
                && (string.Equals(searched, "settings.speech-audio", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(searched, "settings.speech-audio.input", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(searched, "settings.responses.presentation", StringComparison.OrdinalIgnoreCase))
                ? searched + "." : null;
            var isIdPath = query.Contains('.', StringComparison.Ordinal)
                && query.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-');
            if (exact is null && namespaceNode is null && !isIdPath && query.Length > 0)
            {
                var named = entries.Where(entry => entry.Text.Any(block => block.Classes.Contains("settings-title")
                    && string.Equals(block.Text, query, StringComparison.OrdinalIgnoreCase)))
                    .Take(2).ToArray();
                if (named.Length == 1) { exact = named[0]; }
            }
            if (newSearch && namespaceNode is not null)
            {
                navigation.SelectedItem = namespaceNode;
                foreach (var ancestor in namespaceNode.GetLogicalAncestors().OfType<TreeViewItem>())
                { ancestor.IsExpanded = true; }
            }
            else if (newSearch && exact is not null && SelectedScope.Page is not null)
            { navigation.SelectedItem = scopes.Single(pair => pair.Value.Page is null).Key; }
            var scope = SelectedScope;
            ShowingOverview = scope.Group.Length == 0 && (query.Length == 0 || namespaceScope is { Group.Length: 0 });
            // Searching or choosing a section is explicit navigation: its destination must be shown immediately.
            if (query.Length > 0 || scope.Page is not null) { revealedPages = Items.Count; }
            var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var matchingScopes = new HashSet<Scope>();
            foreach (var entry in entries)
            {
                var text = entry.Id + " "
                    + entry.Page.Header + " " + entry.Group + " "
                    + string.Join(" ", entry.Text.Select(block => block.Text)) + " " + SettingsSearch.GetValue(entry.Control);
                var movedRow = movedRowsNamespace is not null && entry.Id.StartsWith(movedRowsNamespace, StringComparison.OrdinalIgnoreCase);
                var matches = speechSetupPath ? entry.Id.StartsWith(speechSetup + ".", StringComparison.OrdinalIgnoreCase)
                    : namespaceScope is not null ? namespaceScope.Contains(entry) || movedRow
                    : exact is not null ? ReferenceEquals(entry, exact)
                    : !isIdPath && terms.All(term => text.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || entry.Keywords.Contains(term, StringComparer.OrdinalIgnoreCase));
                entry.MatchesFilter = matches;
                if (matches)
                {
                    matchingScopes.Add(new(entry.Page, string.Empty));
                    matchingScopes.Add(new(entry.Page, entry.Group));
                }
                entry.Control.IsVisible = matches && (scope.Contains(entry) || movedRow && scope == namespaceScope)
                    && (!ShowingOverview || SettingsSearch.GetShowInOverview(entry.Control))
                    && (query.Length != 0 && namespaceScope is null || SettingsSearch.GetShowInGroup(entry.Control));
            }
            foreach (var (node, category) in scopes)
            { node.IsVisible = category.Page is null || matchingScopes.Contains(category); }
            UpdateSectionWarnings();
            for (var index = 0; index < Items.Count; index++)
            {
                var page = Items[index];
                page.IsVisible = index < revealedPages
                    && entries.Any(entry => ReferenceEquals(entry.Page, page) && entry.Control.IsVisible);
            }
            foreach (var item in context)
            {
                item.Control.IsVisible = entries.Any(entry => ReferenceEquals(entry.Page, item.Scope.Page)
                    && string.Equals(entry.Group, item.Scope.Group, StringComparison.Ordinal) && entry.Control.IsVisible);
            }
            MatchCount = entries.Count(entry => entry.Control.IsVisible);
            // Status pages have no individual settings; the empty line keeps the section tree from shifting.
            resultStatus.Text = query.Length == 0 && scope.Page is { ShowsSettingCount: false } ? string.Empty : MatchCount switch
            {
                0 => "No settings match. Clear the search or choose All settings.",
                1 => "1 setting shown",
                _ => $"{MatchCount} settings shown",
            };
            ResultsChanged?.Invoke(this, EventArgs.Empty);
        }
        finally { filtering = false; }
    }

    private Entry? FindSetting(string id) => settingsById.GetValueOrDefault(id);

    private sealed class SectionTreeItem : TreeViewItem
    {
        protected override Type StyleKeyOverride => typeof(TreeViewItem);

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (ItemCount == 0 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
                || e.Source is not Visual source
                || !ReferenceEquals(source.FindAncestorOfType<TreeViewItem>(includeSelf: true), this)
                || source.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null)
            { return; }
            SetCurrentValue(IsExpandedProperty, true);
        }

        protected override void OnHeaderDoubleTapped(TappedEventArgs e)
        {
            if (ItemCount == 0) { return; }
            SetCurrentValue(IsExpandedProperty, true);
            e.Handled = true;
        }
    }

    private sealed record Scope(SettingsPage? Page, string Group)
    {
        public string Namespace => Page is null ? "settings" : "settings." + Segment(Page.Header)
            + (Group.Length == 0 ? string.Empty : "." + Segment(Group));

        public bool Contains(Entry entry) => (Page is null || ReferenceEquals(Page, entry.Page))
            && (Group.Length == 0 || string.Equals(Group, entry.Group, StringComparison.Ordinal));

        private static string Segment(string title) =>
            string.Join("-", title.ToLowerInvariant().Split([' ', '&'], StringSplitOptions.RemoveEmptyEntries));
    }
    private sealed record Entry(Control Control, SettingsPage Page, string Group, string Id, TextBlock[] Text)
    {
        public string[] Keywords { get; } = SettingsSearch.GetKeywords(Control).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        public bool MatchesFilter { get; set; }
    }
}
