using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace Kora.Controls;

/// <summary>
/// The shared document panel used by session Details, review contents and Customizations. It owns
/// layout and keyboard routing only: header, banner, optional file browser and tabs, a borderless
/// document area with top-right Find and Go to line bars, an editing footer, an Ask box and an
/// optional Details pane. Owners keep content, privacy, review and save authority.
/// </summary>
internal sealed class DocumentPanel : Border
{
    internal const double NarrowWidth = 1000;
    internal const string DocumentTextClass = "document-text";

    private TextBlock title = new()
    {
        [!TextBlock.FontSizeProperty] = DesktopTypography.Size(17), FontWeight = FontWeight.SemiBold,
        TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly WrapPanel stateLabels = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border primaryAction = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border headerExtra = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button more = new() { Name = "DocumentMore", Content = "…", VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    private readonly TextBlock notice = new() { Name = "DocumentNotice", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Border subheader = new() { IsVisible = false };
    private readonly Border banner = new()
    {
        Name = "DocumentBanner", IsVisible = false, Padding = new(10, 8), CornerRadius = new(4), BorderThickness = new(1),
        [!Border.BorderBrushProperty] = new DynamicResourceExtension("KoraWarningBrush"),
        [!Border.BackgroundProperty] = new DynamicResourceExtension("KoraSurfaceAltBrush"),
    };
    private readonly Border tabs = new() { IsVisible = false };
    private readonly Border fileBrowser = new() { IsVisible = false, MinWidth = 140 };
    private readonly GridSplitter browserSplitter = new() { ResizeDirection = GridResizeDirection.Columns, Focusable = true, IsVisible = false };
    private readonly Panel documentArea = new();
    private readonly Border document = new();
    private readonly StackPanel bars = new()
    {
        Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
        Margin = new(0, 4, 16, 0), MaxWidth = 460, ZIndex = 1,
    };
    private readonly Border findBar;
    private readonly Border goToLineBar;
    private readonly Border footer = new() { IsVisible = false };
    private readonly Border ask = new() { IsVisible = false };
    private readonly Border details = new() { Name = "DocumentDetailsPane", IsVisible = false, Width = 320 };
    private readonly Grid body;
    private readonly StackPanel heading;
    private readonly ColumnDefinition browserColumn = new(GridLength.Auto);
    private readonly ColumnDefinition splitterColumn = new(GridLength.Auto);
    private readonly ColumnDefinition detailsColumn = new(GridLength.Auto);
    private Control? findFocus;
    private Control? goToLineFocus;
    private bool narrow;

    internal DocumentPanel()
    {
        findBar = Bar("DocumentFindBar", "Find");
        goToLineBar = Bar("DocumentGoToLineBar", "Go to line");
        bars.Children.Add(findBar);
        bars.Children.Add(goToLineBar);
        documentArea.Children.Add(document);
        documentArea.Children.Add(bars);

        AutomationProperties.SetName(more, "More actions");
        ToolTip.SetTip(more, "More actions");
        var header = new DockPanel { LastChildFill = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(headerExtra);
        actions.Children.Add(primaryAction);
        actions.Children.Add(more);
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        heading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        heading.Children.Add(title);
        heading.Children.Add(stateLabels);
        header.Children.Add(heading);

        body = new Grid { ColumnDefinitions = [browserColumn, splitterColumn, new ColumnDefinition(GridLength.Star), detailsColumn] };
        body.Children.Add(fileBrowser);
        Grid.SetColumn(browserSplitter, 1);
        AutomationProperties.SetName(browserSplitter, "Resize file list");
        body.Children.Add(browserSplitter);
        Grid.SetColumn(documentArea, 2);
        body.Children.Add(documentArea);
        Grid.SetColumn(details, 3);
        body.Children.Add(details);

        var root = new Grid { RowDefinitions = new("Auto,Auto,Auto,Auto,Auto,*,Auto,Auto"), RowSpacing = 6 };
        var rows = new Control[] { header, subheader, notice, banner, tabs, body, footer, ask };
        for (var row = 0; row < rows.Length; row++)
        {
            Grid.SetRow(rows[row], row);
            root.Children.Add(rows[row]);
        }
        Child = root;
        // The document has no box around it in any state, including focus and pointer-over.
        Styles.Add(new Style(selector => selector.OfType<TextBox>().Class(DocumentTextClass).Template().OfType<Border>().Name("PART_BorderElement"))
        {
            Setters =
            {
                new Setter(Border.BorderThicknessProperty, new Thickness(0)),
                new Setter(Border.BackgroundProperty, Brushes.Transparent),
            },
        });
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
        PropertyChanged += (_, args) =>
        {
            if (args.Property == BoundsProperty) { UpdateNarrow(); }
        };
        BoundTitle(title);
    }

    internal event EventHandler? FindClosed;
    internal event EventHandler? GoToLineClosed;
    internal event EventHandler? NarrowChanged;

    internal string? Title
    {
        get => title.Text;
        set => title.Text = value;
    }

    internal TextBlock TitleBlock => title;

    /// <summary>Uses an owner-declared title block, such as one named in the owner's XAML.</summary>
    internal void UseTitle(TextBlock replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        heading.Children[heading.Children.IndexOf(title)] = replacement;
        replacement.VerticalAlignment = VerticalAlignment.Center;
        BoundTitle(replacement);
        title = replacement;
    }
    internal WrapPanel StateLabels => stateLabels;
    internal Button MoreButton => more;
    internal Border Banner => banner;
    internal Border FindBar => findBar;
    internal Border GoToLineBar => goToLineBar;
    internal bool IsNarrow => narrow;
    internal bool IsFindOpen => findBar.IsVisible;
    internal bool IsGoToLineOpen => goToLineBar.IsVisible;
    internal bool IsDetailsOpen => details.Child is not null && details.IsVisible;

    internal Control? PrimaryAction
    {
        get => primaryAction.Child as Control;
        set => primaryAction.Child = value;
    }

    internal Control? HeaderExtra
    {
        get => headerExtra.Child as Control;
        set => headerExtra.Child = value;
    }

    /// <summary>Optional secondary header row, such as provenance.</summary>
    internal Control? Subheader
    {
        get => subheader.Child as Control;
        set { subheader.Child = value; subheader.IsVisible = value is not null; }
    }

    /// <summary>The "…" flyout. The button hides when there is no flyout or the owner reports nothing usable.</summary>
    internal FlyoutBase? MoreFlyout
    {
        get => more.Flyout;
        set { more.Flyout = value; more.IsVisible = value is not null; }
    }

    internal bool MoreVisible
    {
        get => more.IsVisible;
        set => more.IsVisible = value && more.Flyout is not null;
    }

    /// <summary>A plain-English line, such as why an item is read-only.</summary>
    internal string? Notice
    {
        get => notice.Text;
        set { notice.Text = value; notice.IsVisible = !string.IsNullOrEmpty(value); }
    }

    internal TextBlock NoticeBlock => notice;

    /// <summary>A required review or recovery shown above the document. Optional reviews belong in "…".</summary>
    internal Control? BannerContent
    {
        get => banner.Child;
        set { banner.Child = value; UpdateBanner(); }
    }

    internal Control? Tabs
    {
        get => tabs.Child as Control;
        set { tabs.Child = value; tabs.IsVisible = value is not null; }
    }

    internal bool TabsVisible
    {
        get => tabs.IsVisible;
        set => tabs.IsVisible = value && tabs.Child is not null;
    }

    internal Control? FileBrowser
    {
        get => fileBrowser.Child as Control;
        set { fileBrowser.Child = value; UpdateLayoutState(); }
    }

    internal Control? Document
    {
        get => document.Child as Control;
        set => document.Child = value;
    }

    internal Control? FindContent
    {
        get => findBar.Child;
        set => findBar.Child = value;
    }

    internal Control? GoToLineContent
    {
        get => goToLineBar.Child;
        set => goToLineBar.Child = value;
    }

    internal Control? Footer
    {
        get => footer.Child as Control;
        set { footer.Child = value; footer.IsVisible = value is not null; }
    }

    internal bool FooterVisible
    {
        get => footer.IsVisible;
        set => footer.IsVisible = value && footer.Child is not null;
    }

    internal Control? Ask
    {
        get => ask.Child as Control;
        set { ask.Child = value; ask.IsVisible = value is not null; }
    }

    internal bool AskVisible
    {
        get => ask.IsVisible;
        set => ask.IsVisible = value && ask.Child is not null;
    }

    internal Control? Details
    {
        get => details.Child as Control;
        set { details.Child = value; UpdateLayoutState(); }
    }

    internal bool DetailsVisible
    {
        get => details.IsVisible;
        set { detailsRequested = value; UpdateLayoutState(); }
    }

    private bool detailsRequested;

    private bool findAvailable = true;
    private bool goToLineAvailable = true;
    private bool? ownerNarrow;

    /// <summary>Whether Find can open for the current document. Turning it off closes the bar.</summary>
    internal bool FindAvailable
    {
        get => findAvailable;
        set { findAvailable = value; if (!value) { CloseFind(); } }
    }

    /// <summary>Whether Go to line can open for the current document. Turning it off closes the bar.</summary>
    internal bool GoToLineAvailable
    {
        get => goToLineAvailable;
        set { goToLineAvailable = value; if (!value) { CloseGoToLine(); } }
    }

    /// <summary>
    /// Lets an owner that measures its whole window decide the narrow layout. Null uses the panel's own width.
    /// </summary>
    internal void SetNarrow(bool? value)
    {
        ownerNarrow = value;
        UpdateNarrow();
    }

    /// <summary>Opens the Find bar and focuses <paramref name="focus"/>; closes Go to line.</summary>
    internal bool OpenFind(Control? focus = null)
    {
        if (findBar.Child is null || !findAvailable) { return false; }
        CloseGoToLine();
        findFocus = focus ?? findFocus;
        findBar.IsVisible = true;
        return FocusAfterLayout(findFocus ?? findBar);
    }

    /// <summary>Shows the Find bar without moving focus, for example when a query is restored or typed by voice.</summary>
    internal void ShowFind()
    {
        if (findBar.Child is null || findBar.IsVisible || !findAvailable) { return; }
        CloseGoToLine();
        findBar.IsVisible = true;
    }

    internal bool OpenGoToLine(Control? focus = null)
    {
        if (goToLineBar.Child is null || !goToLineAvailable) { return false; }
        CloseFind();
        goToLineFocus = focus ?? goToLineFocus;
        goToLineBar.IsVisible = true;
        return FocusAfterLayout(goToLineFocus ?? goToLineBar);
    }

    internal bool CloseFind()
    {
        if (!findBar.IsVisible) { return false; }
        findBar.IsVisible = false;
        FindClosed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    internal bool CloseGoToLine()
    {
        if (!goToLineBar.IsVisible) { return false; }
        goToLineBar.IsVisible = false;
        GoToLineClosed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Closes the open Find or Go to line bar. Returns false when neither was open.</summary>
    internal bool CloseBars()
    {
        var closed = CloseFind() | CloseGoToLine();
        if (closed) { FocusDocument(); }
        return closed;
    }

    internal bool FocusDocument()
    {
        if (document.Child is not Control content) { return false; }
        return FocusFirst(content);
    }

    /// <summary>Moves focus to the next visible pane: file list, document, open bar, Details, Ask.</summary>
    internal bool CyclePanes(bool backwards)
    {
        var panes = Panes().Where(pane => pane.IsEffectivelyVisible).ToArray();
        if (panes.Length == 0) { return false; }
        var current = Array.FindIndex(panes, pane => pane.IsKeyboardFocusWithin);
        for (var step = 1; step <= panes.Length; step++)
        {
            var index = current < 0
                ? (backwards ? panes.Length - step : step - 1)
                : ((current + (backwards ? -step : step)) % panes.Length + panes.Length) % panes.Length;
            if (FocusFirst(panes[index])) { return true; }
        }
        return false;
    }

    private IEnumerable<Control> Panes()
    {
        yield return fileBrowser;
        yield return document;
        yield return bars;
        yield return details;
        yield return ask;
    }

    private void OnKeyDown(object? sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Handled) { return; }
        eventArgs.Handled = Handle(eventArgs.Key, eventArgs.KeyModifiers);
    }

    /// <summary>
    /// Shared panel keys. Owners whose own tunnel handlers see a key first call this so every
    /// panel resolves Ctrl+F, Ctrl+G, Escape and F6 identically.
    /// </summary>
    internal bool Handle(Key key, KeyModifiers modifiers)
    {
        switch (key)
        {
            case Key.F when modifiers == KeyModifiers.Control: return OpenFind();
            case Key.G when modifiers == KeyModifiers.Control: return OpenGoToLine();
            case Key.Escape when modifiers == KeyModifiers.None: return CloseBars();
            case Key.F6 when modifiers is KeyModifiers.None or KeyModifiers.Shift:
                return CyclePanes(modifiers == KeyModifiers.Shift);
            default: return false;
        }
    }

    private void UpdateBanner() => banner.IsVisible = banner.Child is { IsVisible: true };

    /// <summary>Re-evaluates the banner after the owner changes its content's visibility.</summary>
    internal void RefreshBanner() => UpdateBanner();

    private void UpdateNarrow()
    {
        var value = ownerNarrow ?? (Bounds.Width > 0 && Bounds.Width < NarrowWidth);
        if (value == narrow) { return; }
        narrow = value;
        UpdateLayoutState();
        NarrowChanged?.Invoke(this, EventArgs.Empty);
    }

    // Narrow windows collapse the file list, and Details replaces the document while shown.
    private void UpdateLayoutState()
    {
        var showDetails = detailsRequested && details.Child is not null;
        details.IsVisible = showDetails;
        var browser = fileBrowser.Child is not null && !narrow;
        fileBrowser.IsVisible = browser;
        browserSplitter.IsVisible = browser;
        documentArea.IsVisible = !(narrow && showDetails);
        details.Width = narrow ? double.NaN : 320;
        Grid.SetColumn(details, narrow ? 2 : 3);
    }

    private static Border Bar(string name, string label)
    {
        var bar = new Border
        {
            Name = name, IsVisible = false, Padding = new(8, 6), CornerRadius = new(4), BorderThickness = new(1),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension("KoraBorderBrush"),
            [!Border.BackgroundProperty] = new DynamicResourceExtension("KoraSurfaceBrush"),
            BoxShadow = BoxShadows.Parse("0 2 6 0 #33000000"),
        };
        AutomationProperties.SetName(bar, label);
        return bar;
    }

    private bool FocusAfterLayout(Control target)
    {
        if (TopLevel.GetTopLevel(this) is not null) { UpdateLayout(); }
        return FocusFirst(target);
    }

    // A long title must not take the reading area: it keeps two lines, with the full text in its
    // tooltip and accessible name. Owners bound their own subheader, because only they know whether it scrolls.
    private static void BoundTitle(TextBlock block)
    {
        block.MaxLines = 2;
        block.TextTrimming = TextTrimming.CharacterEllipsis;
        block[!ToolTip.TipProperty] = block[!TextBlock.TextProperty];
    }

    private static bool FocusFirst(Control root)
    {
        if (root.Focusable && root.IsEffectivelyEnabled && root.IsEffectivelyVisible && root.Focus()) { return true; }
        return root.GetVisualDescendants().OfType<Control>()
            .Where(control => control.Focusable && control.IsEffectivelyEnabled && control.IsEffectivelyVisible)
            .Any(control => control.Focus());
    }
}
