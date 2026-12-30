using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Selection;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;

using Kora.Application.Tools;

namespace Kora;

internal sealed class CustomizationDiscoveryWindow : Window
{
    internal ListBox Sources { get; } = new() { SelectionMode = SelectionMode.Multiple, Height = 160 };
    internal ComboBox Targets { get; } = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    internal TextBox Request { get; } = new() { AcceptsReturn = true, MinHeight = 44, MaxHeight = 80, IsUndoEnabled = false };
    internal TextBox Preview { get; } = new() { AcceptsReturn = true, IsReadOnly = true, Height = 260, IsUndoEnabled = false };
    internal TextBox Result { get; } = new() { AcceptsReturn = true, IsReadOnly = true, Height = 150, IsUndoEnabled = false };
    internal TextBlock Status { get; } = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    internal Button Confirm { get; } = new() { Content = "Share only this reviewed metadata for ONE local answer", IsEnabled = false };
    internal RadioButton AskOnly { get; } = new() { Content = "Ask about the selected items", IsChecked = true };
    internal RadioButton ProposeAgent { get; } = new() { Content = "Suggest one agent" };
    internal Button ReviewAgent { get; } = new() { Content = "Review customization recommendation", IsEnabled = false };
    internal RadioButton ProposeSkill { get; } = new() { Content = "Choose one registered, single-file skill that uses no tools" };
    internal Button ReadSkill { get; } = new() { Content = "Authorize exact selected skill source read and revision review", IsEnabled = false };
    internal Button ReadSkillByVoice { get; } = new() { Content = "Hear exact selected skill read scope and answer consent by voice", IsEnabled = false };
    internal TextBox SkillReview { get; } = new() { AcceptsReturn = true, IsReadOnly = true, Height = 240, IsUndoEnabled = false };
    internal Button EnableSkill { get; } = new() { Content = "Enable only this reviewed skill revision once", IsEnabled = false };
    internal Button PrepareSkill { get; } = new() { Content = "Review frozen original task invocation", IsEnabled = false };
    internal TextBox SkillConfirmation { get; } = new() { AcceptsReturn = true, IsReadOnly = true, Height = 160, IsUndoEnabled = false };
    internal Button InvokeSkill { get; } = new() { Content = "Confirm exact selected skill for the unchanged original task", IsEnabled = false };

    internal CustomizationDiscoveryWindow(Action<string> run)
    {
        Title = "Find a customization";
        Width = 880;
        Height = 950;
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = CustomizationDiscoverySnapshot.Disclosure, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        Add("Refresh supported source choices (no definition bodies)", "Sources");
        panel.Children.Add(new TextBlock { Text = "Select 1-6 exact sources. Paths here are PRIVATE chooser labels, never shared metadata." });
        panel.Children.Add(Sources);
        Add("Refresh existing Active conversations", "Targets");
        Add("Next conversation page", "NextTargets");
        panel.Children.Add(Targets);
        panel.Children.Add(new TextBlock { Text = "Original question (retained in the explicitly selected conversation)" });
        panel.Children.Add(Request);
        panel.Children.Add(new TextBlock { Text = "Choose what to ask. A suggestion doesn't enable or run anything." });
        var choices = new StackPanel();
        choices.Children.Add(AskOnly);
        choices.Children.Add(ProposeAgent);
        choices.Children.Add(ProposeSkill);
        panel.Children.Add(choices);
        Add("Read selected primary metadata and preview exact shared fields", "Review");
        var spokenRead = Add("Hear selected skill metadata read scope and answer consent by voice", "ReviewByVoice");
        spokenRead.Bind(IsVisibleProperty, new Binding(nameof(RadioButton.IsChecked)) { Source = ProposeSkill });
        panel.Children.Add(Preview);
        panel.Children.Add(Confirm);
        Confirm.Click += (_, _) => run("Confirm");
        Add("Cancel / close and join owned work", "Close");
        panel.Children.Add(Status);
        panel.Children.Add(Result);
        panel.Children.Add(ReviewAgent);
        ReviewAgent.Click += (_, _) => run("ReviewAgent");
        panel.Children.Add(ReadSkill);
        panel.Children.Add(ReadSkillByVoice);
        panel.Children.Add(SkillReview);
        panel.Children.Add(EnableSkill);
        panel.Children.Add(PrepareSkill);
        panel.Children.Add(SkillConfirmation);
        panel.Children.Add(InvokeSkill);
        foreach (var step in new[] { Confirm, ReviewAgent, ReadSkill, ReadSkillByVoice, EnableSkill, PrepareSkill, InvokeSkill })
        {
            step.Bind(IsVisibleProperty, step.GetObservable(IsEnabledProperty));
        }
        foreach (var details in new[] { Preview, Result, SkillReview, SkillConfirmation })
        {
            details.Bind(IsVisibleProperty, new Binding(nameof(TextBox.Text)) { Source = details, Converter = StringConverters.IsNotNullOrEmpty });
        }
        ReadSkill.Click += (_, _) => run("ReadSkill");
        ReadSkillByVoice.Click += (_, _) => run("ReadSkillByVoice");
        EnableSkill.Click += (_, _) => run("EnableSkill");
        PrepareSkill.Click += (_, _) => run("PrepareSkill");
        InvokeSkill.Click += (_, _) => run("InvokeSkill");
        Content = new ScrollViewer { Content = panel };
        AutomationProperties.SetName(Sources, "Private exact source choices; paths are not shared");
        AutomationProperties.SetName(Targets, "Exact Active conversation");
        AutomationProperties.SetName(Request, "Original customization discovery question");
        AutomationProperties.SetName(Preview, "Complete frozen metadata fields shared for one local request");
        AutomationProperties.SetName(Result, "Genuine retained answer or terminal outcome");
        AutomationProperties.SetName(SkillReview, "Complete selected skill guidance, unchanged task, original channel, target and local budgets");
        AutomationProperties.SetName(SkillConfirmation, "Separate exact selected skill invocation confirmation");
        Button Add(string label, string action)
        {
            var button = new Button { Content = label };
            button.Click += (_, _) => run(action);
            panel.Children.Add(button);
            return button;
        }
    }

    internal void Clear()
    {
        Sources.ItemsSource = null;
        Targets.ItemsSource = null;
        Request.Text = Preview.Text = Result.Text = Status.Text = string.Empty;
        Confirm.IsEnabled = false;
        ReviewAgent.IsEnabled = false;
        ClearSkill();
    }

    internal void ClearSkill()
    {
        ReadSkill.IsEnabled = ReadSkillByVoice.IsEnabled = EnableSkill.IsEnabled = PrepareSkill.IsEnabled = InvokeSkill.IsEnabled = false;
        SkillReview.Text = SkillConfirmation.Text = string.Empty;
    }
}
