using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

using Kora.Controls;
using Kora.Core.Customizations;

namespace Kora;

// Places the editor side in the shared document panel: one header line with the item's name, state labels, one main
// action and "…"; a banner for required recovery; file tabs for multi-file items; the source without a box; Find and
// Go to line bars; the size only while editing; and Ask at the bottom or in the Details pane. The action buttons stay
// in a hidden registry so each action keeps one owner, and the "…" menu mirrors only the ones that can be used now.
internal sealed partial class CustomizationView : IWorkbenchDetailsPane
{
    private readonly DocumentPanel documentPanel = new() { Name = "CustomizationDocumentPanel" };
    private readonly StackPanel primaryActions = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly StackPanel bannerItems = new() { Spacing = 6 };
    private readonly StackPanel recoveryBanner = new() { Orientation = Orientation.Horizontal, Spacing = 8, IsVisible = false };
    private readonly StackPanel askHost = new() { Spacing = 6 };
    private readonly StackPanel detailsPane = new() { Spacing = 10, Margin = new(12, 0, 0, 0) };
    private readonly StackPanel fileEditBar = new() { Orientation = Orientation.Horizontal, Spacing = 4, IsVisible = false };
    private readonly Button backToList = new() { Content = "← List", IsVisible = false };
    private readonly Dictionary<string, MenuItem> mirrorItems = new(StringComparer.Ordinal);
    private readonly List<(MenuItem Item, Func<bool> Usable)> mirrorRules = [];
    private StackPanel? saveSplit;
    private readonly Grid? rootGrid;
    private bool detailsPaneVisible;
    private bool listRequested;
    private bool narrowWindow;
    private bool shownWritable;
    private bool shownRecovery;
    private bool shownDisabled;

    /// <summary>True while a window narrower than 1000 units shows an item, so the document gets the whole width.</summary>
    internal bool IsListCollapsed => narrowWindow && shownSource is not null && !listRequested && !IsKnowledgeSourcesSelected;
    internal DocumentPanel DocumentPanel => documentPanel;
    internal Button BackToList => backToList;

    public bool HasDetailsPane => shownSource is not null;
    public bool DetailsPaneVisible => detailsPaneVisible && HasDetailsPane;
    public event EventHandler? DetailsPaneChanged;

    public void SetDetailsPaneVisible(bool visible)
    {
        detailsPaneVisible = visible;
        UpdateDetailsPane();
    }

    private DocumentPanel ComposeDocumentPanel(Panel registry, Panel header, Panel components)
    {
        // The registry keeps every action's button and enable state; it is never shown itself. It sits outside the
        // panel's template so its buttons stay in the visual tree even before an item is shown.
        var hidden = new Panel { IsVisible = false };
        hidden.Children.Add(registry);
        hidden.Children.Add(components);
        DockPanel.SetDock(hidden, Dock.Top);
        detail.Children.Add(hidden);
        AddFileEditBar(components);
        ((Panel)builtInSkillPanel.Parent!).Children.Remove(builtInSkillPanel);
        primaryActions.Children.Add(builtInSkillPanel);
        documentPanel.HeaderExtra = backToList;
        AutomationProperties.SetName(backToList, "Back to the customization list");
        ToolTip.SetTip(backToList, "Show the list of customizations");
        backToList.Click += (_, _) =>
        {
            listRequested = true;
            UpdateListCollapse();
            Kinds.Focus();
        };
        documentPanel.PrimaryAction = primaryActions;
        documentPanel.MoreFlyout = itemMenu.Flyout;
        itemMenu.Flyout = null;
        AddMirrors();
        if (documentPanel.MoreFlyout is PopupFlyoutBase more) { more.Opening += (_, _) => UpdateMirrors(); }

        header.Children.Add(fileEditBar);
        documentPanel.Subheader = header;

        var recoveryText = new TextBlock
        {
            Text = "This item needs recovery before you can change it.",
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        };
        recoveryBanner.Children.Add(recoveryText);
        var reviewRecovery = actions["Review recovery"];
        registry.Children.Remove(reviewRecovery);
        recoveryBanner.Children.Add(reviewRecovery);
        bannerItems.Children.Add(recoveryBanner);
        foreach (var item in new Control[] { finishRenamePanel, powerShellWarning })
        {
            ((Panel)item.Parent!).Children.Remove(item);
            bannerItems.Children.Add(item);
        }
        foreach (var item in bannerItems.Children)
        { item.PropertyChanged += (_, change) => { if (change.Property == IsVisibleProperty) { UpdateBanner(); } }; }
        documentPanel.BannerContent = bannerItems;

        Files.ItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel());
        AutomationProperties.SetName(Files, "Files in this item");
        documentPanel.Tabs = Files;
        Files.PropertyChanged += (_, change) =>
        {
            if (change.Property == ItemsControl.ItemCountProperty || change.Property == IsVisibleProperty) { UpdatePanelChrome(); }
        };
        Files.ContextMenu = FileMenu();

