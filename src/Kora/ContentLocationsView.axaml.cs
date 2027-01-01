using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

using Kora.Core.Configuration;

namespace Kora;

internal sealed partial class ContentLocationsView : UserControl
{
    private bool fixedPath;
    private bool focusIssues;
    internal bool LoadedList { get; private set; }
    private bool working;
    private Action request = null!;
    private Action close = null!;
    private ArtifactLocation[] locations = [];
    private TextBox? input;
    private StackPanel? edit;
    private readonly List<Button> rowActions = [];
    private Button? cancelEdit;
    private IPointer? backdropPointer;
    private (Button Trigger, StackPanel Panel, string Path)? folderChange;
    private bool IsFile => Kind == ArtifactSourceKind.McpServerConfiguration;
    private string Noun => IsFile ? "file" : "folder";
    internal ArtifactSourceKind Kind { get; private set; }
    internal ArtifactLocationChange? Change { get; private set; }
    internal string? Original { get; private set; }
    internal string? Proposed => input?.Text;

    public ContentLocationsView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnEditorKey, RoutingStrategies.Tunnel);
        Backdrop.PointerPressed += OnBackdropPressed;
        Backdrop.PointerReleased += OnBackdropReleased;
        Backdrop.PointerCaptureLost += (_, args) =>
        {
            if (ReferenceEquals(args.Pointer, backdropPointer)) { backdropPointer = null; }
        };
        CloseLocations.Click += (_, _) => RequestClose();
        CloseEditor.Click += (_, _) => RequestClose();
        RefreshLocations.Click += (_, _) => request();
        AddLocation.Click += (_, _) => BeginEdit(AddLocation, Rows, ArtifactLocationChange.Add, null);
        RestoreDefaults.Click += (_, _) =>
        {
            Change = ArtifactLocationChange.RestoreDefaults;
            request();
        };
    }

    internal void Configure(ArtifactSourceKind kind, bool readOnly, bool issues, Action requested, Action closed)
    {
        Kind = kind;
        fixedPath = readOnly;
        focusIssues = issues;
        request = requested;
        close = closed;
        var label = IsFile ? "MCP configuration files" : kind.ToString().ToLowerInvariant() + " folders";
        Heading.Text = (readOnly ? "Kora " : "User ") + label;
        AutomationProperties.SetName(this, Heading.Text);
        Explanation.Text = readOnly
            ? $"Kora manages this {Noun}. You can’t change its location here."
            : IsFile ? "Manage additional JSON files only. Removing a file here doesn’t delete it."
            : "Removing a folder doesn’t delete its files.";
        AddLocation.Content = "Add " + Noun;
        AddLocation.IsVisible = !readOnly;
        RestoreDefaults.IsVisible = !readOnly && !IsFile;
        SetWorking(false);
    }

    private void OnBackdropPressed(object? sender, PointerPressedEventArgs args)
    {
        if (backdropPointer is not null || !args.GetCurrentPoint(Backdrop).Properties.IsLeftButtonPressed || !IsBackdropPoint(args)) { return; }
        backdropPointer = args.Pointer;
        args.Pointer.Capture(Backdrop);
        args.Handled = true;
    }

    private void OnBackdropReleased(object? sender, PointerReleasedEventArgs args)
    {
        if (!ReferenceEquals(args.Pointer, backdropPointer) || args.InitialPressMouseButton != MouseButton.Left) { return; }
        args.Handled = true;
        backdropPointer = null;
        args.Pointer.Capture(null);
        if (IsBackdropPoint(args)) { RequestClose(); }
    }

    private bool IsBackdropPoint(PointerEventArgs args) =>
        new Rect(Backdrop.Bounds.Size).Contains(args.GetPosition(Backdrop))
        && !new Rect(Card.Bounds.Size).Contains(args.GetPosition(Card));

    private void OnEditorKey(object? sender, KeyEventArgs args)
    {
        if (args.Key == Key.Escape)
        {
            args.Handled = true;
            RequestClose();
        }
        else if (args.Key == Key.S && args.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        { args.Handled = true; }
    }

    internal void RequestClose()
    {
        if (working) { return; }
        if (edit is not null)
        {
            Message($"Finish this {Noun} change or choose Cancel to discard it before closing.");
            FocusEditor();
            return;
        }
        close();
    }

    internal void FocusEditor()
    {
        if (input?.Focus() != true && cancelEdit?.Focus() != true) { CloseLocations.Focus(); }
    }

    internal void SetWorking(bool value)
    {
        working = value;
        if (value)
        {
            Focus();
            Message(PickingFolder ? "Opening the folder picker…" : Browsing ? "Reading folders…"
                : Change is null ? $"Checking the {Noun} list…" : $"Saving the {Noun} list…");
        }
        Rows.IsEnabled = CloseLocations.IsEnabled = CloseEditor.IsEnabled = !value;
        Actions.IsEnabled = !value && edit is null;
        AddLocation.IsEnabled = RestoreDefaults.IsEnabled = LoadedList;
    }

    private void Message(string? text)
    {
        Feedback.Text = text;
        Feedback.IsVisible = !string.IsNullOrEmpty(text);
    }

    internal void Fail(string text, bool invalid = false)
    {
        var trigger = folderChange?.Trigger;
        folderChange = null;
        if (edit is null) { Change = null; }
        SetWorking(false);
        Message(text);
        input?.Classes.Set("invalid", invalid);
        if (trigger?.Focus() != true) { FocusEditor(); }
    }

    internal void Present(IReadOnlyList<ArtifactLocation> rows)
    {
        var rechecked = LoadedList;
        LoadedList = true;
        var saved = Change is not null;
        EndEdit();
        locations = rows.Where(row => row.IsFixed == fixedPath).ToArray();
        Rows.Children.Clear();
        rowActions.Clear();
        Control? firstIssue = null;
        foreach (var location in locations)
        {
            var row = Row(location);
            Rows.Children.Add(row);
            if (location.Problem is not null) { firstIssue ??= row; }
        }
        if (locations.Length == 0)
        {
            Rows.Children.Add(Label(fixedPath
                ? $"Kora couldn’t find its fixed {Noun}. Check access in Windows, then choose Refresh."
                : IsFile ? "No additional files. Choose Add file to include one."
                : "No folders. Choose Add folder or Restore default folders."));
        }
        Message(saved ? "Changes saved." : rechecked && firstIssue is null && locations.Length != 0
            ? "No problems found." : null);
        if (focusIssues && firstIssue is not null)
        {
            firstIssue.Focus();
            firstIssue.BringIntoView();
        }
        else { CloseLocations.Focus(); }
        focusIssues = false;
    }

    private Border Row(ArtifactLocation location)
    {
        var content = new StackPanel { Spacing = 6 };
        var line = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        var path = Label(location.Path);
        path.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(path, location.Path);
        line.Children.Add(path);
        content.Children.Add(line);
        if (location.IsDefault && !fixedPath)
        { content.Children.Add(new TextBlock { Text = "Default", [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("KoraMutedForegroundBrush") }); }
        if (location.Problem is { } problem)
        {
            content.Children.Add(new TextBlock
            {
                Text = problem, TextWrapping = TextWrapping.Wrap,
                [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("KoraWarningBrush"),
            });
        }
        if (!fixedPath)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            Grid.SetColumn(buttons, 1);
            line.Children.Add(buttons);
            void AddAction(string name, ArtifactLocationChange change)
            {
                var button = new Button { Content = name };
                AutomationProperties.SetName(button, name + " " + location.Path);
                button.Click += (_, _) =>
                {
                    if (change != ArtifactLocationChange.Replace || IsFile) { BeginEdit(button, content, change, location.Path); }
                    else if (!working && edit is null && !PickingFolder)
                    {
                        folderChange = (button, content, location.Path);
                        request();
                    }
                };
                rowActions.Add(button);
                buttons.Children.Add(button);
            }
            AddAction("Change", ArtifactLocationChange.Replace);
            AddAction("Remove", ArtifactLocationChange.Remove);
        }
        var row = new Border { Classes = { "location" }, Child = content, Focusable = location.Problem is not null, IsTabStop = false };
        AutomationProperties.SetName(row, location.Path + " " + location.Problem);
        return row;
    }

    private static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private static Button ActionButton(string caption, Action action)
    {
        var button = new Button { Content = caption };
        button.Click += (_, _) => action();
        return button;
    }

    private void BeginEdit(Button trigger, StackPanel panel, ArtifactLocationChange change, string? path, string? proposed = null)
    {
        if (working || edit is not null) { return; }
        Message(null);
        Change = change;
        Original = path;
        Actions.IsEnabled = false;
        foreach (var button in rowActions) { button.IsEnabled = false; }
        edit = new StackPanel { Spacing = 8 };
        panel.Children.Add(edit);
        var remove = change == ArtifactLocationChange.Remove;
        if (remove)
        {
            edit.Children.Add(Label($"Stop looking in this {Noun}? Its contents will no longer appear here. Nothing is deleted."));
        }
        else
        {
            input = new TextBox { Text = proposed ?? path, PlaceholderText = IsFile ? @"C:\folder\mcp.json" : @"C:\folder", TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetName(input, IsFile ? "Configuration file path" : "Folder path");
            input.TextChanged += (_, _) => input?.Classes.Remove("invalid");
            edit.Children.Add(input);
        }
        var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 4 };
        cancelEdit = ActionButton("Cancel", () =>
        {
            EndEdit();
            Message(null);
            trigger.Focus();
        });
        if (!remove) { buttons.Children.Add(ActionButton("Browse", BeginBrowse)); }
        buttons.Children.Add(ActionButton(remove ? "Confirm removal" : "Apply", request));
        buttons.Children.Add(cancelEdit);
        edit.Children.Add(buttons);
        if (input is null) { cancelEdit.Focus(); }
        else { input.Focus(); input.SelectAll(); }
        edit.BringIntoView();
    }

    private void EndEdit()
    {
        if (edit?.Parent is StackPanel panel) { panel.Children.Remove(edit); }
        foreach (var button in rowActions) { button.IsEnabled = true; }
        edit = null;
        browser = null;
        input = null;
        cancelEdit = null;
        Change = null;
        Original = null;
        SetWorking(false);
    }
}
