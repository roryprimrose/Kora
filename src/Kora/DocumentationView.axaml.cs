using System.ComponentModel;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

using Kora.Application.Documentation;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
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
    private readonly ListBox navigation;
    private readonly TextBlock status;
    private readonly SettingsWindowController? settings;
    private UserDocumentationPage? currentPage;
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
        DetailWindowController? details = null, SettingsWindowController? settings = null)
    {
        ArgumentNullException.ThrowIfNull(documentation);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(owner);
        this.documentation = documentation;
        this.viewModel = viewModel;
        this.owner = owner;
        this.settings = settings;
        AvaloniaXamlLoader.Load(this);
        DataContext = viewModel;
        documentPanel = this.FindControl<StackPanel>("DocumentPanel")
            ?? throw new InvalidOperationException("The documentation content panel is unavailable.");
        documentScrollViewer = this.FindControl<ScrollViewer>("DocumentScrollViewer")
            ?? throw new InvalidOperationException("The documentation scroll viewer is unavailable.");
        navigation = this.FindControl<ListBox>("NavigationPanel")
            ?? throw new InvalidOperationException("The documentation navigation panel is unavailable.");
        status = this.FindControl<TextBlock>("DetailOpenStatus")
            ?? throw new InvalidOperationException("The native details status is unavailable.");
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

        navigation.ItemsSource = documentation.GetPages();
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        owner.Closed += OnClosed;
        UpdateTitle();
        RenderPage(documentation.GetStartPage());
        navigation.SelectionChanged += OnPageSelected;
    }

    private bool CanNavigate => !disposed && IsEffectivelyVisible && ReferenceEquals(TopLevel.GetTopLevel(this), owner)
        && owner.IsVisible && owner.WindowState != WindowState.Minimized && viewModel.CanRevealPrivatePresentation;

    private void OnPageSelected(object? sender, SelectionChangedEventArgs args)
    {
        if (navigation.SelectedItem is not UserDocumentationPage page || ReferenceEquals(page, currentPage)) { return; }
        if (!CanNavigate)
        {
            navigation.SelectedItem = currentPage;
            viewModel.ReportHostInteractionFailure("That help page can't be shown right now. Make sure the help window is open, then try again.");
            return;
        }
        RenderPage(page);
    }

    private void RenderPage(UserDocumentationPage page, string? heading = null)
    {
        var result = MarkdownDocumentRenderer.Renderer.Render(page.Markdown, images: documentation.GetImages(), guide: true);
        var target = heading is null ? null : result.Sections.SingleOrDefault(
            section => string.Equals(section.HeadingId, heading, StringComparison.Ordinal));
        if (heading is not null && target is null)
        {
            status.Text = "This section isn't in the guide. Choose a page from the Help list.";
            return;
        }
        currentPage = page;
        navigation.SelectedItem = page;
        status.Text = string.Empty;
        documentPanel.Children.Clear();
        var controls = MarkdownDocumentRenderer.CreateControls(result);
        Control? headingControl = null;
        for (var index = 0; index < controls.Count; index++)
        {
            var control = controls[index];
            if (!result.IsFallback && control is TextBlock text)
            {
                var section = result.Sections[index];
                if (section.GuideLinks.Count > 0) { AddLinks(text, section, page); }
                if (ReferenceEquals(target, section)) { headingControl = text; }
            }
            documentPanel.Children.Add(control);
        }

        documentScrollViewer.Offset = default;
        if (headingControl is not null)
        {
            documentScrollViewer.UpdateLayout();
            if (!CanNavigate || !ReferenceEquals(page, currentPage)) { return; }
            headingControl.Focusable = true;
            headingControl.Focus();
            if (headingControl.TranslatePoint(default, documentPanel) is { } position)
            { documentScrollViewer.Offset = new Vector(0, position.Y); }
        }
    }

    private void AddLinks(TextBlock text, NativeTextSection section, UserDocumentationPage page)
    {
        var inlines = new InlineCollection();
        var offset = 0;
        foreach (var link in section.GuideLinks)
        {
            inlines.Add(section.Text[offset..link.Start]);
            var label = section.Text[link.Start..link.LabelEnd];
            offset = link.End;
            var destination = link.ResolvePage(page, documentation.GetPages());
            var id = link.SettingId;
            if (destination is null && id is null || string.IsNullOrWhiteSpace(label))
            {
                inlines.Add(label);
                continue;
            }
            var button = new HyperlinkButton
            {
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, TextDecorations = TextDecorations.Underline },
                FontSize = text.FontSize,
                Padding = new(0),
                BorderThickness = new(0),
                MinHeight = 0,
                MinWidth = 0,
            };
            AutomationProperties.SetName(button, id is null ? label : "Open setting: " + label);
            button.Click += (_, _) =>
            {
                if (!CanNavigate || !ReferenceEquals(page, currentPage) || !button.IsEffectivelyVisible
                    || !ReferenceEquals(TopLevel.GetTopLevel(button), owner)) { return; }
                if (destination is { } help) { RenderPage(help.Page, help.Heading); }
                else if (id is not null && SettingNavigation.IsCompleted)
                { SettingNavigation = OpenSettingAsync(button, page, label, id); }
            };
            inlines.Add(button);
        }
        inlines.Add(section.Text[offset..]);
        text.Text = null;
        text.Inlines = inlines;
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
            { status.Text = "Settings didn't open. Search for the setting in the unlocked app when no review is pending."; }
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException
            or ArgumentException or IOException or UnauthorizedAccessException)
        {
            viewModel.LogSettingsFeedbackFailure(exception);
            if (CanNavigate && ReferenceEquals(page, currentPage))
            { status.Text = "This setting couldn't be opened. Search for it in Settings."; }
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
        currentPage = null;
        documentPanel.Children.Clear();
        navigation.SelectionChanged -= OnPageSelected;
        navigation.ItemsSource = null;
        status.Text = string.Empty;
        DataContext = null;
        viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        owner.Closed -= OnClosed;
    }
}
