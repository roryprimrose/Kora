using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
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
    internal readonly ContentLocationsView Locations = new() { Margin = new(0, 16, 0, 0) };
    internal readonly TextBox Search = new() { PlaceholderText = "Name, source or disabled state" };
    internal readonly Button ClearFilter = new() { Content = "Clear", IsEnabled = false };
    internal readonly NamedTextBlock FilterSummary = new()
    {
        Text = "The list hasn't loaded yet. Choose Refresh to check your customizations.",
        TextWrapping = TextWrapping.Wrap,
    };
    internal readonly ComboBox Destination = new() { ItemsSource = new[] { CustomizationScope.Kora, CustomizationScope.User }, SelectedIndex = 0, MinWidth = 100 };
    internal readonly TextBox NewName = new() { PlaceholderText = "new-artifact-id", MinWidth = 150 };
    internal readonly ListBox Files = new() { MinHeight = 64, MaxHeight = 160 };
    internal readonly TextBox FileName = new() { PlaceholderText = @"references\notes.md", MinWidth = 180 };
    internal readonly TextBox Editor = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        FontFamily = new("Consolas"),
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };
    internal readonly TextBox Request = new() { PlaceholderText = $"Describe or discuss a change with {AssistantNameDisplay.Current.Name}...", AcceptsReturn = true, MinHeight = 64, MaxHeight = 120 };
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
    private readonly StackPanel catalogue = new() { Spacing = 8 };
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
    internal CustomizationScope Scope => Destination.SelectedItem is CustomizationScope scope ? scope : CustomizationScope.Kora;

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
        var root = new Grid { ColumnDefinitions = new("210,380,*"), Margin = new(16), ColumnSpacing = 16 };
        root.Children.Add(Kinds);
        Locations.DataContext = main;
        main.SelectedArtifactDirectoryKind = LocationKind(Kind);
        var browse = new DockPanel();
        var detail = new DockPanel();
        Kinds.SelectionChanged += (_, _) =>
        {
            browse.IsVisible = detail.IsVisible = !IsKnowledgeSourcesSelected;
            knowledgeSources.IsVisible = IsKnowledgeSourcesSelected;
            if (IsKnowledgeSourcesSelected) { run(KnowledgeSourcesLabel); return; }
            // Leaving the tab detaches the knowledge source manager, which closes it.
            knowledgeSources.Content = null;
            lastKind = Kind;
            Destination.IsEnabled = Kind != CustomizationKind.McpServer;
            if (Kind == CustomizationKind.McpServer) { Destination.SelectedItem = CustomizationScope.Kora; }
            main.SelectedArtifactDirectoryKind = LocationKind(Kind);
            SharedSkills.IsVisible = Kind == CustomizationKind.Skill;
            run("Filter");
        };
        var browseTop = new StackPanel { Spacing = 8 };
        browseTop.Children.Add(new TextBlock { Classes = { "standalone-heading" }, Text = "Customizations", FontSize = 22, FontWeight = FontWeight.SemiBold });
        var filterLabel = new TextBlock { Text = "Filter artifacts" };
        browseTop.Children.Add(filterLabel);
        var filter = new DockPanel { LastChildFill = true };
        ClearFilter.Margin = new(8, 0, 0, 0);
        DockPanel.SetDock(ClearFilter, Dock.Right);
        filter.Children.Add(ClearFilter);
        filter.Children.Add(Search);
        browseTop.Children.Add(filter);
        browseTop.Children.Add(FilterSummary);
        var add = new WrapPanel();
        add.Children.Add(Destination); add.Children.Add(NewName);
        AddButton(add, "Add", "Create", run);
        AddButton(add, "Refresh", "Refresh", run);
        browseTop.Children.Add(add);
        AddSharedSkills(browseTop, run);
        DockPanel.SetDock(browseTop, Dock.Top); browse.Children.Add(browseTop);
        var catalogues = new StackPanel { Spacing = 8 };
        catalogues.Children.Add(catalogue);
        BindCapabilityMetadata(run, browseTop, catalogues);
        catalogues.Children.Add(Locations);
        browse.Children.Add(new ScrollViewer { Content = catalogues });
        Grid.SetColumn(browse, 1); root.Children.Add(browse);

        var header = new StackPanel { Spacing = 8 };
        header.Children.Add(Details);
        // The gesture binding owns button visibility across focus and listening changes.
        editorVoice.Children.Add(VoiceContext);
        editorVoice.Children.Add(PushToTalkButton);
        header.Children.Add(editorVoice);
        pushToTalk = new(owner, PushToTalkButton, main);
        pushToTalk.SetAvailable(false);
        AutomationProperties.SetName(PushToTalkButton, "Speak to the selected artifact; hold while speaking");
        ToolTip.SetTip(PushToTalkButton, "Hold to speak to this artifact. Release to review local interpretation; nothing is saved or enabled.");
        AddSaveButtons(sourceActions, run);
        foreach (var action in new[] { "Review original registration", "Withdraw original registration", "Compare external",
            "Reload", "Create Kora adaptation", "Review recovery",
            "Run selected with Copilot", "Stop selected Copilot request", "Run selected with Claude", "Stop selected Claude request" })
        { AddButton(sourceActions, action, action, run); }
        AddItemMenu(sourceActions, run);
        header.Children.Add(sourceActions);
        AddItemPanels(header, run);
        header.Children.Add(CopilotTarget); header.Children.Add(Files); header.Children.Add(McpFields);
        components.Children.Add(FileName);
        foreach (var action in new[] { "Add file", "Rename file", "Remove file" }) { AddButton(components, action, action, run); }
        header.Children.Add(components);
        header.Children.Add(CreateBufferFind());
        AddGoToLine(header);
        header.Children.Add(bodyDictationHost);
        DockPanel.SetDock(header, Dock.Top); detail.Children.Add(header);
        var bottom = new StackPanel { Spacing = 8, Margin = new(0, 8, 0, 0) };
        BindSourceSize();
        bottom.Children.Add(SourceSizeStatus);
        bottom.Children.Add(RequiredPromptInputs);
        bottom.Children.Add(Request);
        AddButton(authoring, $"Ask {AssistantNameDisplay.Current.Name} (review local disclosure)", "Refine", run);
        AddButton(authoring, "Cancel prompt authoring", "Cancel prompt authoring", run);
        bottom.Children.Add(authoring); bottom.Children.Add(Status);
        DockPanel.SetDock(bottom, Dock.Bottom); detail.Children.Add(bottom);
        detail.Children.Add(Editor);
        Grid.SetColumn(detail, 2); root.Children.Add(detail);
        Grid.SetColumn(knowledgeSources, 1); Grid.SetColumnSpan(knowledgeSources, 2); root.Children.Add(knowledgeSources);
        Content = root;
        Search.PropertyChanged += (_, change) =>
        {
            if (change.Property != TextBox.TextProperty) { return; }
            ClearFilter.IsEnabled = !string.IsNullOrEmpty(Search.Text);
            run("Filter");
        };
        ClearFilter.Click += (_, _) => { Search.Text = string.Empty; Search.Focus(); };
        AutomationProperties.SetName(Kinds, "Customization type");
        AutomationProperties.SetLabeledBy(Search, filterLabel);
        AutomationProperties.SetName(Search, "Filter artifacts by name, source or disabled state; no content reads");
        AutomationProperties.SetName(ClearFilter, "Clear artifact filter");
        AutomationProperties.SetName(FilterSummary, "Customization list");
        AutomationProperties.SetLiveSetting(FilterSummary, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(Files, "Selected artifact components");
        AutomationProperties.SetName(Editor, "Selected artifact source; untrusted definition content");
        AutomationProperties.SetName(Request, "Definition authoring request");
        AutomationProperties.SetName(CopilotTarget, "Exact Active conversation name for selected hosted request");
        AutomationProperties.SetName(RequiredPromptInputs, "Host-declared required prompt literals, comma-separated in first-use order, at most eight; no defaults or expressions");
        AutomationProperties.SetName(NewName, "New artifact ID");
        AutomationProperties.SetName(Destination, "New artifact destination");
        AutomationProperties.SetName(Status, "Customization operation status and recovery");
        BindMcpFields(run);
        AutomationProperties.SetLiveSetting(Status, AutomationLiveSetting.Polite);
        SetSource(null, false);
    }

    internal void ShowKnowledgeSources(Control view)
    {
        Kinds.SelectedIndex = kindOptions.Length;
        knowledgeSources.Content = view;
    }

    internal void ClearKnowledgeSources(Control view)
    {
        if (ReferenceEquals(knowledgeSources.Content, view)) { knowledgeSources.Content = null; }
    }

    private void OnNativePresentationChanged(object? sender, EventArgs args)
    {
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
        bool disabled = false)
    {
        if (!ReferenceEquals(shownSource, source))
        {
            shownSource = source;
            BodyDictation?.ClearStatus();
            RetireBufferFind(clearQuery: true);
            CancelGoToLine();
            HideRename();
            ValidationStatus.Text = string.Empty;
        }
        var original = source is { Kind: CustomizationKind.Instruction, Scope: CustomizationScope.User };
        var mcp = source?.Kind == CustomizationKind.McpServer;
        var writable = source is { IsReadOnly: false } && (!original || originalRegistered)
            && (!mcp || source.Scope == CustomizationScope.Kora);
        actions["Review original registration"].IsEnabled = original;
        actions["Withdraw original registration"].IsEnabled = original && originalRegistered;
        actions["Compare external"].IsEnabled = original && originalRegistered;
        var canEditComponents = writable && source?.Kind == CustomizationKind.Skill && !recovery;
        Editor.IsReadOnly = !writable || recovery;
        actions["Save"].IsEnabled = writable;
        actions["Reload"].IsEnabled = writable;
        SetSaveAsCopyAvailable(source is { IsRequiredInstruction: false } && !recovery && !mcp);
        Editor.TextWrapping = source is { IsRequiredInstruction: true } ? TextWrapping.Wrap : TextWrapping.NoWrap;
        actions["Create Kora adaptation"].IsEnabled = source?.Kind == CustomizationKind.Skill && !recovery;
        actions["Review recovery"].IsEnabled = writable && !mcp;
        SetItemMenu(source, recovery, owned);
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
    }

    private static ArtifactSourceKind LocationKind(CustomizationKind kind) => kind switch
    {
        CustomizationKind.Instruction => ArtifactSourceKind.Instruction,
        CustomizationKind.Skill => ArtifactSourceKind.Skill,
        CustomizationKind.Agent => ArtifactSourceKind.Agent,
        CustomizationKind.Prompt => ArtifactSourceKind.Prompt,
        _ => ArtifactSourceKind.McpServerConfiguration,
    };

    internal void ShowSourceListMessage(string message)
    {
        if (capabilityPrivacyClosed) { return; }
        catalogue.Children.Clear();
        FilterSummary.Text = message;
    }

    // Each row selects its item for the editor; its switch turns the item's use on or off. A row that can't be used
    // shows the reason instead of a switch, and a row whose content changed outside Kora says so.
    internal void ShowSources(IReadOnlyList<CustomizationSource> sources, Func<CustomizationSource, bool> disabled,
        Func<CustomizationSource, bool> changedOutside, Action<CustomizationSource> select, Action<CustomizationSource, bool> setUse)
    {
        if (capabilityPrivacyClosed) { return; }
        catalogue.Children.Clear();
        var filter = Search.Text?.Trim() ?? string.Empty;
        var matchingCount = 0;
        var totalCount = 0;
        foreach (var scope in Enum.GetValues<CustomizationScope>())
        {
            var scopeLabel = scope == CustomizationScope.BuiltIn ? "Built-in" : scope.ToString();
            var candidates = sources.Where(source => source.Kind == Kind && source.Scope == scope).ToArray();
            totalCount += candidates.Length;
            // The hidden state word keeps the filter able to find disabled items.
            var matches = candidates.Select(source => (Source: source, Off: disabled(source)))
                .Where(item => CustomizationMetadataMatch.Matches(filter, item.Source.Name + (item.Off ? " Disabled" : string.Empty),
                    item.Source.Location, scopeLabel)).ToArray();
            matchingCount += matches.Length;
            if (matches.Length == 0) { continue; }
            var rows = new StackPanel { Spacing = 4 };
            foreach (var (source, off) in matches)
            {
                var label = new StackPanel();
                label.Classes.Set("off", off);
                label.Children.Add(new TextBlock { Text = source.Name, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
                label.Children.Add(new TextBlock { Text = source.Location, FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
                if (source.UnavailableReason is null && changedOutside(source))
                {
                    label.Children.Add(new TextBlock
                    {
                        Text = "Changed outside " + AssistantNameDisplay.Current.Name,
                        FontSize = 11,
                        TextWrapping = TextWrapping.Wrap,
                        [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("KoraWarningBrush"),
                    });
                }
                if (source.UnavailableReason is { } reason)
                {
                    label.Children.Add(new TextBlock
                    {
                        Text = reason,
                        FontSize = 11,
                        TextWrapping = TextWrapping.Wrap,
                        [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("KoraWarningBrush"),
                    });
                }
                var button = new Button { Content = label };
                button.Classes.Add("content-item");
                button.Click += (_, _) => { SelectedSource = source; select(source); };
                var row = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
                row.Children.Add(button);
                if (source.UnavailableReason is null && !source.IsRequiredInstruction)
                {
                    var use = new ToggleSwitch
                    {
                        OnContent = "On",
                        OffContent = "Off",
                        IsChecked = !off,
                        VerticalAlignment = VerticalAlignment.Center,
                    };
                    AutomationProperties.SetName(use, "Use " + source.Name);
                    use.Click += (_, _) => setUse(source, use.IsChecked == true);
                    Grid.SetColumn(use, 1);
                    row.Children.Add(use);
                }
                rows.Children.Add(row);
            }
            var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            header.Children.Add(new TextBlock { Text = scopeLabel, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var count = new Border { Child = new TextBlock { Text = matches.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) } };
            count.Classes.Add("count-badge");
            header.Children.Add(count);
            var group = new Expander
            {
                Header = header,
                IsExpanded = true,
                Content = rows,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            group.Classes.Add("content-group");
            AutomationProperties.SetName(group, scopeLabel + " (" + matches.Length + ")");
            catalogue.Children.Add(group);
        }
        RenderCapabilityMetadata();
        if (totalCount == 0)
        {
            FilterSummary.Text = "No artifacts in this category. Enter a new ID and choose Add, or choose Refresh to check again.";
            return;
        }
        FilterSummary.Text = matchingCount + " of " + totalCount + " artifacts";
        if (capabilitySnapshotActive && Kind == CustomizationKind.McpServer)
        { FilterSummary.Text += "; " + capabilityRows.CountText; }
        if (matchingCount == 0)
        {
            catalogue.Children.Add(new TextBlock
            {
                Text = "No artifacts match this filter. Choose Clear to show all artifacts in this category.",
                TextWrapping = TextWrapping.Wrap,
            });
        }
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
        ClearCapabilityMetadata();
        CancelReview();
        ClearEditorTools();
        Editor.Text = string.Empty; Request.Text = string.Empty; CopilotTarget.Text = string.Empty; NewName.Text = string.Empty; RequiredPromptInputs.Text = string.Empty;
        McpUrl.Text = string.Empty;
        FileName.Text = string.Empty; Search.Text = string.Empty;
        Details.Text = string.Empty; Status.Text = string.Empty; VoiceContext.Text = string.Empty; FilterSummary.Text = string.Empty;
        Files.ItemsSource = null; catalogue.Children.Clear(); SelectedSource = null;
    }
}