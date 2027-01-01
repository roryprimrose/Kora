using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

using Kora.Controls;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Customizations;

namespace Kora;

// The editor pane's item actions: the Save split button, the item's ⋯ menu and the status lines they report through.
internal sealed partial class CustomizationView
{
    private static readonly string[] OwnedItemActions =
        ["Rename", "Restore previous version", "Compare with saved", "Check for problems", "Update from saved file"];
    private readonly Dictionary<string, MenuItem> menuItems = new(StringComparer.Ordinal);
    private readonly Button saveOptions = new() { Content = "▾", Margin = new(0, 2, 2, 2) };
    private readonly Button itemMenu = new() { Content = "⋯", Margin = new(2) };
    private readonly StackPanel renamePanel = new() { Orientation = Orientation.Horizontal, Spacing = 4, IsVisible = false };
    internal readonly TextBox RenameInput = new() { PlaceholderText = "new-name", MinWidth = 180 };
    private readonly StackPanel finishRenamePanel = new() { Orientation = Orientation.Horizontal, Spacing = 8, IsVisible = false };
    private readonly StackPanel builtInSkillPanel = new() { Orientation = Orientation.Horizontal, Spacing = 4, IsVisible = false };
    internal readonly Button RunBuiltInSkill = new() { Content = "Run", Margin = new(2) };
    internal readonly Button RunBuiltInSkillAgain = new() { Content = "Run again in the last session", Margin = new(2), IsEnabled = false };
    private readonly StackPanel powerShellWarning = new() { Orientation = Orientation.Horizontal, Spacing = 4, IsVisible = false };
    private readonly FeedbackActionsView powerShellFeedback = new();
    private long powerShellWarningRevision;
    internal readonly NamedTextBlock ValidationStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel bodyDictationHost = new();
    private CustomizationSource? shownSource;

    internal MenuItem ItemAction(string action) => menuItems[action];
    /// <summary>The item shown in the editor, whether it was picked in the list or opened by a command.</summary>
    internal CustomizationSource? ShownSource => shownSource;
    internal bool IsRenameVisible => renamePanel.IsVisible;
    internal bool IsFinishRenameVisible => finishRenamePanel.IsVisible;
    internal bool IsBuiltInSkillRunVisible => builtInSkillPanel.IsVisible;
    internal bool IsPowerShellWarningVisible => powerShellWarning.IsVisible;
    internal CustomizationBodyDictation? BodyDictation { get; private set; }
    internal readonly Button SharedSkills = new() { Content = "Shared skills (read only)", IsVisible = false };

    // Skills found in your profile folders are reviewed in their own read-only window, as before.
    private void AddSharedSkills(Panel panel, Action<string> run)
    {
        AutomationProperties.SetName(SharedSkills, "Review skills shared in your profile folders; nothing is run or changed");
        SharedSkills.Click += (_, _) => run("Shared skill sources");
        panel.Children.Add(SharedSkills);
    }

    private void AddSaveButtons(Panel panel, Action<string> run)
    {
        var save = new Button { Content = "Save", Margin = new(2, 2, 0, 2) };
        actions.Add("Save", save);
        save.Click += (_, _) => run("Save");
        AutomationProperties.SetName(save, "Save the changes to this item; you review them first");
        var copy = new MenuItem { Header = "Save as copy" };
        AutomationProperties.SetName(copy, "Save as a new Kora item; you choose its name first");
        copy.Click += (_, _) => ShowNamePrompt("Save a copy in Kora", "Save copy", "Save as copy",
            shownSource is null ? string.Empty : shownSource.Name.ToLowerInvariant() + "-copy");
        menuItems.Add("Save as copy", copy);
        saveOptions.Flyout = new MenuFlyout { Items = { copy } };
        AutomationProperties.SetName(saveOptions, "More ways to save");
        var split = new StackPanel { Orientation = Orientation.Horizontal };
        split.Children.Add(save);
        split.Children.Add(saveOptions);
        panel.Children.Add(split);
        saveSplit = split;
    }

    private void SetSaveAsCopyAvailable(bool available)
    {
        menuItems["Save as copy"].IsEnabled = available;
        saveOptions.IsEnabled = available;
    }

    private void AddItemMenu(Panel panel, Action<string> run)
    {
        var flyout = new MenuFlyout();
        foreach (var action in OwnedItemActions.Append("Delete").Append("Saved permissions"))
        {
            var item = new MenuItem { Header = action, IsVisible = action is "Delete" };
            item.Click += (_, _) =>
            {
                if (action is "Rename") { ShowRename(); }
                else { run(action); }
            };
            menuItems.Add(action, item);
            flyout.Items.Add(item);
        }
        AutomationProperties.SetName(itemMenu, "More actions for this item");
        ToolTip.SetTip(itemMenu, "More actions");
        itemMenu.Flyout = flyout;
        panel.Children.Add(itemMenu);
    }

    private void SetItemMenu(CustomizationSource? source, bool recovery, bool owned)
    {
        itemMenu.IsEnabled = source is not null;
        foreach (var action in OwnedItemActions)
        {
            menuItems[action].IsVisible = owned && (action is not "Restore previous version" || source?.Kind == CustomizationKind.Instruction);
            menuItems[action].IsEnabled = owned && !recovery;
        }
        if (!owned || recovery) { menuItems["Restore previous version"].IsEnabled = false; }
        else { menuItems["Restore previous version"].IsEnabled = restoreAvailable; }
        menuItems["Delete"].IsEnabled = source is not null && CustomizationDeletion.Supports(source) && !recovery;
    }

