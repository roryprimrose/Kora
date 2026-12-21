using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Interactivity;

using Kora.Application.Documentation;
using Kora.Application.ViewModels;

using Markdig;

namespace Kora;

public sealed partial class DocumentationView : UserControl, IDisposable
{
    private readonly MainViewModel viewModel;
    private readonly IUserDocumentationProvider documentation;
    private readonly List<(Button Link, string SearchText)> pageLinks = [];
    private readonly Window owner;
    private bool disposed;
    internal event EventHandler? TitleChanged;
    internal string DisplayTitle => $"{viewModel.AssistantName} Documentation";

    public DocumentationView() => throw new InvalidOperationException("Documentation requires an explicit host-owned view.");

    public DocumentationView(
        IUserDocumentationProvider documentation,
        MainViewModel viewModel,
        Window owner)
    {
        ArgumentNullException.ThrowIfNull(documentation);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(owner);
        this.documentation = documentation;
        this.viewModel = viewModel;
        this.owner = owner;
        InitializeComponent();
        DataContext = viewModel;
        GuideLayout.SizeChanged += (_, args) =>
        {
            var narrow = args.NewSize.Width < 540;
            GuideLayout.ColumnDefinitions[0].Width = narrow ? GridLength.Star : new(270);
            GuideLayout.ColumnDefinitions[1].Width = narrow ? new(0) : GridLength.Star;
            GuideLayout.RowDefinitions[1].Height = narrow ? new(2, GridUnitType.Star) : new(0);
            Grid.SetColumn(DocumentScrollViewer, narrow ? 0 : 1);
            Grid.SetRow(DocumentScrollViewer, narrow ? 1 : 0);
        };

        foreach (var page in documentation.GetPages())
        {
            var button = new Button
            {
                Content = page.Title,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            };
            button.Click += (_, _) => OpenPage(page);
            NavigationPanel.Children.Add(button);
            pageLinks.Add((button, page.Title + " " + Markdown.ToPlainText(page.Markdown)));
        }

        DocumentationFilter.TextChanged += OnSearchChanged;
        ClearDocumentationSearch.Click += OnClearSearch;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        owner.Closed += OnClosed;
        UpdateTitle();
        RenderPage(documentation.GetStartPage());
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs args)
    {
        var query = DocumentationFilter.Text ?? string.Empty;
        ClearDocumentationSearch.IsEnabled = query.Length != 0;
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var anyMatches = false;
        foreach (var (link, text) in pageLinks)
        {
            link.IsVisible = terms.All(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));
            anyMatches |= link.IsVisible;
        }
        NoMatchingPages.IsVisible = !anyMatches;
        NavigationScrollViewer.Offset = default;
    }

    private void OnClearSearch(object? sender, RoutedEventArgs args)
    {
        DocumentationFilter.Text = string.Empty;
        DocumentationFilter.Focus();
    }

    private void OpenPage(UserDocumentationPage page)
    {
        if (disposed || !IsEffectivelyVisible || !owner.IsVisible || owner.WindowState == WindowState.Minimized
            || !viewModel.CanRevealPrivatePresentation)
        {
            viewModel.ReportHostInteractionFailure("That help page can't be shown right now. Make sure the help window is open, then try again.");
            return;
        }
        RenderPage(page);
    }

    private void RenderPage(UserDocumentationPage page)
    {
        DocumentPanel.Children.Clear();
        foreach (var control in MarkdownDocumentRenderer.Render(page.Markdown, documentation.GetImages()))
        {
            DocumentPanel.Children.Add(control);
        }

        DocumentScrollViewer.Offset = default;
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
        ClearDocumentationSearch.Click -= OnClearSearch;
        DocumentationFilter.Text = string.Empty;
        pageLinks.Clear();
        DocumentPanel.Children.Clear();
        NavigationPanel.Children.Clear();
        DataContext = null;
        viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        owner.Closed -= OnClosed;
    }
}
