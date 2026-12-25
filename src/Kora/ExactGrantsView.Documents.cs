using System.ComponentModel;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

using Kora.Application.Configuration;
using Kora.Application.Interaction;
using Kora.Core.Diagnostics;
using Kora.Core.Presentation;
using Kora.Core.Presentation.CodeHighlighting;

namespace Kora;

public sealed partial class ExactGrantsView
{
    // Tabs retain references, never private bodies. Reopening always resolves the original revision.
    private sealed record DocumentTab(PermissionGrantRow Row, string? Path, string Title);
    private readonly List<DocumentTab> tabs = [];
    private readonly Dictionary<TreeViewItem, ReviewDocument> files = [];
    private ExactGrantsViewModel? observed;
    private DocumentTab? active;
    private Func<bool>? canDisplay;
    private CancellationTokenSource? pending;
    internal McpServerConfigurationService? Configuration { get; set; }
    internal Task DocumentOperation { get; private set; } = Task.CompletedTask;
    internal Func<PermissionGrantRow, string?, string, bool>? PresentConversationDocument { get; set; }
    internal Action? ClearConversationDocuments { get; set; }
    internal bool IsConversationReaderVisible => DocumentPane.IsVisible;

    private void OnModelChanged(object? sender, EventArgs args)
    {
        DetachModel();
        CloseDocuments();
        observed = DataContext as ExactGrantsViewModel;
        if (observed is not null)
        {
            observed.PropertyChanged += OnPermissionChanged;
            observed.PermissionAccessChanged += OnPermissionAccessChanged;
        }
    }

    private void DetachModel()
    {
        if (observed is null) { return; }
        observed.PropertyChanged -= OnPermissionChanged;
        observed.PermissionAccessChanged -= OnPermissionAccessChanged;
        observed = null;
    }

    private void OnPermissionAccessChanged(object? sender, EventArgs args)
    {
        if (canDisplay?.Invoke() == false) { CloseDocuments(); }
    }

