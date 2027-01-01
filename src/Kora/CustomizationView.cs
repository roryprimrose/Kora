using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

using Kora.Application.ViewModels;
using Kora.Application.Definitions;
using Kora.Controls;
using Kora.Core.Configuration;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class CustomizationView : UserControl, IDisposable
{
    private readonly Window owner;
    private readonly MainViewModel feedbackMain;
    private readonly NativeViewLifetime nativeLifetime;
    private bool disposed;
    internal Window Owner => owner;
    internal bool IsNativePresented => nativeLifetime.IsPresented;
    internal bool IsActive => nativeLifetime.IsActive;
    internal event EventHandler? Activated;
    internal event EventHandler? ActivationLost;
    internal Func<bool> CapturePresentation() => nativeLifetime.Capture();
    internal event EventHandler? Closed;
    internal event EventHandler<WindowClosingEventArgs>? Closing;
    private static readonly (CustomizationKind Kind, string Label)[] kindOptions =
    [
        (CustomizationKind.Instruction, "Instructions"),
        (CustomizationKind.Skill, "Skills"),
        (CustomizationKind.Agent, "Agents"),
        (CustomizationKind.McpServer, "MCP Servers"),
        (CustomizationKind.Prompt, "Prompts"),
    ];
    private const string KnowledgeSourcesLabel = "Knowledge sources";
    internal readonly ListBox Kinds = new()
    {
        ItemsSource = kindOptions.Select(option => option.Label).Append(KnowledgeSourcesLabel).ToArray(),
        SelectedIndex = 0,
        Background = Brushes.Transparent,
    };
    // Knowledge sources is the last type; its own manager replaces the list and editor columns while selected.
    private readonly ContentControl knowledgeSources = new() { IsVisible = false };
    private CustomizationKind lastKind = kindOptions[0].Kind;
    internal bool IsKnowledgeSourcesSelected => Kinds.SelectedIndex == kindOptions.Length;
    internal readonly ScrollViewer SourceList = new() { AllowAutoHide = false };
    // One search box, like Settings, filters every customization type and the knowledge source list.
    internal readonly TextBox Search = new()
    {
        PlaceholderText = "Search customizations",
        MaxWidth = 300,
        MinWidth = 0,
        MinHeight = 26,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
    };
    internal readonly Button ClearFilter = new();
    internal readonly NamedTextBlock FilterSummary = new()
    {
        Text = "The list hasn't loaded yet. Choose Refresh to check your customizations.",
        TextWrapping = TextWrapping.Wrap,
    };
    private readonly StackPanel listStatus = new() { Spacing = 4 };
    internal readonly TextBox NewName = new() { PlaceholderText = "new-item-id", MinWidth = 150 };
    // The name box for a new item: opened by a category's + button, Save as copy or Create Kora adaptation.
    private readonly StackPanel namePrompt = new() { Spacing = 6, IsVisible = false };
    private readonly TextBlock namePromptCaption = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button namePromptConfirm = new() { Content = "Create", Margin = new(2) };
    private readonly TextBlock instructionLocation = new() { IsVisible = false, TextWrapping = TextWrapping.Wrap };
    internal readonly ComboBox InstructionFolders = new() { IsVisible = false, HorizontalAlignment = HorizontalAlignment.Stretch };
    internal InstructionDestination? InstructionFolder => InstructionFolders.SelectedItem as InstructionDestination;
    internal event Action? InstructionFoldersRequested;
    private string namePromptAction = "Create";
    private CustomizationScope newScope = CustomizationScope.Kora;
    private readonly Dictionary<string, (Border Badge, TextBlock Count)> kindMatches = new(StringComparer.Ordinal);
    internal readonly ListBox Files = new() { Background = Brushes.Transparent };
    internal readonly TextBox FileName = new() { PlaceholderText = @"references\notes.md", MinWidth = 180 };
    internal readonly TextBox Editor = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        FontFamily = new("Consolas"),
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };
    // One line that grows as you type, up to a few lines.
    internal readonly TextBox Request = new() { PlaceholderText = $"Describe or discuss a change with {AssistantNameDisplay.Current.Name}...", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 32, MaxHeight = 120 };
    internal readonly TextBox CopilotTarget = new() { PlaceholderText = "Exact existing Active conversation name for selected hosted request", IsVisible = false };
    private long copilotInputRevision;
    internal long CopilotInputRevision => Volatile.Read(ref copilotInputRevision);
    internal readonly TextBox RequiredPromptInputs = new()
    {
        PlaceholderText = "Required literal names, e.g. topic,audience; empty means none",
        IsVisible = false,
    };
    internal readonly NamedTextBlock Status = new() { TextWrapping = TextWrapping.Wrap };
    internal readonly TextBlock Details = new() { TextWrapping = TextWrapping.Wrap };
    internal readonly TextBlock VoiceContext = new() { TextWrapping = TextWrapping.Wrap };
    internal readonly Button PushToTalkButton = new() { Content = "Hold to speak", Name = "EditorPushToTalkButton" };
    internal event Action? PresentationLost;
    private readonly PushToTalkButtonBinding pushToTalk;
    private readonly StackPanel editorVoice = new() { Spacing = 8 };
    private readonly StackPanel catalogue = new() { Classes = { "component-list" }, Spacing = 8, Margin = new(0, 0, 12, 0) };
    private readonly WrapPanel sourceActions = new();
    private readonly WrapPanel components = new();
    private readonly WrapPanel authoring = new();
    private readonly Dictionary<string, Button> actions = new(StringComparer.Ordinal);
    private Window? review;
    private bool openingReview;
    private Action<string>? completeReview;
    internal CustomizationSource? SelectedSource { get; private set; }
    internal CustomizationKind Kind
    {
        get => Kinds.SelectedIndex >= 0 && Kinds.SelectedIndex < kindOptions.Length ? kindOptions[Kinds.SelectedIndex].Kind : lastKind;
        set => Kinds.SelectedIndex = Array.FindIndex(kindOptions, option => option.Kind == value);
    }
    /// <summary>Where a new item is created: the category whose + button opened the name box.</summary>
    internal CustomizationScope Scope => newScope;
    internal bool IsNamePromptVisible => namePrompt.IsVisible;
    internal string NamePromptCaption => namePromptCaption.Text ?? string.Empty;

    internal CustomizationView(Action<string> run, MainViewModel main, Window owner)
    {
        this.owner = owner;
        feedbackMain = main;
        Request.PropertyChanged += (_, change) =>
        { if (change.Property == TextBox.TextProperty) { Interlocked.Increment(ref copilotInputRevision); } };
        CopilotTarget.PropertyChanged += (_, change) =>
        { if (change.Property == TextBox.TextProperty) { Interlocked.Increment(ref copilotInputRevision); } };
        nativeLifetime = new(this, owner, () => main.CanRevealPrivatePresentation);
        nativeLifetime.PresentationChanged += OnNativePresentationChanged;
        nativeLifetime.ActivationChanged += OnNativeActivationChanged;
        owner.Closing += OnOwnerClosing;
        owner.Closed += OnOwnerClosed;
        Styles.Add(new StyleInclude(new Uri("avares://Kora/")) { Source = new Uri("avares://Kora/Controls/ContentGroupStyles.axaml") });
        // The type list matches the Settings section list: muted text, with the selected type in the normal colour.
        Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(ForegroundProperty, new DynamicResourceExtension("KoraMutedForegroundBrush")),
                new Setter(MinHeightProperty, 32d),
                new Setter(PaddingProperty, new Thickness(12, 6)),
            },
        });
        Styles.Add(new Style(selector => selector.OfType<ListBoxItem>().Class(":selected"))
        {
            Setters = { new Setter(ForegroundProperty, new DynamicResourceExtension("KoraForegroundBrush")) },
        });
        var root = new Grid { ColumnDefinitions = new("210,380,*"), RowDefinitions = new("Auto,*"), Margin = new(16), ColumnSpacing = 16, RowSpacing = 12 };
        // The heading and search share one row across every column, as in Settings.
        var top = new Grid { ColumnSpacing = 16 };
        top.ColumnDefinitions.Add(new(1, GridUnitType.Star));
        top.ColumnDefinitions.Add(new(1, GridUnitType.Star) { MaxWidth = Search.MaxWidth });
        top.Children.Add(new TextBlock
        {
            Classes = { "standalone-heading" },
            Text = "Customizations",
            [!TextBlock.FontSizeProperty] = DesktopTypography.Size(22),
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });
        Grid.SetColumn(Search, 1);
        top.Children.Add(Search);
        Grid.SetColumnSpan(top, 3);
        root.Children.Add(top);
        Kinds.ItemTemplate = new FuncDataTemplate<string>((label, _) => KindItem(label));
        Grid.SetRow(Kinds, 1);
        root.Children.Add(Kinds);
        Kinds.SelectionChanged += (_, _) =>
        {
            UpdateBrowseWidth();
            knowledgeSources.IsVisible = IsKnowledgeSourcesSelected;
            HideNamePrompt();
            if (IsKnowledgeSourcesSelected) { run(KnowledgeSourcesLabel); return; }
            // Leaving the tab detaches the knowledge source manager, which closes it.
            knowledgeSources.Content = null;
            lastKind = Kind;
            locationRows = [];
            LocationKindChanged?.Invoke();
            SharedSkills.IsVisible = Kind == CustomizationKind.Skill;
            run("Filter");
        };
        var browseTop = new StackPanel { Spacing = 8 };
        SearchClear.Attach(Search, "Clear search", button: ClearFilter);
        // Loading and load-failure messages, with Refresh to try again; hidden while the list shows normally.
        listStatus.Children.Add(FilterSummary);
        var refresh = new WrapPanel();
        AddButton(refresh, "Refresh", "Refresh", run);
        listStatus.Children.Add(refresh);
        FilterSummary.PropertyChanged += (_, change) =>
        { if (change.Property == TextBlock.TextProperty) { listStatus.IsVisible = !string.IsNullOrEmpty(FilterSummary.Text); } };
        browseTop.Children.Add(listStatus);
        AddNamePrompt(browseTop, run);
        AddSharedSkills(browseTop, run);
        DockPanel.SetDock(browseTop, Dock.Top); browse.Children.Add(browseTop);
        var catalogues = new StackPanel { Spacing = 8 };
        catalogues.Children.Add(catalogue);
        BindCapabilityMetadata(run, browseTop, catalogues);
        // A fixed scrollbar column keeps it from covering the rows' on/off switches.
        SourceList.Content = catalogues;
        browse.Children.Add(SourceList);
        Grid.SetColumn(browse, 1); Grid.SetRow(browse, 1); root.Children.Add(browse);

        var header = new StackPanel { Spacing = 8 };
        // The gesture binding owns button visibility across focus and listening changes.
        editorVoice.Children.Add(VoiceContext);
        editorVoice.Children.Add(PushToTalkButton);
        pushToTalk = new(owner, PushToTalkButton, main);
        pushToTalk.SetAvailable(false);
        AutomationProperties.SetName(PushToTalkButton, "Speak to the selected artifact; hold while speaking");
        ToolTip.SetTip(PushToTalkButton, "Hold to speak to this artifact. Release to review local interpretation; nothing is saved or enabled.");
        AddSaveButtons(primaryActions, run);
        foreach (var action in new[] { "Review original registration", "Withdraw original registration", "Compare external",
            "Reload", "Review recovery",
            "Run selected with Copilot", "Stop selected Copilot request", "Run selected with Claude", "Stop selected Claude request" })
        { AddButton(sourceActions, action, action, run); }
        var adapt = new Button { Content = "Create Kora adaptation", Margin = new(2) };
        actions.Add("Create Kora adaptation", adapt);
        adapt.Click += (_, _) => ShowNamePrompt("Name the Kora adaptation", "Create adaptation", "Create Kora adaptation",
            shownSource?.Name.ToLowerInvariant() ?? string.Empty);
        primaryActions.Children.Add(adapt);
        AddItemMenu(sourceActions, run);
        AddItemPanels(header, run);
        components.Children.Add(FileName);
        foreach (var action in new[] { "Add file", "Rename file", "Remove file" }) { AddButton(components, action, action, run); }
        CreateBufferFind();
        AddGoToLine();
        header.Children.Add(bodyDictationHost);
        BindSourceSize();
        askHost.Children.Add(CopilotTarget);
        askHost.Children.Add(RequiredPromptInputs);
        askHost.Children.Add(Request);
        AddButton(authoring, $"Ask {AssistantNameDisplay.Current.Name} (review local disclosure)", "Refine", run);
        AddButton(authoring, "Cancel prompt authoring", "Cancel prompt authoring", run);
        askHost.Children.Add(authoring);
        askHost.Children.Add(editorVoice);
        detail.Children.Add(ComposeDocumentPanel(sourceActions, header, components));
        Grid.SetColumn(detail, 2); Grid.SetRow(detail, 1); root.Children.Add(detail);
        rootGrid = root;
        Grid.SetColumn(knowledgeSources, 1); Grid.SetColumnSpan(knowledgeSources, 2); Grid.SetRow(knowledgeSources, 1);
        root.Children.Add(knowledgeSources);
        surface.Children.Add(root);
        Content = surface;
        Search.PropertyChanged += (_, change) =>
        {
            if (change.Property != TextBox.TextProperty) { return; }
            if (knowledgeSources.Content is KnowledgeSources.KnowledgeSourcesView sourcesView) { sourcesView.SetFilter(Search.Text); }
            run("Filter");
        };
        AutomationProperties.SetName(Kinds, "Customization type");
        AutomationProperties.SetName(Search, "Search customizations");
        AutomationProperties.SetHelpText(Search, "Search every customization type by name, location, category or turned-off state.");
        AutomationProperties.SetName(FilterSummary, "Customization list");
        AutomationProperties.SetLiveSetting(FilterSummary, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(Files, "Selected artifact components");
        AutomationProperties.SetName(Editor, "Selected artifact source; untrusted definition content");
        AutomationProperties.SetName(Request, "Definition authoring request");
        AutomationProperties.SetName(CopilotTarget, "Exact Active conversation name for selected hosted request");
        AutomationProperties.SetName(RequiredPromptInputs, "Host-declared required prompt literals, comma-separated in first-use order, at most eight; no defaults or expressions");
        AutomationProperties.SetName(NewName, "New item ID");
        AutomationProperties.SetName(Status, "Customization operation status and recovery");
        BindMcpFields(run);
        AutomationProperties.SetLiveSetting(Status, AutomationLiveSetting.Polite);
        WatchBrowseWidth();
        SetSource(null, false);
    }

    internal void ShowKnowledgeSources(Control view)
    {
        Kinds.SelectedIndex = kindOptions.Length;
        knowledgeSources.Content = view;
        if (view is KnowledgeSources.KnowledgeSourcesView sourcesView) { sourcesView.SetFilter(Search.Text); }
    }

    internal void ClearKnowledgeSources(Control view)
    {
        if (ReferenceEquals(knowledgeSources.Content, view)) { knowledgeSources.Content = null; }
    }

    private void OnNativePresentationChanged(object? sender, EventArgs args)
    {
        UpdateLocationSurface();
        if (!nativeLifetime.IsPresented)
        {
            CancelReview();
            RetireBufferFind(clearQuery: true);
            CancelGoToLine();
            pushToTalk.Release();
            PresentationLost?.Invoke();
        }
    }
    private void OnNativeActivationChanged(object? sender, EventArgs args)
    {
        if (nativeLifetime.IsActive) { Activated?.Invoke(this, EventArgs.Empty); }
        else
        {
            ActivationLost?.Invoke(this, EventArgs.Empty);
            if (!openingReview && review?.IsActive != true) { PresentationLost?.Invoke(); }
        }
    }
    private void OnOwnerClosing(object? sender, WindowClosingEventArgs args) => Closing?.Invoke(this, args);
    private void OnOwnerClosed(object? sender, EventArgs args) => Dispose();

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        nativeLifetime.PresentationChanged -= OnNativePresentationChanged;
        nativeLifetime.ActivationChanged -= OnNativeActivationChanged;
        nativeLifetime.Dispose();
        owner.Closing -= OnOwnerClosing;
        owner.Closed -= OnOwnerClosed;
        pushToTalk.Dispose();
        ClearPrivateText();
        Closed?.Invoke(this, EventArgs.Empty);
    }

    internal void SetVoiceCaptureAvailable(bool value) => pushToTalk.SetAvailable(value);

    private void AddButton(Panel panel, string caption, string action, Action<string> run)
    {
        var button = new Button { Content = caption, Margin = new(2) };
        actions.Add(action, button);
        button.Click += (_, _) => run(action);
        panel.Children.Add(button);
    }

    internal void SetSource(CustomizationSource? source, bool recovery, bool originalRegistered = true, bool owned = false,
        bool disabled = false, bool newInstruction = false, bool deletedInstruction = false)
    {
        if (!ReferenceEquals(shownSource, source))
        {
            shownSource = source;
            BodyDictation?.ClearStatus();
            RetireBufferFind(clearQuery: true);
            CancelGoToLine();
            HideRename();
            if (namePrompt.IsVisible) { HideNamePrompt(); }
            ValidationStatus.Text = string.Empty;
        }
        var original = source is { Kind: CustomizationKind.Instruction, Scope: CustomizationScope.User };
        var mcp = source?.Kind == CustomizationKind.McpServer;
        var writable = source is { IsReadOnly: false } && (!original || newInstruction || originalRegistered && !deletedInstruction)
            && (!mcp || source.Scope == CustomizationScope.Kora);
        actions["Review original registration"].IsEnabled = original && !newInstruction && !deletedInstruction;
        actions["Withdraw original registration"].IsEnabled = original && originalRegistered && !newInstruction && !deletedInstruction;
        actions["Compare external"].IsEnabled = actions["Withdraw original registration"].IsEnabled;
        var canEditComponents = writable && source?.Kind == CustomizationKind.Skill && !recovery;
        Editor.IsReadOnly = !writable || recovery;
        actions["Save"].IsEnabled = writable;
        actions["Reload"].IsEnabled = writable && !newInstruction;
        SetSaveAsCopyAvailable(source is { IsBuiltInInstruction: false } && !recovery && !mcp && (!original || Files.ItemCount > 0));
        Editor.TextWrapping = source is { IsBuiltInInstruction: true } ? TextWrapping.Wrap : TextWrapping.NoWrap;
        actions["Create Kora adaptation"].IsEnabled = source?.Kind == CustomizationKind.Skill && !recovery;
        actions["Review recovery"].IsEnabled = writable && !mcp && !original;
        SetItemMenu(source, recovery, owned);
        if (original) { menuItems["Delete"].IsEnabled &= writable && !newInstruction && Files.ItemCount > 0; }
        actions["Add file"].IsEnabled = canEditComponents;
        actions["Rename file"].IsEnabled = canEditComponents && !string.Equals(Files.SelectedItem as string, source?.PrimaryFile, StringComparison.Ordinal);
        actions["Remove file"].IsEnabled = actions["Rename file"].IsEnabled;
        actions["Refine"].IsEnabled = writable && !recovery && !mcp;
        var prompt = source?.Kind == CustomizationKind.Prompt;
        RequiredPromptInputs.IsVisible = prompt;
        RequiredPromptInputs.IsEnabled = prompt && writable && !recovery && source?.Scope == CustomizationScope.Kora;
        actions["Cancel prompt authoring"].IsVisible = prompt;
        if (prompt && source?.Scope != CustomizationScope.Kora) { actions["Refine"].IsEnabled = false; }
        FileName.IsEnabled = canEditComponents;
        var copilotSelection = source?.Kind is CustomizationKind.Skill or CustomizationKind.Agent;
        actions["Run selected with Copilot"].IsVisible = copilotSelection;
        actions["Stop selected Copilot request"].IsVisible = copilotSelection;
        actions["Run selected with Copilot"].IsEnabled = copilotSelection && !disabled && !recovery && source?.UnavailableReason is null;
        actions["Run selected with Claude"].IsVisible = copilotSelection;
        actions["Stop selected Claude request"].IsVisible = copilotSelection;
        actions["Run selected with Claude"].IsEnabled = copilotSelection && !disabled && !recovery && source?.UnavailableReason is null;
        CopilotTarget.IsVisible = copilotSelection;
        CopilotTarget.IsEnabled = copilotSelection && !recovery;
        Request.IsEnabled = (writable || copilotSelection) && !recovery && !mcp;
        sourceActions.IsVisible = source is not null;
        components.IsVisible = source is not null;
        authoring.IsVisible = Request.IsVisible = source is not null;
        Editor.IsVisible = Files.IsVisible = source is not null && !mcp;
        SetSourceToolsVisible(Editor.IsVisible);
        editorVoice.IsVisible = bodyDictationHost.IsVisible = Editor.IsVisible && !Editor.IsReadOnly;
        McpFields.IsVisible = mcp && writable;
        McpFields.IsEnabled = writable && !recovery;
        UpdatePanel(source, writable, recovery, disabled);
    }

    internal ArtifactSourceKind LocationKind => Kind switch
    {
        CustomizationKind.Instruction => ArtifactSourceKind.Instruction,
        CustomizationKind.Skill => ArtifactSourceKind.Skill,
        CustomizationKind.Agent => ArtifactSourceKind.Agent,
        CustomizationKind.Prompt => ArtifactSourceKind.Prompt,
        CustomizationKind.McpServer => ArtifactSourceKind.McpServerConfiguration,
        _ => throw new InvalidOperationException("Unknown component type."),
    };

    internal void ShowSourceListMessage(string message)
    {
        if (capabilityPrivacyClosed) { return; }
        catalogue.Children.Clear();
        FilterSummary.Text = message;
    }

    // Each row selects its item for the editor; its switch turns the item's use on or off, and a row whose content
    // changed outside Kora says so. Items and locations Kora can't use right now aren't listed or counted.
    internal void ShowSources(IReadOnlyList<CustomizationSource> sources, Func<CustomizationSource, bool> disabled,
        Func<CustomizationSource, bool> changedOutside, Action<CustomizationSource> select, Action<CustomizationSource, bool> setUse)
    {
        if (capabilityPrivacyClosed) { return; }
        var restoreFocus = CaptureLocationFocus();
        catalogue.Children.Clear();
        sources = sources.Where(source => source.UnavailableReason is null).ToArray();
        var filter = Search.Text?.Trim() ?? string.Empty;
        // The hidden state word keeps the search able to find turned-off items.
        bool Matches(CustomizationSource source, bool off) => CustomizationMetadataMatch.Matches(filter,
            source.Name + (off ? " Disabled" : string.Empty), source.Location, ComponentCategories.Label(ComponentCategories.From(source.Scope)));
        ShowKindMatches(filter.Length == 0 ? null
            : kind => sources.Count(source => source.Kind == kind && Matches(source, disabled(source))));
        var matchingCount = 0;
        var totalCount = 0;
        // Every category is listed, even when empty, so its count and add (+) button stay visible.
        foreach (var category in ComponentCategories.All)
        {
            var candidates = sources.Where(source => source.Kind == Kind && ComponentCategories.From(source.Scope) == category).ToArray();
            totalCount += candidates.Length;
            var matches = candidates.Select(source => (Source: source, Off: disabled(source)))
                .Where(item => Matches(item.Source, item.Off)).ToArray();
            matchingCount += matches.Length;
            var addActions = CategoryAddActions(category);
            var rows = new StackPanel { Spacing = 4 };
            if (matches.Length == 0) { rows.Children.Add(ComponentCategories.EmptyNote(addActions.Count > 0)); }
            foreach (var (source, off) in matches)
            {
                var label = new StackPanel();
                label.Classes.Set("off", off);
                label.Children.Add(new TextBlock { Text = source.Name, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
                label.Children.Add(new TextBlock { Text = source.Location, [!TextBlock.FontSizeProperty] = DesktopTypography.Size(11), Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
                if (changedOutside(source))
                {
                    label.Children.Add(new TextBlock
                    {
                        Text = "Changed outside " + AssistantNameDisplay.Current.Name,
                        [!TextBlock.FontSizeProperty] = DesktopTypography.Size(11),
                        TextWrapping = TextWrapping.Wrap,
                        [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("KoraWarningBrush"),
                    });
                }
                var button = new Button { Content = label };
                button.Classes.Add("content-item");
                button.Click += (_, _) => { SelectedSource = source; select(source); };
                var row = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
                row.Children.Add(button);
                var use = new ToggleSwitch
                {
                    OnContent = null,
                    OffContent = null,
                    IsChecked = !off,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                AutomationProperties.SetName(use, "Use " + source.Name);
                use.Click += (_, _) => setUse(source, use.IsChecked == true);
                Grid.SetColumn(use, 1);
                row.Children.Add(use);
                rows.Children.Add(row);
            }
            var group = ComponentCategories.Group(category, matches.Length, rows, addActions, CategoryLocations(category));
            if (locationExpansion.TryGetValue(category, out var wasExpanded))
            { group.IsExpanded = wasExpanded; }
            catalogue.Children.Add(group);
        }
        RenderCapabilityMetadata();
        FilterSummary.Text = string.Empty;
        if (totalCount > 0 && matchingCount == 0)
        {
            catalogue.Children.Insert(0, new TextBlock
            {
                Text = "Nothing of this type matches your search. Other types with matches show a count in the list on the left. "
                    + "To see everything, choose X in the search box.",
                TextWrapping = TextWrapping.Wrap,
            });
        }
        if (restoreFocus) { RestoreListPosition(); }
    }

    // While searching, each type in the list shows how many of its items match.
    private void ShowKindMatches(Func<CustomizationKind, int>? count)
    {
        foreach (var (kind, label) in kindOptions)
        {
            if (!kindMatches.TryGetValue(label, out var shown)) { continue; }
            var matches = count?.Invoke(kind);
            shown.Badge.IsVisible = matches is not null;
            shown.Count.Text = matches?.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    private Grid KindItem(string label)
    {
        var count = new TextBlock();
        var badge = new Border { Child = count, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
        badge.Classes.Add("count-badge");
        kindMatches[label] = (badge, count);
        var item = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        item.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(badge, 1);
        item.Children.Add(badge);
        return item;
    }

    // New items can be created in Kora or User, except MCP servers, which Kora only adds to its own configuration.
    private IReadOnlyList<ComponentCategoryAction> CategoryAddActions(ComponentCategory category)
    {
        var scope = category switch
        {
            ComponentCategory.Kora => CustomizationScope.Kora,
            ComponentCategory.User when Kind != CustomizationKind.McpServer => CustomizationScope.User,
            _ => (CustomizationScope?)null,
        };
        if (scope is not { } destination) { return []; }
        var noun = Kind switch
        {
            CustomizationKind.Instruction => "instruction",
            CustomizationKind.Skill => "skill",
            CustomizationKind.Agent => "agent",
            CustomizationKind.McpServer => "MCP server",
            _ => "prompt",
        };
        var caption = "New " + noun + " in " + ComponentCategories.Label(category);
        return [new(caption + "...", () =>
        {
            newScope = destination;
            ShowNamePrompt(caption, "Create", "Create", string.Empty);
            if (destination == CustomizationScope.User && Kind == CustomizationKind.Instruction)
            {
                ShowInstructionFolderMessage("Checking your instruction folders. If none appear, choose + again when the current action has finished.");
                InstructionFoldersRequested?.Invoke();
            }
        })];
    }

    private void AddNamePrompt(Panel panel, Action<string> run)
    {
        namePrompt.Children.Add(namePromptCaption);
        namePrompt.Children.Add(NewName);
        AutomationProperties.SetName(InstructionFolders, "User instruction folder");
        InstructionFolders.PlaceholderText = "Choose an instruction folder";
        InstructionFolders.ItemTemplate = new FuncDataTemplate<InstructionDestination>((folder, _) =>
            new TextBlock { Text = folder?.Path, TextWrapping = TextWrapping.Wrap });
        InstructionFolders.SelectionChanged += (_, _) =>
        {
            if (InstructionFolder is not { } folder) { return; }
            instructionLocation.Text = "Save in: " + folder.Path;
            namePromptConfirm.IsEnabled = true;
        };
        namePrompt.Children.Add(InstructionFolders);
        namePrompt.Children.Add(instructionLocation);
        var buttons = new WrapPanel();
        AutomationProperties.SetName(namePromptConfirm, "Create");
        namePromptConfirm.Click += (_, _) => run(namePromptAction);
        buttons.Children.Add(namePromptConfirm);
        var cancel = new Button { Content = "Cancel", Margin = new(2) };
        AutomationProperties.SetName(cancel, "Cancel the new item name");
        cancel.Click += (_, _) => HideNamePrompt();
        buttons.Children.Add(cancel);
        namePrompt.Children.Add(buttons);
        namePrompt.Children.Add(new TextBlock
        {
            Text = "Use lowercase letters, numbers and hyphens, for example my-notes.",
            TextWrapping = TextWrapping.Wrap,
            [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("KoraMutedForegroundBrush"),
        });
        panel.Children.Add(namePrompt);
    }

    internal bool ChoosingInstructionFolder => namePrompt.IsVisible && instructionLocation.IsVisible;

    internal void ShowInstructionFolderMessage(string message)
    {
        instructionLocation.IsVisible = true;
        instructionLocation.Text = InstructionFolder is { } folder ? "Save in: " + folder.Path + "\n" + message : message;
        namePromptConfirm.IsEnabled = InstructionFolder is not null;
    }

    internal void ShowInstructionFolders(IReadOnlyList<InstructionDestination> folders, bool refreshing = false)
    {
        if (!ChoosingInstructionFolder) { return; }
        var previous = InstructionFolder;
        InstructionFolders.SelectedIndex = -1;
        InstructionFolders.ItemsSource = folders;
        var destination = refreshing ? folders.FirstOrDefault(folder => folder == previous)
            : folders.Count == 1 ? folders[0] : null;
        InstructionFolders.IsVisible = folders.Count > 1 || folders.Count == 1 && destination is null;
        ShowInstructionFolderMessage(folders.Count == 0
            ? "No suitable User instruction folder is available. Use the Manage folders cog beside User to add an existing local folder."
            : refreshing && destination is null
            ? "Your folders changed. Choose where to save this instruction."
            : "Choose where to save this instruction. Only available local User instruction folders are shown.");
        InstructionFolders.SelectedItem = destination;
    }

    /// <summary>Asks for a new item's ID; the confirm button runs <paramref name="action"/>, which reads <see cref="NewName"/>.</summary>
    internal void ShowNamePrompt(string caption, string confirm, string action, string name)
    {
        HideInstructionFolders();
        namePromptCaption.Text = caption;
        namePromptConfirm.Content = confirm;
        AutomationProperties.SetName(namePromptConfirm, confirm);
        namePromptAction = action;
        NewName.Text = name;
        namePrompt.IsVisible = true;
        NewName.Focus();
        NewName.SelectAll();
    }

    internal void HideNamePrompt()
    {
        namePrompt.IsVisible = false;
        HideInstructionFolders();
        NewName.Text = string.Empty;
    }

    private void HideInstructionFolders()
    {
        InstructionFolders.IsVisible = instructionLocation.IsVisible = false;
        InstructionFolders.ItemsSource = null;
        instructionLocation.Text = string.Empty;
        namePromptConfirm.IsEnabled = true;
    }

    internal async Task<string> Review(string title, string text, CancellationToken token, params string[] choices)
        => await ReviewCore(title, text, null, null, choices, true, token);

    internal sealed class SpokenDecision(MainViewModel main, string readback, Func<bool> current)
    {
        internal IInstructionMutationReview.Review Review { get; } = new();
        internal MainViewModel Main { get; } = main;
        internal string Readback { get; } = readback;
        internal Func<bool> Current { get; } = current;
        internal IInstructionMutationReview.Answer? Answer { get; set; }
        internal bool IsAuthoring { get; init; }
        internal CustomizationVoiceRequest.AuthoringDecision? AuthoringDecision { get; init; }

        internal void CaptureNative(string choice, bool accepted)
        {
            using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Presentation);
            AuthoringDecision?.Accept(choice, RequestOrigin.LocalUi);
            if (!IsAuthoring || accepted) { Answer = Review.Capture(accepted, Current); }
            input.Complete(HostOperationOutcome.Completed);
        }
    }

    internal Task<string> Review(string title, string text, SpokenDecision decision,
        CancellationToken token, params string[] choices) =>
        ReviewCore(title, text, null, decision, choices, true, token);

    private MainViewModel.CustomizationHostedReviewTarget BindDecision(SpokenDecision decision,
        string[] choices, Func<bool> shown, Action<string> complete)
    {
        var expires = TimeProvider.System.GetUtcNow() + TimeSpan.FromMinutes(2);
        bool Current() => decision.Current() && TimeProvider.System.GetUtcNow() < expires;
        var target = new MainViewModel.CustomizationHostedReviewTarget(choices[0], string.Empty,
            () => Current() && shown() && (decision.AuthoringDecision?.IsCurrent ?? true),
            (_, _, _) => throw new InvalidOperationException("Use an exact displayed choice."))
        {
            IsAuthoring = decision.IsAuthoring,
            AuthoringDecision = decision.AuthoringDecision,
            Choices = choices.ToArray(),
            DecisionReadback = decision.Readback + "\nChoices: " + string.Join("; ", choices) + ".",
            AnswerChoiceAsync = (choice, origin, admitted) =>
            {
                if (!admitted()) { throw new OperationCanceledException("Customization decision changed."); }
                var channel = origin == RequestOrigin.ActivatedVoice
                    ? decision.Main.CaptureCustomizationItemDecision() : static () => true;
                decision.AuthoringDecision?.Accept(choice, origin);
                if (decision.IsAuthoring && string.Equals(choice, choices[^1], StringComparison.Ordinal))
                { complete(choice); return Task.CompletedTask; }
                decision.Answer = decision.Review.Capture(!string.Equals(choice, choices[^1], StringComparison.Ordinal),
                    () => Current() && channel());
                complete(choice);
                return Task.CompletedTask;
            },
        };
        decision.Main.BindCustomizationHostedReview(target);
        return target;
    }

    internal async Task<string> ReviewSpoken(string title, string text, string readback, string choice,
        MainViewModel main, Func<bool> current, CancellationToken token, SpokenDecision? decision = null)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        { return await Dispatcher.UIThread.InvokeAsync(() => ReviewSpoken(title, text, readback, choice, main, current, token, decision)); }
        decision ??= new(main, readback, current);
        var target = new MainViewModel.CustomizationHostedReviewTarget(choice, text,
            () => current() && review is not null, (approved, origin, admitted) =>
            {
                if (!admitted()) { throw new OperationCanceledException("Customization review changed."); }
                var channel = origin == RequestOrigin.ActivatedVoice
                    ? main.CaptureCustomizationItemDecision() : static () => true;
                decision.Answer = decision.Review.Capture(approved, () => current() && channel());
                completeReview?.Invoke(approved ? choice : "Cancel");
                return Task.CompletedTask;
            }) { Readback = readback };
        main.BindCustomizationHostedReview(target);
        try
        {
            var answer = ReviewCore(title, text + "\n\nVoice: after the spoken summary, say the current assistant name followed by \""
                + choice + "\" or \"Cancel customization review\". Each review needs a separate reply.", null, decision,
                [choice, "Cancel"], false, token);
            await main.ReadCustomizationReview(target, token);
            return await answer;
        }
        finally { main.ReleaseCustomizationHostedReview(target); }
    }

    internal async Task<(bool Approved, RequestOrigin Origin, Func<Kora.Core.Diagnostics.HostActivity> Continue, Func<bool>? VoiceEligibility)> ReviewHosted(string title, string text, string choice,
        MainViewModel main, Func<bool> current, CancellationToken token)
    {
        var origin = RequestOrigin.LocalUi;
        Func<bool>? voiceEligibility = null;
        var continuation = Kora.Core.Diagnostics.HostActivity.CaptureContinuation(
            Kora.Core.Diagnostics.HostActivityLayer.Desktop, Kora.Core.Diagnostics.HostOperation.Request);
        var target = new MainViewModel.CustomizationHostedReviewTarget(choice, text,
            () => current() && review is not null, (approved, channel, admitted) =>
            {
                if (!admitted()) { throw new OperationCanceledException("Selected source review changed."); }
                origin = channel;
                if (channel == RequestOrigin.ActivatedVoice)
                { voiceEligibility = main.CaptureCustomizationHostedVoiceEligibility(); }
                continuation = Kora.Core.Diagnostics.HostActivity.CaptureContinuation(
                    Kora.Core.Diagnostics.HostActivityLayer.Desktop, Kora.Core.Diagnostics.HostOperation.Request);
                completeReview?.Invoke(approved ? choice : "Cancel");
                return Task.CompletedTask;
            });
        main.BindCustomizationHostedReview(target);
        try
        {
            var answer = await Review(title, text
                + "\n\nVoice: say the assistant name followed by \"" + choice
                + "\". The complete review is played before the decision. Cancel remains available.", token, choice, "Cancel");
            return (string.Equals(answer, choice, StringComparison.Ordinal) && current(), origin, continuation, voiceEligibility);
        }
        finally { main.ReleaseCustomizationHostedReview(target); }
    }

    internal async Task<CustomizationVoiceChoice> ReviewClarification(string text,
        CustomizationVoiceClarification question, CancellationToken token)
    {
        await ReviewCore("Choose voice target", text, question, null,
            CustomizationVoiceClarification.Spec.Options.Select(option => option.Label).ToArray(), true, token);
#pragma warning disable VSTHRD003 // Join this presented question's already completed response and native capture release.
        return await question.Completion;
#pragma warning restore VSTHRD003
    }

    private async Task<string> ReviewCore(string title, string text, CustomizationVoiceClarification? question, SpokenDecision? decision,
        string[] choices, bool bindDecision, CancellationToken token)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        { return await Dispatcher.UIThread.InvokeAsync(() => ReviewCore(title, text, question, decision, choices, bindDecision, token)); }
        token.ThrowIfCancellationRequested();
        CancelReview();
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var opened = new Window { Title = title, Width = 860, Height = 660 };
        var closingReview = false;
        opened.Closing += (_, _) => closingReview = true;
        opened.Deactivated += (_, _) => { if (!closingReview && !IsActive) { PresentationLost?.Invoke(); } };
        opened.PropertyChanged += (_, change) =>
        { if (change.Property == IsVisibleProperty && !opened.IsVisible && !closingReview) { PresentationLost?.Invoke(); } };
        var panel = new DockPanel { Margin = new(16) };
        var buttons = new WrapPanel();
        foreach (var choice in choices)
        {
            var button = new Button { Content = choice, Margin = new(4) };
            button.Click += (_, _) =>
            {
                if (question is null)
                {
                    try { decision?.CaptureNative(choice, !string.Equals(choice, choices[^1], StringComparison.Ordinal)); }
                    catch (InvalidOperationException exception) { completion.TrySetException(exception); opened.Close(); return; }
                    completion.TrySetResult(choice); opened.Close();
                }
                else
                {
                    question.Choose(choice switch
                    {
                        "Refine this artifact" => CustomizationVoiceChoice.Refine,
                        "Discuss this artifact" => CustomizationVoiceChoice.Discuss,
                        _ => CustomizationVoiceChoice.Cancel,
                    });
                }
            };
            buttons.Children.Add(button);
        }
        var replyStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var speak = new Button { Content = "Answer by voice", Margin = new(4) };
        void UpdateReply(object? sender, EventArgs args) => Dispatcher.UIThread.Post(() =>
        {
            replyStatus.Text = question!.Status;
            speak.IsEnabled = question.CanAnswerByVoice;
        });
        if (question is not null)
        {
            question.Changed += UpdateReply;
            replyStatus.Text = question.Status;
            speak.IsEnabled = question.CanAnswerByVoice;
            speak.Click += (_, _) => question.StartVoice();
            AutomationProperties.SetName(speak, "Answer only this editor clarification by voice");
            buttons.Children.Add(speak);
            buttons.Children.Add(replyStatus);
        }
        DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        var body = new TextBox { Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(body, title + ": complete exact source and scope review");
        panel.Children.Add(body);
        opened.Content = panel;
        opened.Closed += (_, _) =>
        {
            body.Text = string.Empty;
            if (ReferenceEquals(review, opened)) { review = null; }
            if (question is not null && !question.Completion.IsCompleted)
            { question.Cancel("Editor question closed. Nothing was continued."); }
            completion.TrySetResult("Cancel");
        };
        review = opened;
        void Complete(string choice) { completion.TrySetResult(choice); opened.Close(); }
        completeReview = Complete;
        using var registration = token.Register(() => Dispatcher.UIThread.Post(() => opened.Close()));
        openingReview = true;
        try { opened.Show(owner); opened.Activate(); }
        finally { openingReview = false; }
        var target = decision is null || !bindDecision ? null : BindDecision(decision, choices,
            () => ReferenceEquals(review, opened) && opened.IsVisible, Complete);
        try
        {
            if (question is null) { return await completion.Task; }
#pragma warning disable VSTHRD003 // This window owns presentation of this exact question and must join capture before returning.
            await question.Completion;
#pragma warning restore VSTHRD003
            return "Cancel";
        }
        finally
        {
            if (target is not null) { decision!.Main.ReleaseCustomizationHostedReview(target); }
            if (completeReview == Complete) { completeReview = null; }
            if (question is not null) { question.Changed -= UpdateReply; }
            opened.Close();
        }
    }

    internal void CancelReview() { review?.Close(); review = null; CancelDecisions(); }

    internal void ClearPrivateText()
    {
        CloseLocationEditor(restoreFocus: false);
        locationRows = [];
        ClearCapabilityMetadata();
        CancelReview();
        ClearEditorTools();
        Editor.Text = string.Empty; Request.Text = string.Empty; CopilotTarget.Text = string.Empty; HideNamePrompt(); RequiredPromptInputs.Text = string.Empty;
        McpUrl.Text = string.Empty;
        FileName.Text = string.Empty; Search.Text = string.Empty;
        Details.Text = string.Empty; Status.Text = string.Empty; VoiceContext.Text = string.Empty; FilterSummary.Text = string.Empty;
        Files.ItemsSource = null; catalogue.Children.Clear(); SelectedSource = null;
    }
}