using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using System.ComponentModel;

using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Artifacts;
using Kora.Core.Commands;

namespace Kora;

internal sealed class ReviewedContextView : UserControl, IDisposable
{
    private readonly SessionContextReviewPresentation presentation;
    private readonly SessionsViewModel state;
    private readonly PropertyChangedEventHandler synchronizeSelection;
    internal event EventHandler? CloseRequested;
    internal void Show() => presentation.Show();
    internal void Activate() => presentation.Show();
    internal void Close() => Dispose();
    internal Task Operation { get; private set; } = Task.CompletedTask;

    internal ReviewedContextView(SessionsViewModel model, Window owner)
    {
        state = model;
        DataContext = model;
        presentation = new(this, owner, model, () => model.HasMixedContext,
            model.ClearMixedContext, "Review one mixed-context answer");
        var synchronizing = false;
        var history = new ListBox
        {
            Name = "MixedHistory", MaxHeight = 140, SelectionMode = SelectionMode.Multiple,
            ItemTemplate = new FuncDataTemplate<SessionsViewModel.HistoryContextCandidate>((item, _) =>
                new TextBlock { Text = item is null ? string.Empty : (model.MixedHistoryChoices.ToList().IndexOf(item) + 1)
                    + ". " + item.Role + "\n" + item.Body, TextWrapping = Avalonia.Media.TextWrapping.Wrap }),
        };
        history.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.MixedHistoryChoices)));
        Avalonia.Automation.AutomationProperties.SetName(history, "Explicit whole earlier USER or ASSISTANT messages");
        history.SelectionChanged += (_, _) =>
        {
            if (!synchronizing)
            { model.SelectMixedHistory(history.SelectedItems?.OfType<SessionsViewModel.HistoryContextCandidate>().ToArray() ?? []); }
        };
        var instructions = new ComboBox
        {
            Name = "MixedInstruction", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            ItemTemplate = new FuncDataTemplate<ArtifactDefinition>((item, _) => new TextBlock
                { Text = item is null ? string.Empty : (model.MixedInstructionChoices.ToList().IndexOf(item) + 1) + ". " + item.Name }),
        };
        instructions.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.MixedInstructionChoices)));
        Avalonia.Automation.AutomationProperties.SetName(instructions, "One exact enabled owned instruction");
        instructions.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(model.MixedInstruction)) { Mode = BindingMode.TwoWay });
        var memories = new ListBox
        {
            Name = "MixedMemories", MaxHeight = 140, SelectionMode = SelectionMode.Multiple,
            ItemTemplate = new FuncDataTemplate<MemorySummary>((item, _) => new TextBlock
                { Text = item is null ? string.Empty : (model.MixedMemoryChoices.ToList().IndexOf(item) + 1)
                    + ". Session memory - " + LocalTimeDisplay.Format(item.CreatedAt) }),
        };
        memories.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.MixedMemoryChoices)));
        Avalonia.Automation.AutomationProperties.SetName(memories, "Explicit SESSION memory metadata subset; selection does not read content");
        memories.SelectionChanged += (_, _) =>
        {
            if (!synchronizing) { model.SelectMixedMemories(memories.SelectedItems?.OfType<MemorySummary>().ToArray() ?? []); }
        };
        var input = new TextBox { Name = "MixedRequest", AcceptsReturn = true, IsUndoEnabled = false,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 70 };
        input.Bind(TextBox.TextProperty, new Binding(nameof(model.MixedBody)) { Mode = BindingMode.TwoWay });
        Avalonia.Automation.AutomationProperties.SetName(input, "Unchanged new request for separate one-shot mixed-context confirmation");
        foreach (var control in new Control[] { history, instructions, memories, input })
        { control.Bind(IsEnabledProperty, new Binding(nameof(model.CanEditMixedContext))); }
        var review = new Button { Name = "ReviewMixedContext", Content = "Review complete sources and request" };
        review.Bind(IsEnabledProperty, new Binding(nameof(model.CanReviewMixedContext)));
        review.Command = new AsyncCommand(() => Operation = model.ReviewMixedContextAsync(), model.ReportMixedContextFailure);
        var confirm = new Button { Name = "ConfirmMixedContext", Content = "Confirm ONE local-only tool-free answer" };
        confirm.Bind(IsVisibleProperty, new Binding(nameof(model.MixedReviewText)) { Converter = StringConverters.IsNotNullOrEmpty });
        confirm.Bind(IsEnabledProperty, new Binding(nameof(model.CanConfirmMixedContext)));
        confirm.Command = new AsyncCommand(() => Operation = model.ConfirmMixedContextAsync(), model.ReportMixedContextFailure);
        var cancel = new Button { Name = "CancelMixedContext", Content = "Cancel review or use" };
        cancel.Bind(IsVisibleProperty, new Binding(nameof(model.ShowMixedCancellation)));
        cancel.Click += (_, _) => model.CancelMixedContext();
        var contributions = new ItemsControl
        {
            Name = "MixedContributions",
            ItemTemplate = new FuncDataTemplate<Kora.Application.Hosting.ReviewedContext.MixedContextContribution>((item, _) =>
            {
                if (item is null) { return new TextBlock(); }
                var omit = new Button { Content = "Omit this whole contribution and review again", IsVisible = item.CanOmit, Tag = item };
                omit.Bind(IsEnabledProperty, new Binding(nameof(model.CanEditMixedContext)));
                omit.Command = new AsyncCommand(() => Operation = OmitAndSynchronizeAsync(item), model.ReportMixedContextFailure);
                var row = new StackPanel { Spacing = 4 };
                row.Children.Add(new TextBlock { Text = (model.MixedContributions.ToList().IndexOf(item) + 1)
                    + ". " + item.Label, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
                row.Children.Add(omit);
                return row;
            }),
        };
        contributions.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.MixedContributions)));
        Avalonia.Automation.AutomationProperties.SetName(contributions, "Whole optional omissions and required context contributions");
        async Task OmitAndSynchronizeAsync(Kora.Application.Hosting.ReviewedContext.MixedContextContribution item)
        {
            await model.OmitMixedContributionAsync(item);
            Synchronize();
        }
        void Synchronize()
        {
            synchronizing = true;
            try
            {
                var selectedHistory = history.SelectedItems ?? throw new InvalidOperationException("The whole-history selection is unavailable.");
                var selectedMemories = memories.SelectedItems ?? throw new InvalidOperationException("The SESSION-memory selection is unavailable.");
                var historyRows = model.MixedHistoryChoices.Where(row => model.MixedSelectedHistory.Contains(row.Selection)).ToArray();
                var memoryRows = model.MixedMemoryChoices.Where(row => model.MixedSelectedMemories.Contains(row)).ToArray();
                if (!selectedHistory.Cast<SessionsViewModel.HistoryContextCandidate>().SequenceEqual(historyRows))
                {
                    selectedHistory.Clear();
                    foreach (var row in historyRows) { selectedHistory.Add(row); }
                }
                if (!selectedMemories.Cast<MemorySummary>().SequenceEqual(memoryRows))
                {
                    selectedMemories.Clear();
                    foreach (var row in memoryRows) { selectedMemories.Add(row); }
                }
            }
            finally { synchronizing = false; }
        }
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 10 };
        var guidance = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        guidance.Bind(TextBlock.TextProperty, new Binding(nameof(model.MixedGuidance)));
        guidance.Bind(IsVisibleProperty, new Binding(nameof(model.MixedGuidance)) { Converter = StringConverters.IsNotNullOrEmpty });
        panel.Children.Add(new TextBlock { Text = "Choose earlier messages, one enabled instruction and memories from this conversation. "
            + "If a list is empty, close this panel and check the conversation, Instructions in Customizations or the conversation's memories.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        foreach (var control in new Control[] { new TextBlock { Text = "Earlier messages" }, history,
            new TextBlock { Text = "Instruction" }, instructions, new TextBlock { Text = "Conversation memories" }, memories,
            new TextBlock { Text = "New message" }, input, review, guidance, confirm, cancel,
            ReadOnly(nameof(model.MixedReviewText), "Complete mixed-context review"), contributions,
            ReadOnly(nameof(model.MixedOutcome), "Genuine answer or explicit HOST failure"),
            ReadOnly(nameof(model.ConversationStatus), "Conversation status") })
        { panel.Children.Add(control); }
        Content = new ScrollViewer { Content = panel };
        var scope = new NameScope();
        NameScope.SetNameScope(this, scope);
        foreach (var control in new Control[] { history, instructions, memories, input, review, confirm, cancel, contributions })
        { scope.Register(control.Name!, control); }
        var close = new Button { Content = "Close context selection", Name = "CloseContextSelection" };
        close.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        panel.Children.Add(close);
        presentation.Closed += (_, _) => DataContext = null;
        synchronizeSelection = (_, args) =>
        {
            if (args.PropertyName is nameof(model.MixedHistoryChoices) or nameof(model.MixedMemoryChoices))
            { Synchronize(); }
        };
        model.PropertyChanged += synchronizeSelection;
    }

    public void Dispose()
    {
        state.PropertyChanged -= synchronizeSelection;
        presentation.Dispose();
    }

    private static TextBox ReadOnly(string property, string label)
    {
        var control = new TextBox { IsReadOnly = true, AcceptsReturn = true, IsUndoEnabled = false,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxHeight = 280 };
        Avalonia.Automation.AutomationProperties.SetName(control, label);
        control.Bind(TextBox.TextProperty, new Binding(property));
        control.Bind(IsVisibleProperty, property is nameof(SessionsViewModel.ConversationStatus)
            ? new Binding(nameof(SessionsViewModel.ShowsConversationStatus))
            : new Binding(property) { Converter = StringConverters.IsNotNullOrEmpty });
        return control;
    }

}
