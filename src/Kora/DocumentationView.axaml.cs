using System.ComponentModel;
using System.Text;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

using Kora.Application.Documentation;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;

using Markdig;

namespace Kora;

public sealed partial class DocumentationView : UserControl, IDisposable
{
    private readonly MainViewModel viewModel;
    private readonly IUserDocumentationProvider documentation;
    private readonly IReadOnlyList<UserDocumentationPage> pages;
    private readonly List<(UserDocumentationPage Page, string SearchText)> pageLinks = [];
    private readonly SettingsWindowController? settings;
    private UserDocumentationPage? currentPage;
    private IReadOnlyList<NativeTextSection> currentSections = [];
    private string[] searchTerms = [];
    private ListBoxItem? pressedResult;
    private readonly Window owner;
    private bool disposed;
    internal event EventHandler? TitleChanged;
    internal string DisplayTitle => $"{viewModel.AssistantName} Documentation";
    internal Task SettingNavigation { get; private set; } = Task.CompletedTask;

    public DocumentationView() => throw new InvalidOperationException("Documentation requires an explicit host-owned view.");

    public DocumentationView(
        IUserDocumentationProvider documentation,
        MainViewModel viewModel,
        Window owner,
        SettingsWindowController? settings = null)
    {
        ArgumentNullException.ThrowIfNull(documentation);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(owner);
        this.documentation = documentation;
        this.viewModel = viewModel;
        this.owner = owner;
        this.settings = settings;
        InitializeComponent();
        DataContext = viewModel;
        GuideLayout.SizeChanged += (_, args) =>
        {
            var narrow = args.NewSize.Width < 540;
            GuideLayout.ColumnDefinitions[0].Width = narrow ? GridLength.Star : new(270);
            GuideLayout.ColumnDefinitions[1].Width = narrow ? new(0) : GridLength.Star;
            GuideLayout.RowDefinitions[1].Height = narrow ? new(2, GridUnitType.Star) : new(0);
            Grid.SetColumn(GuideReader, narrow ? 0 : 1);
            Grid.SetRow(GuideReader, narrow ? 1 : 0);
        };

        pages = documentation.GetPages();
        foreach (var page in pages)
        {
            pageLinks.Add((page, page.Title + " " + Markdown.ToPlainText(page.Markdown)));
        }

        NavigationPanel.ItemsSource = pages;
        DocumentationFilter.TextChanged += OnSearchChanged;
        SearchClear.Attach(DocumentationFilter, "Clear documentation search", button: ClearDocumentationSearch);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        owner.Closed += OnClosed;
        UpdateTitle();
        RenderPage(documentation.GetStartPage());
        NavigationPanel.SelectionChanged += OnPageSelected;
        NavigationPanel.AddHandler(KeyDownEvent, OnResultKeyDown, RoutingStrategies.Tunnel);
        NavigationPanel.AddHandler(PointerPressedEvent, OnResultPressed, RoutingStrategies.Tunnel);
        NavigationPanel.AddHandler(PointerReleasedEvent, OnResultReleased, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs args)
    {
        var query = DocumentationFilter.Text ?? string.Empty;
        pressedResult = null;
        searchTerms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var matches = searchTerms.Length == 0 ? pages : pageLinks
            .Where(link => searchTerms.All(term => link.SearchText.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .Select(link => link.Page).ToArray();
        NavigationPanel.ItemsSource = matches;
        NavigationPanel.SelectedItem = currentPage;
        NoMatchingPages.IsVisible = matches.Count == 0;
        if (matches.Count > 0) { NavigationPanel.ScrollIntoView(0); }
    }

    private bool CanNavigate => !disposed && IsEffectivelyVisible && ReferenceEquals(TopLevel.GetTopLevel(this), owner)
        && owner.IsVisible && owner.WindowState != WindowState.Minimized && viewModel.CanRevealPrivatePresentation;

    private void OnPageSelected(object? sender, SelectionChangedEventArgs args)
    {
        if (NavigationPanel.SelectedItem is not UserDocumentationPage page || ReferenceEquals(page, currentPage)) { return; }
        if (!CanNavigate)
        {
            NavigationPanel.SelectedItem = currentPage;
            viewModel.ReportHostInteractionFailure("That help page can't be shown right now. Make sure the help window is open, then try again.");
            return;
        }
        RenderPage(page);
        if (searchTerms.Length > 0) { ShowSearchMatch(page); }
    }

    // Activating an already selected result does not raise SelectionChanged.
    private void OnResultPressed(object? sender, PointerPressedEventArgs args)
    {
        pressedResult = searchTerms.Length > 0 && currentPage is not null && ReferenceEquals(currentPage, NavigationPanel.SelectedItem)
            && args.GetCurrentPoint(NavigationPanel).Properties.IsLeftButtonPressed
            && NavigationPanel.ContainerFromItem(currentPage) is ListBoxItem row
            && new Rect(row.Bounds.Size).Contains(args.GetPosition(row)) ? row : null;
    }

    private void OnResultReleased(object? sender, PointerReleasedEventArgs args)
    {
        var row = pressedResult;
        pressedResult = null;
        if (args.InitialPressMouseButton == MouseButton.Left && row is { IsEffectivelyVisible: true }
            && currentPage is { } page && ReferenceEquals(page, NavigationPanel.SelectedItem)
            && ReferenceEquals(row, NavigationPanel.ContainerFromItem(page))
            && new Rect(row.Bounds.Size).Contains(args.GetPosition(row)))
        { ShowSearchMatch(page); }
    }

    private void OnResultKeyDown(object? sender, KeyEventArgs args)
    {
        if (searchTerms.Length == 0 || args.KeyModifiers != KeyModifiers.None || args.Key is not (Key.Enter or Key.Space)
            || args.Source is not ListBoxItem { DataContext: UserDocumentationPage page }) { return; }
        args.Handled = true;
        if (ReferenceEquals(page, NavigationPanel.SelectedItem)) { ShowSearchMatch(page); }
        else { NavigationPanel.SelectedItem = page; }
    }

    private void ShowSearchMatch(UserDocumentationPage page)
    {
        if (!CanNavigate || !ReferenceEquals(page, currentPage)) { return; }
        var terms = searchTerms.Where(term => !page.Title.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (terms.Length == 0)
        {
            ScrollToHeading(page, null);
            return;
        }
        var best = (Matches: 0, HeadingMatches: 0);
        TextBlock? target = null;
        var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        TextBlock? heading = null;
        var headingMatches = 0;
        for (var index = 0; index < currentSections.Count; index++)
        {
            var section = currentSections[index];
            var text = ReadableText(section);
            if (section.HeadingId is not null)
            {
                heading = DocumentPanel.Children[index] is GuideParagraph paragraph
                    ? paragraph.Text : DocumentPanel.Children[index] as TextBlock;
                matched.Clear();
            }
            foreach (var term in terms)
            {
                if (text.Contains(term, StringComparison.OrdinalIgnoreCase)) { matched.Add(term); }
            }
            if (section.HeadingId is not null) { headingMatches = matched.Count; }
            if (matched.Count > best.Matches || matched.Count == best.Matches && headingMatches > best.HeadingMatches)
            {
                best = (matched.Count, headingMatches);
                target = heading;
            }
        }
        ScrollToHeading(page, target);
    }

    private static string ReadableText(NativeTextSection section)
    {
        if (section.GuideLinks.Count == 0) { return section.Text; }
        var text = new StringBuilder();
        var offset = 0;
        foreach (var link in section.GuideLinks)
        {
            text.Append(section.Text, offset, link.LabelEnd - offset);
            offset = link.End;
        }
        return text.Append(section.Text, offset, section.Text.Length - offset).ToString();
    }

    private void RenderPage(UserDocumentationPage page, string? heading = null)
    {
        var result = MarkdownDocumentRenderer.Renderer.Render(page.Markdown, images: documentation.GetImages(), guide: true);
        var target = heading is null ? null : result.Sections.SingleOrDefault(
            section => string.Equals(section.HeadingId, heading, StringComparison.Ordinal));
        if (heading is not null && target is null)
        {
            GuideStatus.Text = "This section isn't in the guide. Choose a page from the Help list.";
            return;
        }
        currentPage = page;
        currentSections = result.Sections;
        NavigationPanel.SelectedItem = page;
        GuideStatus.Text = string.Empty;
        DocumentPanel.Children.Clear();
        var controls = MarkdownDocumentRenderer.CreateControls(result);
        Control? headingControl = null;
        for (var index = 0; index < controls.Count; index++)
        {
            var control = controls[index];
            if (control is CodeHighlighting.NativeCodeBlock code) { DesktopTypography.BindDocument(code.Reader); }
            if (control is TextBlock paragraph) { DesktopTypography.BindDocument(paragraph); }
            if (!result.IsFallback && control is TextBlock text)
            {
                var section = result.Sections[index];
                if (section.GuideLinks.Count > 0 || section.GuideListPrefix.Length > 0)
                { control = CreateParagraph(text, section, page); }
                if (ReferenceEquals(target, section)) { headingControl = text; }
            }
            DocumentPanel.Children.Add(control);
        }

        ScrollToHeading(page, headingControl);
    }

    private void ScrollToHeading(UserDocumentationPage page, Control? headingControl)
    {
        DocumentScrollViewer.Offset = default;
        if (headingControl is not null)
        {
            DocumentScrollViewer.UpdateLayout();
            if (!CanNavigate || !ReferenceEquals(page, currentPage)) { return; }
            headingControl.Focusable = true;
            headingControl.Focus();
            if (headingControl.TranslatePoint(default, DocumentPanel) is { } position)
            { DocumentScrollViewer.Offset = new Vector(0, position.Y); }
        }
    }

    private GuideParagraph CreateParagraph(TextBlock text, NativeTextSection section, UserDocumentationPage page)
    {
        var paragraph = new GuideParagraph(text, section.GuideListPrefix);
        var inlines = new InlineCollection();
        var offset = section.GuideListPrefix.Length;
        var omitted = offset;
        foreach (var link in section.GuideLinks)
        {
            inlines.Add(section.Text[offset..link.Start]);
            var label = section.Text[link.Start..link.LabelEnd];
            var start = link.Start - omitted;
            omitted += link.End - link.LabelEnd;
            offset = link.End;
            var destination = link.ResolvePage(page, pages);
            var id = link.SettingId;
            if (destination is null && id is null || string.IsNullOrWhiteSpace(label))
            {
                inlines.Add(label);
                continue;
            }
            var run = new Run(label) { TextDecorations = TextDecorations.Underline };
            var button = paragraph.AddLink(run, start, label.Length);
            AutomationProperties.SetName(button, id is null ? label : "Open setting: " + label);
            button.Click += (_, _) =>
            {
                if (!CanNavigate || !ReferenceEquals(page, currentPage) || !button.IsEffectivelyVisible
                    || !ReferenceEquals(TopLevel.GetTopLevel(button), owner)) { return; }
                if (destination is { } help) { RenderPage(help.Page, help.Heading); }
                else if (id is not null && SettingNavigation.IsCompleted)
                { SettingNavigation = OpenSettingAsync(button, page, label, id); }
            };
            inlines.Add(run);
        }
        inlines.Add(section.Text[offset..]);
        text.Text = null;
        text.Inlines = inlines;
        return paragraph;
    }

    private async Task OpenSettingAsync(HyperlinkButton button, UserDocumentationPage page, string label, string id)
    {
        using var source = new NativeViewLifetime(button, owner, () => viewModel.CanRevealPrivatePresentation);
        var presented = source.Capture();
        var navigating = false;
        bool Current() => !disposed && ReferenceEquals(page, currentPage) && owner.IsVisible
            && owner.WindowState != WindowState.Minimized && viewModel.CanRevealPrivatePresentation
            && (navigating || source.IsActive && presented());
        void BeginNavigation()
        {
            if (settings?.HasSetting(id) != true || !Current())
            { throw new InvalidOperationException("The Help setting or its source is no longer available."); }
            // Switching workbench activities detaches Help during the admitted synchronous presentation.
            navigating = true;
        }
        try
        {
            var action = new ResponseAction(ResponseActionKind.OpenSettings, label, id);
            var feedback = new SettingsFeedbackActions([action], Current);
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => viewModel.RunNativeSettingsFeedbackOperationAsync(
                () => feedback.ExecuteAsync(viewModel, action, Current, BeginNavigation)));
            if (!navigating && CanNavigate && ReferenceEquals(page, currentPage))
            { GuideStatus.Text = "Settings didn't open. Search for the setting in the unlocked app when no review is pending."; }
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException
            or ArgumentException or IOException or UnauthorizedAccessException)
        {
            viewModel.LogSettingsFeedbackFailure(exception);
            if (CanNavigate && ReferenceEquals(page, currentPage))
            { GuideStatus.Text = "This setting couldn't be opened. Search for it in Settings."; }
        }
    }

    private void OnViewModelPropertyChanged(
        object? sender,
        PropertyChangedEventArgs eventArgs)
    {
        if (string.Equals(
            eventArgs.PropertyName,
            nameof(MainViewModel.AssistantName),
            StringComparison.Ordinal))
        {
            UpdateTitle();
        }
    }

    private void UpdateTitle() => TitleChanged?.Invoke(this, EventArgs.Empty);

    private void OnClosed(object? sender, EventArgs eventArgs) => Dispose();

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        DocumentationFilter.TextChanged -= OnSearchChanged;
        DocumentationFilter.Text = string.Empty;
        pageLinks.Clear();
        DocumentPanel.Children.Clear();
        currentPage = null;
        currentSections = [];
        searchTerms = [];
        NavigationPanel.SelectionChanged -= OnPageSelected;
        NavigationPanel.RemoveHandler(KeyDownEvent, OnResultKeyDown);
        NavigationPanel.RemoveHandler(PointerPressedEvent, OnResultPressed);
        NavigationPanel.RemoveHandler(PointerReleasedEvent, OnResultReleased);
        pressedResult = null;
        NavigationPanel.ItemsSource = null;
        GuideStatus.Text = string.Empty;
        DataContext = null;
        viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        owner.Closed -= OnClosed;
    }
}