        Editor.Classes.Add(DocumentPanel.DocumentTextClass);
        var document = new Panel();
        document.Children.Add(Editor);
        document.Children.Add(new ScrollViewer { Content = McpFields });
        documentPanel.Document = document;
        documentPanel.FindContent = bufferFindPanel;
        documentPanel.GoToLineContent = linePane;
        documentPanel.FindClosed += (_, _) => RetireBufferFind(clearQuery: true);
        documentPanel.GoToLineClosed += (_, _) => CancelGoToLine();

        var footer = new StackPanel { Spacing = 4 };
        footer.Children.Add(SourceSizeStatus);
        footer.Children.Add(Status);
        documentPanel.Footer = footer;

        documentPanel.Ask = askHost;
        detailsPane.Children.Add(new TextBlock { Text = "Details", FontWeight = FontWeight.SemiBold });
        detailsPane.Children.Add(Details);
        Details.PropertyChanged += (_, change) => { if (change.Property == TextBlock.TextProperty) { UpdatePanelChrome(); } };
        documentPanel.Details = new ScrollViewer { Content = detailsPane };
        AutomationProperties.SetName(documentPanel.Details, "Details for this item");

        Editor.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBox.IsReadOnlyProperty || change.Property == IsVisibleProperty) { UpdatePanelChrome(); }
        };
        builtInSkillPanel.PropertyChanged += (_, change) =>
        { if (change.Property == IsVisibleProperty) { UpdatePanelChrome(); } };
        PropertyChanged += (_, change) =>
        {
            if (change.Property != BoundsProperty) { return; }
            var narrow = Bounds.Width > 0 && Bounds.Width < DocumentPanel.NarrowWidth;
            if (narrow == narrowWindow) { return; }
            narrowWindow = narrow;
            documentPanel.SetNarrow(narrow);
            UpdateListCollapse();
        };
        return documentPanel;
    }

    private void AddFileEditBar(Panel components)
    {
        components.Children.Remove(FileName);
        fileEditBar.Children.Add(new TextBlock { Text = "File", VerticalAlignment = VerticalAlignment.Center });
        fileEditBar.Children.Add(FileName);
        foreach (var action in new[] { "Add file", "Rename file" })
        {
            var button = actions[action];
            components.Children.Remove(button);
            fileEditBar.Children.Add(button);
            button.Click += (_, _) => fileEditBar.IsVisible = false;
        }
        var cancel = new Button { Content = "Cancel", Margin = new(2) };
        AutomationProperties.SetName(cancel, "Cancel adding or renaming a file");
        cancel.Click += (_, _) => fileEditBar.IsVisible = false;
        fileEditBar.Children.Add(cancel);
    }

    private ContextMenu FileMenu()
    {
        var menu = new ContextMenu();
        foreach (var (header, action) in new[] { ("Add file…", "Add file"), ("Rename file…", "Rename file"), ("Remove file", "Remove file") })
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => ChooseFileAction(action);
            menu.Items.Add(item);
        }
        menu.Opening += (_, _) =>
        {
            foreach (var item in menu.Items.OfType<MenuItem>())
            {
                var action = ((string)item.Header!).TrimEnd('…');
                item.IsVisible = actions[action].IsEnabled;
            }
        };
        return menu;
    }

    private void ChooseFileAction(string action)
    {
        var button = actions[action];
        if (!button.IsEnabled) { return; }
        if (action is "Remove file") { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); return; }
        actions["Add file"].IsVisible = action is "Add file";
        actions["Rename file"].IsVisible = action is "Rename file";
        FileName.Text = action is "Rename file" ? Files.SelectedItem as string ?? string.Empty : string.Empty;
        fileEditBar.IsVisible = true;
        UpdateLayout();
        FileName.Focus();
        FileName.SelectAll();
    }

    private void AddMirrors()
    {
        if (documentPanel.MoreFlyout is not MenuFlyout menu) { return; }
        menu.Items.Insert(0, new Separator());
        var index = 0;
        void Mirror(string header, Func<bool> usable, Action choose)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => { if (usable()) { choose(); } };
            mirrorItems.Add(header, item);
            mirrorRules.Add((item, usable));
            menu.Items.Insert(index++, item);
        }
        void MirrorButton(string action) => Mirror(action,
            () => actions[action] is { IsEnabled: true, IsVisible: true },
            () => actions[action].RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        Mirror("Create Kora adaptation", () => actions["Create Kora adaptation"] is { IsEnabled: true, IsVisible: false },
            () => actions["Create Kora adaptation"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        Mirror("Save as copy", () => menuItems["Save as copy"].IsEnabled && saveSplit?.IsVisible != true,
            () => menuItems["Save as copy"].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
        foreach (var action in new[] { "Run selected with Copilot", "Stop selected Copilot request", "Run selected with Claude",
            "Stop selected Claude request", "Reload", "Review original registration", "Withdraw original registration", "Compare external" })
        { MirrorButton(action); }
        Mirror("Review recovery", () => actions["Review recovery"].IsEnabled && !recoveryBanner.IsVisible,
            () => actions["Review recovery"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        Mirror("Go to line", () => bufferFindPanel.IsVisible && Editor.IsVisible, BeginGoToLine);
        Mirror("Add file…", () => actions["Add file"].IsEnabled, () => ChooseFileAction("Add file"));
        Mirror("Rename file…", () => actions["Rename file"].IsEnabled, () => ChooseFileAction("Rename file"));
        Mirror("Remove file", () => actions["Remove file"].IsEnabled, () => ChooseFileAction("Remove file"));
    }

    private void UpdateMirrors()
    {
        foreach (var (item, usable) in mirrorRules) { item.IsVisible = usable(); }
        if (documentPanel.MoreFlyout is MenuFlyout menu)
        {
            var any = menu.Items.OfType<MenuItem>().Any(item => item.IsVisible && item.IsEnabled);
            var separator = menu.Items.OfType<Separator>().FirstOrDefault();
            if (separator is not null)
            {
                separator.IsVisible = mirrorRules.Any(rule => rule.Item.IsVisible)
                    && menu.Items.OfType<MenuItem>().Except(mirrorRules.Select(rule => rule.Item)).Any(item => item.IsVisible);
            }
            documentPanel.MoreVisible = shownSource is not null && any;
        }
    }

    private void UpdatePanel(CustomizationSource? source, bool writable, bool recovery, bool disabled)
    {
        shownWritable = writable;
        shownRecovery = recovery;
        shownDisabled = disabled;
        listRequested = false;
        if (source is null) { fileEditBar.IsVisible = false; }
        UpdatePanelChrome();
        UpdateListCollapse();
        UpdateDetailsPane();
    }

    private void UpdatePanelChrome()
    {
        var source = shownSource;
        documentPanel.Title = source?.Name;
        documentPanel.StateLabels.Children.Clear();
        if (source is not null)
        {
            if (source.Scope == CustomizationScope.BuiltIn) { AddStateLabel("Built in"); }
            if (!shownWritable) { AddStateLabel("Read-only"); }
            if (shownDisabled) { AddStateLabel("Turned off"); }
            if (shownRecovery) { AddStateLabel("Needs recovery"); }
        }
        var editing = source is not null && Editor.IsVisible && !Editor.IsReadOnly;
        if (saveSplit is not null) { saveSplit.IsVisible = source is not null && actions["Save"].IsEnabled; }
        var adapt = actions["Create Kora adaptation"];
        adapt.IsVisible = adapt.IsEnabled && saveSplit?.IsVisible != true && !builtInSkillPanel.IsVisible;
        SourceSizeStatus.IsVisible = editing && bufferFindPanel.IsVisible;
        documentPanel.Notice = source is null || shownWritable || shownRecovery ? null
            : actions["Review original registration"].IsEnabled
                ? "To edit or delete this shared instruction, choose … > Review original registration. Each change needs separate confirmation."
            : adapt.IsEnabled ? "This is read-only. To change it, create a Kora adaptation, your own copy that you can edit."
            : menuItems["Save as copy"].IsEnabled ? "This is read-only. To change it, choose Save as copy in the … menu and edit the copy."
            : "This is read-only, so it can't be changed here.";
        recoveryBanner.IsVisible = shownRecovery && actions["Review recovery"].IsEnabled;
        documentPanel.TabsVisible = Files.IsVisible && Files.ItemCount > 1;
        if (!Files.IsVisible || !actions["Add file"].IsEnabled) { fileEditBar.IsVisible = false; }
        actions["Refine"].IsVisible = actions["Refine"].IsEnabled;
        askHost.IsVisible = source is not null && Request.IsEnabled;
        Request.PlaceholderText = shownWritable
            ? $"Ask {AssistantNameDisplay.Current.Name} to change this..."
            : "Describe what you want when you run this...";
        UpdateAsk();
        UpdateBanner();
        UpdateMirrors();
        DetailsPaneChanged?.Invoke(this, EventArgs.Empty);
    }

    private void AddStateLabel(string text) => documentPanel.StateLabels.Children.Add(new Border
    {
        Padding = new(6, 1), Margin = new(0, 0, 4, 0), CornerRadius = new(3), BorderThickness = new(1),
        [!Border.BorderBrushProperty] = new DynamicResourceExtension("KoraBorderBrush"),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = text, [!TextBlock.FontSizeProperty] = DesktopTypography.Size(11),
            [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("KoraMutedForegroundBrush"),
        },
    });

    private void UpdateBanner()
    {
        bannerItems.IsVisible = bannerItems.Children.Any(item => item.IsVisible);
        documentPanel.RefreshBanner();
    }

    // The one Ask box sits at the bottom of the document, or at the bottom of the Details pane while that is shown.
    private void UpdateAsk()
    {
        var inDetails = DetailsPaneVisible;
        var parent = askHost.Parent;
        if (inDetails && !ReferenceEquals(parent, detailsPane))
        {
            documentPanel.Ask = null;
            detailsPane.Children.Add(askHost);
        }
        else if (!inDetails && ReferenceEquals(parent, detailsPane))
        {
            detailsPane.Children.Remove(askHost);
            documentPanel.Ask = askHost;
        }
        documentPanel.AskVisible = !inDetails && askHost.IsVisible;
    }

    private void UpdateDetailsPane()
    {
        documentPanel.DetailsVisible = DetailsPaneVisible;
        UpdateAsk();
        DetailsPaneChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateListCollapse()
    {
        if (rootGrid is not null)
        {
            var collapsed = IsListCollapsed;
            rootGrid.ColumnDefinitions[0].Width = collapsed ? new GridLength(0) : new GridLength(210);
            rootGrid.ColumnDefinitions[1].Width = collapsed ? new GridLength(0) : new GridLength(380);
            rootGrid.ColumnSpacing = collapsed ? 0 : 16;
            backToList.IsVisible = collapsed;
        }
        UpdateBrowseWidth();
    }
}
