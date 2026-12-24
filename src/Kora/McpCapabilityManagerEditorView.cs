using System.ComponentModel;
using System.Globalization;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

using Kora.Application.Mcp;
using Kora.Application.Definitions;
using Kora.Application.ViewModels;
using Kora.Core.Mcp;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed class McpCapabilityManagerEditorView : UserControl
{
    internal Window Owner { get; }
    private readonly NativeViewLifetime presentation;
    private readonly TaskCompletionSource<McpCapabilityChange?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool closed;
    private readonly McpCapabilityManagerView inventory;
    private readonly CheckBox server = new() { Content = $"Server enabled in {AssistantNameDisplay.Current.Name}", IsChecked = true };
    private readonly TextBlock serverOff = new() { Text = "Server off. Your selections are kept but can't be used.", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock selectionIssue = new() { IsVisible = false, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly StackPanel editor = new() { Spacing = 12 };
    private readonly StackPanel review = new() { Spacing = 12, IsVisible = false };
    private readonly Dictionary<McpCapability, CheckBox> items = [];
    private readonly Dictionary<McpCapability, TextBlock> toolNumbers = [];
    private readonly Dictionary<McpCapabilityCategory, TextBlock> summaries = [];
    private readonly Dictionary<McpCapabilityCategory, ToggleSwitch> defaults = [];
    private readonly Dictionary<McpCapabilityCategory, StackPanel> categoryPanels = [];
    private readonly McpCapabilityRows displayed = new();
    internal readonly TextBlock CapabilityFilterSummary = new();
    private McpCapabilitySelection selection;
    private bool updating;
    private long draftRevision;
    private long readbackRevision = -1;
    private Func<bool>? readbackCurrent;
    private IInstructionMutationReview.Review? reviewBinding;

    internal McpCapabilityManagerEditorView(Window owner, McpCapabilityManagerView inventory, Func<bool> admitted)
    {
        Owner = owner;
        this.inventory = inventory;
        presentation = new(this, owner, () => !closed && admitted());
        presentation.PresentationChanged += (_, _) => { if (!presentation.IsPresented) { Close(); } };
        owner.Closed += OnOwnerClosed;
        selection = inventory.Selection;
        server.IsChecked = inventory.ServerIncluded;
        editor.Children.Add(new TextBlock { Text = inventory.ServerName, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        editor.Children.Add(server);
        editor.Children.Add(serverOff);
        editor.Children.Add(selectionIssue);
        server.IsCheckedChanged += (_, _) => { if (!updating) { RefreshSelections(); } };
        editor.Children.Add(CapabilityFilterSummary);
        if (inventory.HasInventory)
        {
            foreach (var category in Enum.GetValues<McpCapabilityCategory>()) { AddCategory(category); }
        }
        else
        {
            editor.Children.Add(new TextBlock
            {
                Text = "Only the server switch will change. To see its tools, resources and prompts, use Review MCP options in Sessions.",
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
        }
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var prepare = new Button { Content = "Review changes" };
        prepare.Click += (_, _) =>
        {
            using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Presentation);
            ReviewChanges();
            input.Complete(HostOperationOutcome.Completed);
        };
        var cancel = new Button { Content = "Cancel" };
        cancel.Click += (_, _) => Close();
        actions.Children.Add(prepare);
        actions.Children.Add(cancel);
        editor.Children.Add(actions);
        var root = new StackPanel { Spacing = 12, Margin = new Thickness(16) };
        root.Children.Add(editor);
        root.Children.Add(review);
        Content = new ScrollViewer { Content = root };
        RefreshSelections();
    }

    private void AddCategory(McpCapabilityCategory category)
    {
        var summary = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var panel = new StackPanel { Spacing = 8 };
        categoryPanels.Add(category, panel);
        editor.Children.Add(panel);
        summaries.Add(category, summary);
        panel.Children.Add(summary);
        var policyLabel = "Automatically enable new " + category.ToString().ToLowerInvariant();
        var automatic = new ToggleSwitch { OnContent = "On", OffContent = "Off" };
        AutomationProperties.SetName(automatic, policyLabel);
        automatic.IsCheckedChanged += (_, _) =>
        {
            if (updating) { return; }
            ChangeSelection(() => selection.SetNewItemDefault(inventory.ServerId, category, automatic.IsChecked == true, inventory.Items));
        };
        defaults.Add(category, automatic);
        var policy = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        policy.Children.Add(new TextBlock { Text = policyLabel, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) });
        policy.Children.Add(automatic);
        panel.Children.Add(policy);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var enabled in new[] { true, false })
        {
            var button = new Button { Content = (enabled ? "Enable all " : "Disable all ") + category };
            button.Click += (_, _) => ChangeSelection(() => selection.SetCategory(inventory.ServerId, category, enabled));
            actions.Children.Add(button);
        }
        panel.Children.Add(actions);
        var toolNumber = 0;
        foreach (var capability in inventory.Items.Where(item => item.Category == category))
        {
            var check = new CheckBox
            {
                Content = capability.Kind + ": " + capability.Name
                    + (capability.UnavailableReason is { } reason ? " - Unavailable: " + reason : string.Empty),
            };
            AutomationProperties.SetName(check, capability.Kind + " " + capability.Name + $" considered by {AssistantNameDisplay.Current.Name}");
            check.IsCheckedChanged += (_, _) =>
            {
                if (updating) { return; }
                ChangeSelection(() => selection.SetItem(inventory.ServerId, capability.Kind, capability.Id, check.IsChecked == true));
            };
            items.Add(capability, check);
            if (category == McpCapabilityCategory.Tools)
            {
                var label = new TextBlock { Text = (++toolNumber).ToString(CultureInfo.InvariantCulture), VerticalAlignment = VerticalAlignment.Center };
                toolNumbers.Add(capability, label);
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                row.Children.Add(label);
                row.Children.Add(check);
                panel.Children.Add(row);
            }
            else { panel.Children.Add(check); }
        }
    }

    private void ChangeSelection(Func<McpCapabilitySelection> change)
    {
        try
        {
            selection = change();
            selectionIssue.IsVisible = false;
        }
        catch (ArgumentException)
        {
            selectionIssue.Text = "This change exceeds the limit for individual choices. Use Enable all or Disable all to reset a group first.";
            selectionIssue.IsVisible = true;
        }
        catch (InvalidOperationException)
        {
            selectionIssue.Text = "This group can't accept another revision. Cancel and refresh the server list to check your saved choices.";
            selectionIssue.IsVisible = true;
        }
        RefreshSelections();
    }

    private void RefreshSelections()
    {
        draftRevision = checked(draftRevision + 1);
        readbackCurrent = null;
        updating = true;
        try
        {
            serverOff.IsVisible = server.IsChecked != true;
            foreach (var (capability, check) in items)
            { check.IsChecked = selection.IsEnabled(inventory.ServerId, capability.Kind, capability.Id); }
            foreach (var (category, summary) in summaries)
            {
                var saved = selection.Categories.SingleOrDefault(item =>
                    string.Equals(item.ServerId, inventory.ServerId, StringComparison.Ordinal) && item.Category == category);
                defaults[category].IsChecked = saved?.Enabled != false;
                summary.Text = inventory.Summary(category, selection);
            }
        }
        finally { updating = false; }
        displayed.SetSnapshot(inventory.Items.Select(capability =>
        {
            var selected = selection.IsEnabled(inventory.ServerId, capability.Kind, capability.Id);
            return new McpCapabilityRow(inventory.ServerId, inventory.ServerName, inventory.ServerName, "MCP",
                capability, selected, selected && server.IsChecked == true && capability.UnavailableReason is null,
                capability.UnavailableReason);
        }));
        ApplyCapabilityVisibility();
    }

    internal void FilterCapabilities(string? filter, McpCapabilityCategory? category)
    {
        readbackCurrent = null;
        displayed.ApplyFilter(filter, category);
        ApplyCapabilityVisibility();
    }

    internal void ClearCapabilityFilter()
    {
        readbackCurrent = null;
        displayed.ClearFilter();
        ApplyCapabilityVisibility();
    }

    private void ApplyCapabilityVisibility()
    {
        var visible = displayed.Visible.Select(row => row.Capability).ToHashSet();
        foreach (var (capability, check) in items) { check.IsVisible = visible.Contains(capability); }
        foreach (var (capability, label) in toolNumbers) { label.IsVisible = visible.Contains(capability); }
        foreach (var (category, panel) in categoryPanels)
        { panel.IsVisible = displayed.Category is null || displayed.Category == category; }
        CapabilityFilterSummary.Text = inventory.HasInventory ? displayed.CountText : string.Empty;
    }

    private void ReviewChanges()
    {
        reviewBinding = new();
        var binding = reviewBinding;
        var revision = draftRevision;
        static string State(bool enabled) => enabled ? "On" : "Off";
        var text = inventory.ServerName + "\nServer: " + State(inventory.ServerIncluded) + " -> " + State(server.IsChecked == true)
            + (inventory.HasInventory ? "\n\nAutomatically enable new items:\n" : "\nYour tool, resource and prompt selections are kept.");
        foreach (var category in defaults.Keys)
        {
            var before = inventory.Selection.Categories.SingleOrDefault(item =>
                string.Equals(item.ServerId, inventory.ServerId, StringComparison.Ordinal) && item.Category == category);
            var after = selection.Categories.SingleOrDefault(item =>
                string.Equals(item.ServerId, inventory.ServerId, StringComparison.Ordinal) && item.Category == category);
            text += category + ": " + State(before?.Enabled != false) + " -> " + State(after?.Enabled != false)
                + "; saved individual choices " + (before?.Items.Length ?? 0) + " -> " + (after?.Items.Length ?? 0) + "\n";
        }
        if (inventory.HasInventory)
        {
            text += "\nComplete discovered item selections:\n" + string.Join("\n", inventory.Items.Select(item =>
                item.Kind + ": " + item.Name + "\n" + item.Id + "\n"
                + State(inventory.Selection.IsEnabled(inventory.ServerId, item.Kind, item.Id)) + " -> "
                + State(selection.IsEnabled(inventory.ServerId, item.Kind, item.Id))));
        }
        text += $"\n\nThis changes only what {AssistantNameDisplay.Current.Name} can use on this device. No permissions or connections change. Review pending actions again.";
        review.Children.Clear();
        review.Children.Add(new TextBox
        {
            Text = text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            IsUndoEnabled = false,
            MinHeight = 350,
        });
        var confirm = new Button { Content = "Confirm Save of these preferences" };
        confirm.Click += (_, _) =>
        {
            using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Presentation);
            try
            {
                var answer = binding.Capture(true, () => revision == draftRevision);
                Close(new McpCapabilityChange(server.IsChecked == true, selection) { Answer = answer });
                input.Complete(HostOperationOutcome.Completed);
            }
            catch (InvalidOperationException exception)
            {
                completion.TrySetException(exception);
                Close();
                input.Complete(HostOperationOutcome.Failed);
            }
        };
        var back = new Button { Content = "Back to editing" };
        back.Click += (_, _) => { review.IsVisible = false; editor.IsVisible = true; };
        var cancel = new Button { Content = "Cancel without saving" };
        cancel.Click += (_, _) => Close();
        review.Children.Add(confirm);
        review.Children.Add(back);
        review.Children.Add(cancel);
        editor.IsVisible = false;
        review.IsVisible = true;
    }

    private MainViewModel.McpCapabilityVoiceTarget VoiceTarget(Func<bool> admitted)
    {
        bool Current() => !closed && presentation.IsPresented && admitted();
        return new(Current, (numbers, included) =>
        {
            var tools = inventory.Items.Where(item => item.Category == McpCapabilityCategory.Tools).ToArray();
            var visible = displayed.Visible.Select(row => row.Capability).ToHashSet();
            if (!Current() || numbers.Count == 0
                || numbers.Any(number => number <= 0 || number > tools.Length || !visible.Contains(tools[number - 1])))
            { throw new InvalidOperationException("Use only visible tool numbers from this MCP editor. Nothing was saved."); }
            foreach (var number in numbers)
            {
                var tool = tools[number - 1];
                selection = selection.SetItem(inventory.ServerId, tool.Kind, tool.Id, included);
            }
            RefreshSelections();
            ReviewChanges();
        }, () =>
        {
            var tools = inventory.Items.Where(item => item.Category == McpCapabilityCategory.Tools).ToArray();
            var included = tools.Count(item => selection.IsEnabled(inventory.ServerId, item.Kind, item.Id));
            return "Server " + inventory.ServerName + ". " + included.ToString(CultureInfo.InvariantCulture)
                + " tools included and " + (tools.Length - included).ToString(CultureInfo.InvariantCulture)
                + " excluded. Server " + (server.IsChecked == true ? "on" : "off") + ". New tools "
                + (defaults[McpCapabilityCategory.Tools].IsChecked == true ? "on" : "off")
                + ". This only changes which tools " + AssistantNameDisplay.Current.Name
                + " may consider; approvals and connections are unchanged. Say " + AssistantNameDisplay.Current.Name
                + ", confirm mcp capabilities to save, or use the editor's buttons.";
        }, current =>
        {
            readbackRevision = draftRevision;
            readbackCurrent = current;
        }, () => Current() && review.IsVisible && readbackRevision == draftRevision && readbackCurrent?.Invoke() == true,
        answer =>
        {
            if (!Current() || !review.IsVisible || readbackRevision != draftRevision || readbackCurrent?.Invoke() != true
                || !answer.Accepted || !answer.IsCurrent())
            { throw new InvalidOperationException("The MCP draft changed after readback. Review the current draft again."); }
            Close(new(server.IsChecked == true, selection) { Answer = answer });
        }) { ReviewBinding = () => reviewBinding ?? throw new InvalidOperationException("Review the current MCP draft first.") };
    }

    private void OnOwnerClosed(object? sender, EventArgs args) => Close();

    internal void Close(McpCapabilityChange? change = null)
    {
        if (closed) { return; }
        closed = true;
        Owner.Closed -= OnOwnerClosed;
        presentation.Dispose();
        displayed.ClearPrivate();
        foreach (var text in review.Children.OfType<TextBox>()) { text.Text = string.Empty; }
        Content = null;
        completion.TrySetResult(change);
        if (Owner is ResponseWindow primary)
        { Dispatcher.UIThread.Post(() => primary.RemoveNativeReview(this)); }
        else if (Owner is McpCapabilityManagerWindow) { Owner.Close(change); }
    }

    internal static Task<McpCapabilityChange?> ShowAsync(Window owner, INotifyPropertyChanged model,
        McpCapabilityInventory inventory, Func<bool> admitted, CancellationToken token)
        => ShowAsync(owner, model, McpCapabilityManagerView.FromInventory(inventory), admitted, token);

    internal static async Task<McpCapabilityChange?> ShowAsync(Window owner, INotifyPropertyChanged model,
        McpCapabilityManagerView inventory, Func<bool> admitted, CancellationToken token,
        string? filter = null, McpCapabilityCategory? category = null)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        { return await Dispatcher.UIThread.InvokeAsync(() => ShowAsync(owner, model, inventory, admitted, token, filter, category)); }
        token.ThrowIfCancellationRequested();
        if (!owner.IsVisible || !admitted()) { throw new OperationCanceledException("MCP capability presentation is unavailable.", token); }
        var adapter = owner is ResponseWindow ? null : new McpCapabilityManagerWindow(inventory);
        var window = adapter?.View ?? new McpCapabilityManagerEditorView(owner, inventory, admitted);
        window.FilterCapabilities(filter, category);
        void Check()
        {
            if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(Check); return; }
            if (!owner.IsVisible || !admitted() || token.IsCancellationRequested) { window.Close(); }
        }
        void ModelChanged(object? sender, PropertyChangedEventArgs args) => Check();
        void OwnerChanged(object? sender, AvaloniaPropertyChangedEventArgs args) => Check();
        void OwnerClosed(object? sender, EventArgs args) => window.Close();
        model.PropertyChanged += ModelChanged;
        owner.PropertyChanged += OwnerChanged;
        owner.Closed += OwnerClosed;
        using var cancellation = token.Register(() => Dispatcher.UIThread.Post(() => window.Close()));
        var voiceHost = inventory.HasInventory ? model as MainViewModel ?? (model as SessionsViewModel)?.McpCapabilityVoiceHost : null;
        var voiceTarget = window.VoiceTarget(admitted);
        try
        {
            voiceHost?.BindMcpCapabilityVoice(voiceTarget);
            McpCapabilityChange? change;
            if (owner is ResponseWindow primary)
            {
                primary.ShowNativeReview(window, "MCP capabilities - " + inventory.ServerName, window, admitted,
                    shown => { if (!shown) { window.Close(); } });
                window.presentation.Refresh();
#pragma warning disable VSTHRD003 // This factory owns this exact view's single-use review completion.
                change = await window.completion.Task;
#pragma warning restore VSTHRD003
            }
            else { change = await adapter!.ShowDialog<McpCapabilityChange?>(owner); }
            token.ThrowIfCancellationRequested();
            return admitted() && owner.IsVisible ? change : null;
        }
        finally
        {
            voiceHost?.ReleaseMcpCapabilityVoice(voiceTarget);
            model.PropertyChanged -= ModelChanged;
            owner.PropertyChanged -= OwnerChanged;
            owner.Closed -= OwnerClosed;
            window.Close();
        }
    }
}