    private bool restoreAvailable;

    internal void SetSavedPermissionsVisible(bool visible) => menuItems["Saved permissions"].IsVisible = visible;

    /// <summary>Restore previous version is offered only after a save made in this window.</summary>
    internal void SetRestoreAvailable(bool available)
    {
        restoreAvailable = available;
        if (menuItems["Restore previous version"].IsVisible) { menuItems["Restore previous version"].IsEnabled = available; }
    }

    private void AddItemPanels(Panel header, Action<string> run)
    {
        renamePanel.Children.Add(new TextBlock { Text = "New name", VerticalAlignment = VerticalAlignment.Center });
        renamePanel.Children.Add(RenameInput);
        AutomationProperties.SetName(RenameInput, "New name for this item");
        AddButton(renamePanel, "Rename", "Rename", run);
        var cancelRename = new Button { Content = "Cancel", Margin = new(2) };
        cancelRename.Click += (_, _) => HideRename();
        renamePanel.Children.Add(cancelRename);
        header.Children.Add(renamePanel);

        var unfinished = new TextBlock
        {
            Text = "A rename didn't finish. Finish it before changing this item.",
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("KoraWarningBrush"),
        };
        finishRenamePanel.Children.Add(unfinished);
        AddButton(finishRenamePanel, "Finish rename", "Finish rename", run);
        header.Children.Add(finishRenamePanel);

        AutomationProperties.SetName(RunBuiltInSkill, "Run this built-in skill; you review what it does first");
        AutomationProperties.SetName(RunBuiltInSkillAgain, "Run this built-in skill again in the session it last ran in");
        RunBuiltInSkill.Click += (_, _) => run("Run built-in skill");
        RunBuiltInSkillAgain.Click += (_, _) => run("Run built-in skill again");
        builtInSkillPanel.Children.Add(RunBuiltInSkill);
        builtInSkillPanel.Children.Add(RunBuiltInSkillAgain);
        header.Children.Add(builtInSkillPanel);

        powerShellWarning.Children.Add(new TextBlock
        {
            Text = "This skill needs PowerShell, which is not ready. Open Readiness and use the PowerShell actions menu to check or prepare built-in skill setup.",
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("KoraWarningBrush"),
        });
        powerShellFeedback.Model = feedbackMain;
        powerShellWarning.Children.Add(powerShellFeedback);
        header.Children.Add(powerShellWarning);

        AutomationProperties.SetName(ValidationStatus, "Result of checking or comparing this item");
        AutomationProperties.SetLiveSetting(ValidationStatus, AutomationLiveSetting.Polite);
        header.Children.Add(ValidationStatus);
    }

    private void ShowRename()
    {
        if (shownSource is null) { return; }
        RenameInput.Text = shownSource.Name;
        renamePanel.IsVisible = true;
        RenameInput.Focus();
        RenameInput.SelectAll();
    }

    internal void HideRename()
    {
        renamePanel.IsVisible = false;
        RenameInput.Text = string.Empty;
    }

    internal void SetRenameRecovery(bool unfinished) => finishRenamePanel.IsVisible = unfinished;

    /// <summary>Shows Run for a selected built-in skill, and whether the PowerShell it needs isn't ready.</summary>
    internal void SetBuiltInSkillRun(bool available, bool lastSessionAvailable, bool powerShellMissing)
    {
        builtInSkillPanel.IsVisible = available;
        RunBuiltInSkillAgain.IsEnabled = available && lastSessionAvailable;
        powerShellWarning.IsVisible = available && powerShellMissing;
        var revision = ++powerShellWarningRevision;
        var original = shownSource;
        powerShellFeedback.Feedback = powerShellWarning.IsVisible && original is not null
            ? new SettingsFeedbackActions([new(ResponseActionKind.OpenSettings, "Open Readiness", "settings.readiness")],
                () => !disposed && revision == powerShellWarningRevision && ReferenceEquals(original, shownSource)
                    && powerShellWarning.IsVisible && IsNativePresented && feedbackMain.CanRevealPrivatePresentation)
            : null;
    }

    internal void SetBodyDictation(CustomizationBodyDictation owner)
    {
        BodyDictation = owner;
        bodyDictationHost.Children.Clear();
        bodyDictationHost.Children.Add(owner.Controls);
    }

    private void SetSourceToolsVisible(bool visible)
    {
        bufferFindPanel.IsVisible = visible;
        GoToLineButton.IsVisible = visible;
        if (!visible) { CancelGoToLine(); }
        documentPanel.FindAvailable = visible;
        documentPanel.GoToLineAvailable = visible;
    }

    private void ClearEditorTools()
    {
        RetireBufferFind(clearQuery: true);
        CancelGoToLine();
        HideRename();
        SetRenameRecovery(false);
        SetBuiltInSkillRun(false, false, false);
        SetRestoreAvailable(false);
        ValidationStatus.Text = string.Empty;
        shownSource = null;
    }
}
