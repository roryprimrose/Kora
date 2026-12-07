using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Markup.Xaml;

using Kora.Application.Documentation;
using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;


namespace Kora;

public sealed partial class DocumentationView : UserControl, IDisposable
{
    private readonly MainViewModel viewModel;
    private readonly IUserDocumentationProvider documentation;
    private readonly StackPanel documentPanel;
    private readonly ScrollViewer documentScrollViewer;
    private UserDocumentationPage? currentPage;
    private readonly Window owner;
    private bool disposed;
    internal event EventHandler? TitleChanged;
    internal string DisplayTitle => $"{viewModel.AssistantName} Documentation";

    public DocumentationView() => throw new InvalidOperationException("Documentation requires an explicit host-owned view.");

    public DocumentationView(
        IUserDocumentationProvider documentation,
        MainViewModel viewModel,
        Window owner,
        DetailWindowController? details = null)
    {
        ArgumentNullException.ThrowIfNull(documentation);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(owner);
        this.documentation = documentation;
        this.viewModel = viewModel;
        this.owner = owner;
        AvaloniaXamlLoader.Load(this);
        DataContext = viewModel;
        documentPanel = this.FindControl<StackPanel>("DocumentPanel")
            ?? throw new InvalidOperationException("The documentation content panel is unavailable.");
        documentScrollViewer = this.FindControl<ScrollViewer>("DocumentScrollViewer")
            ?? throw new InvalidOperationException("The documentation scroll viewer is unavailable.");
        var navigationPanel = this.FindControl<StackPanel>("NavigationPanel")
            ?? throw new InvalidOperationException("The documentation navigation panel is unavailable.");
        details ??= (Avalonia.Application.Current as App)?.Details;
        var detailController = details;
        var openDetails = this.FindControl<Button>("OpenDetails")
            ?? throw new InvalidOperationException("The native detail button is unavailable.");
        openDetails.IsEnabled = detailController is not null;
        openDetails.Click += (_, _) =>
        {
            if (!disposed && IsEffectivelyVisible && owner.IsVisible && owner.WindowState != WindowState.Minimized
                && viewModel.CanRevealPrivatePresentation && currentPage is not null && detailController is not null)
            {
                HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
                {
                    var page = currentPage ?? throw new InvalidOperationException("The original documentation page is unavailable.");
                    var text = detailController.OpenEmbeddedPage(page, owner);
                    var status = this.FindControl<TextBlock>("DetailOpenStatus")
                        ?? throw new InvalidOperationException("The native details status is unavailable.");
                    var actions = this.FindControl<Controls.FeedbackActionsView>("DetailOpenFeedback")
                        ?? throw new InvalidOperationException("The native details feedback is unavailable.");
                    status.Text = text;
                    if (detailController.OpenFailureFeedback is { } feedback)
                    {
                        actions.SetStatusFeedback(status, text, feedback.Actions,
                            () => !disposed && ReferenceEquals(currentPage, page) && feedback.IsCurrent);
                    }
                    else { actions.Feedback = null; }
                }, HostActivityLayer.Desktop, HostOperation.Presentation);
            }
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
            navigationPanel.Children.Add(button);
        }

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        owner.Closed += OnClosed;
        UpdateTitle();
        RenderPage(documentation.GetStartPage());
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
        currentPage = page;
        this.FindControl<TextBlock>("DetailOpenStatus")!.Text = string.Empty;
        documentPanel.Children.Clear();
        foreach (var control in MarkdownDocumentRenderer.Render(page.Markdown, documentation.GetImages()))
        {
            documentPanel.Children.Add(control);
        }

        documentScrollViewer.Offset = default;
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
        currentPage = null;
        documentPanel.Children.Clear();
        this.FindControl<StackPanel>("NavigationPanel")!.Children.Clear();
        this.FindControl<TextBlock>("DetailOpenStatus")!.Text = string.Empty;
        DataContext = null;
        viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        owner.Closed -= OnClosed;
    }
}