    private void OnPermissionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(ExactGrantsViewModel.PermissionRows))
        {
            OnPermissionAccessChanged(sender, args);
            RefreshRoutes();
        }
        if (args.PropertyName is nameof(ExactGrantsViewModel.PermissionSearch) or nameof(ExactGrantsViewModel.PermissionType)
            or nameof(ExactGrantsViewModel.Records))
        { ClearOtherSections(null, publish: false); }
    }

    private void OnComponentChanged(object? sender, EventArgs args)
    {
        if (sender is not Button button) { return; }
        var link = button.DataContext is PermissionGrantRow row ? PermissionComponent.For(row) : null;
        button.IsVisible = !disposed && link is not null;
        button.Content = link?.Action;
        AutomationProperties.SetName(button, link?.Action ?? string.Empty);
    }

    private void OnViewComponent(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: PermissionGrantRow row })
        { DocumentOperation = OpenDocumentAsync(row); }
    }

    private void OnFileSelected(object? sender, SelectionChangedEventArgs args)
    {
        if (active is { } tab && SourceTree.SelectedItem is TreeViewItem item
            && files.TryGetValue(item, out var document) && !string.Equals(tab.Path, document.Path, StringComparison.Ordinal))
        { DocumentOperation = OpenDocumentAsync(tab.Row, document.Path); }
    }

    internal async Task OpenDocumentAsync(PermissionGrantRow row, string? path = null)
    {
        if (disposed || !lifetime.IsPresented || HostActivity.HasScope || observed is not { } state
            || row.Grant is not ExactOperationPermissionGrant exact || PermissionComponent.For(row) is not { } component)
        { return; }
        var presentation = lifetime.Capture();
        var access = state.CapturePermissionAccess(row);
        bool Current() => ReferenceEquals(observed, state) && presentation() && access();
        if (!Current()) { CloseDocuments(); return; }
        RetireBody();
        using var request = new CancellationTokenSource();
        pending = request;
        var token = request.Token;
        bool Admitted() => !token.IsCancellationRequested && Current();
        canDisplay = Current;
        DocumentPane.IsVisible = true;
        BackToPermissions.IsVisible = PresentConversationDocument is null;
        SourceTabs.IsVisible = PresentConversationDocument is null;
        DocumentHeading.Text = "Checking the saved version…";
        ArrangeDocuments();
        try
        {
            var binding = exact.Inspection.Grant.ApprovedProposal.Binding;
            switch (component)
            {
                case PermissionComponent.Script:
                    var script = await state.ReadSavedScriptAsync(row, token);
                    if (!Admitted()) { return; }
                    if (script is null) { Unavailable("The exact script isn't available for this permission."); return; }
                    if (Activate(new(row, null, script.Model + " · " + script.Purpose)) && Admitted())
                    {
                        DocumentHeading.Text = $"Saved PowerShell script · {script.Model}\nPurpose: {script.Purpose}";
                        DocumentBody.Content = new ReadOnlySourceView(script.ScriptText, CodeLanguage.PowerShell, Current);
                    }
                    break;
                case PermissionComponent.Skill:
                    var package = PermissionComponent.MatchingSkill(binding);
                    if (package is null || !await state.IsCurrentComponentAsync(row, token))
                    { if (Admitted()) { Unavailable("The original skill version isn't available."); } return; }
                    if (!Admitted()) { return; }
                    var contents = ReviewContents.FromPackage(package.Manifest.Name, package);
                    path ??= package.Manifest.Files.Single(file => file.Kind is "instructions").Name.Replace('\\', '/');
                    var document = contents.Documents.Single(file => string.Equals(file.Path, path, StringComparison.Ordinal));
                    if (!Activate(new(row, path, package.Manifest.Name + " · " + document.Segments[^1])) || !Admitted()) { return; }
                    DocumentHeading.Text = package.Manifest.Name + " · " + document.Path;
                    ReviewContentsView.BuildTree(SourceTree, contents, files);
                    SourceTree.SelectedItem = files.Single(pair => ReferenceEquals(pair.Value, document)).Key;
                    SourceFiles.IsVisible = true;
                    DocumentBody.Content = new ReadOnlySourceView(document.Text,
                        CodeHighlightProfile.Resolve(snapshotFileName: document.Path), Current);
                    break;
                case PermissionComponent.Server:
                    var match = Configuration is not { } configuration || !await state.IsCurrentComponentAsync(row, token)
                        ? null : await configuration.InspectMatchingConfigurationAsync(binding, Admitted, token);
                    if (match is null || !await state.IsCurrentComponentAsync(row, token))
                    { if (Admitted()) { Unavailable("Kora couldn't match a single MCP server configuration to this permission."); } return; }
                    if (!Admitted() || !Activate(new(row, null, "MCP configuration")) || !Admitted()) { return; }
                    DocumentHeading.Text = "Matching MCP configuration";
                    DocumentBody.Content = new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            Note(match.Scope == Core.Customizations.CustomizationScope.Kora ? "Source: Kora" : "Source: user configuration"),
                            Note(match.LocalProcess ? "Connection type: local program" : "Connection type: web server"),
                            Note("The saved file version matches. Kora hasn't connected, checked tools or started a program."),
                        },
                    };
                    break;
                case PermissionComponent.Tool tool:
                    if (!await state.IsCurrentComponentAsync(row, token))
                    { if (Admitted()) { Unavailable("This permission has changed."); } return; }
                    if (!Admitted() || !Activate(new(row, null, "Built-in tool")) || !Admitted()) { return; }
                    DocumentHeading.Text = "Current built-in tool description";
                    DocumentBody.Content = Note(tool.Description);
                    break;
            }
        }
        catch (Exception error) when (error is OperationCanceledException or InvalidOperationException
            or IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (Admitted()) { Unavailable("Kora couldn't verify the source. Choose Refresh to check the saved permission."); }
        }
        finally
        {
            if (ReferenceEquals(pending, request))
            {
                pending = null;
                if (!Current()) { CloseDocuments(); }
            }
        }
    }

    private static TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private void Unavailable(string reason)
    {
        BackToPermissions.IsVisible = true;
        DocumentHeading.Text = reason;
        DocumentBody.Content = Note("You can still review or remove the permission without opening its source.");
    }

    private bool Activate(DocumentTab tab)
    {
        if (PresentConversationDocument is { } present)
        {
            if (!present(tab.Row, tab.Path, tab.Title))
            {
                if (canDisplay?.Invoke() == true) { Unavailable("Close a Details tab before opening another."); }
                return false;
            }
            active = tab;
            return true;
        }
        if (!tabs.Contains(tab))
        {
            if (tabs.Count == NativeDetailProfile.MaximumOpenViewers)
            { Unavailable("Close a document tab before opening another."); return false; }
            tabs.Add(tab);
        }
        active = tab;
        PresentTabs();
        return true;
    }

    private void PresentTabs()
    {
        SourceTabs.Children.Clear();
        foreach (var tab in tabs)
        {
            var open = new Button
            {
                Content = new TextBlock { Text = tab.Title, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis },
                FontWeight = active == tab ? FontWeight.Bold : FontWeight.Normal,
            };
            AutomationProperties.SetName(open, "View " + tab.Title);
            open.Click += (_, _) => DocumentOperation = OpenDocumentAsync(tab.Row, tab.Path);
            var close = new Button { Content = "×" };
            AutomationProperties.SetName(close, "Close " + tab.Title);
            close.Click += (_, _) =>
            {
                tabs.Remove(tab);
                if (tabs.Count == 0) { CloseDocuments(); }
                else if (active == tab) { DocumentOperation = OpenDocumentAsync(tabs[^1].Row, tabs[^1].Path); }
                else { PresentTabs(); }
            };
            SourceTabs.Children.Add(new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { open, close } });
            if (active == tab) { open.Focus(); }
        }
    }

    private void ArrangeDocuments()
    {
        var split = PresentConversationDocument is null && DocumentPane.IsVisible && Bounds.Width >= 1120;
        PermissionViewport.IsVisible = !DocumentPane.IsVisible || split;
        BackToPermissions.Content = split ? "Close reader" : "Back to permissions";
        Workbench.ColumnDefinitions[0].Width = split ? new GridLength(650) : GridLength.Star;
        Workbench.ColumnDefinitions[1].Width = split ? GridLength.Star : new GridLength(0);
        Grid.SetColumn(DocumentPane, split ? 1 : 0);
    }

    private void OnBackToPermissions(object? sender, RoutedEventArgs args)
    {
        if (PermissionViewport.IsVisible || PresentConversationDocument is not null) { CloseDocuments(); }
        else { ShowConversationInventory(); }
        if (observed?.IsConversation == true) { ManageSavedPermissions.Focus(); }
        else { PermissionSearch.Focus(); }
    }

    internal void ShowConversationInventory()
    {
        RetireBody();
        DocumentPane.IsVisible = false;
        ArrangeDocuments();
    }

    private void RetireBody()
    {
        pending?.Cancel();
        pending = null;
        active = null;
        files.Clear();
        SourceTree.Items.Clear();
        SourceFiles.IsVisible = false;
        if (DocumentBody.Content is ReadOnlySourceView source) { source.Retire(); }
        DocumentBody.Content = null;
        DocumentHeading.Text = string.Empty;
    }

    internal void CloseDocuments()
    {
        ShowConversationInventory();
        tabs.Clear();
        SourceTabs.Children.Clear();
        canDisplay = null;
        ClearConversationDocuments?.Invoke();
    }
}
