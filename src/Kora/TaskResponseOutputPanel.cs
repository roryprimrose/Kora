using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.VisualTree;

namespace Kora;

internal sealed class TaskResponseOutputPanel : StackPanel
{
    private readonly ComboBox choices = new() { Name = "TaskOutputMode" };
    internal Task Operation { get; private set; } = Task.CompletedTask;
    internal event EventHandler? Dismissed;

    internal void FocusChoice()
    {
        choices.BringIntoView();
        choices.Focus();
    }

    public TaskResponseOutputPanel()
    {
        Spacing = 6;
        Children.Add(new TextBlock { Text = "How to reply to this message" });
        choices.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(SessionsViewModel.TaskOutputModes)));
        choices.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(SessionsViewModel.TaskOutputMode)) { Mode = BindingMode.TwoWay });
        choices.Bind(IsEnabledProperty, new Binding(nameof(SessionsViewModel.CanReviewTaskOutput)));
        AutomationProperties.SetName(choices, "Output for this one new task only; Inherit, VisualOnly, Hybrid or VoiceOnly");
        Children.Add(choices);
        var review = new Button { Name = "ReviewTaskOutput", Content = "Review message and reply mode" };
        review.Bind(IsEnabledProperty, new Binding(nameof(SessionsViewModel.CanReviewTaskOutput)));
        NativeSessionGesture.Bind(review, () =>
        {
            if (DataContext is not SessionsViewModel model) { return () => Task.CompletedTask; }
            var current = model.CaptureDraftPresentationEligibility();
            var input = model.SessionLifecycleInputRevision;
            var mode = model.TaskOutputMode;
            return () => IsEffectivelyVisible && ReferenceEquals(DataContext, model) && current()
                && model.CanReviewTaskOutput && input == model.SessionLifecycleInputRevision && mode == model.TaskOutputMode
                ? Operation = model.ReviewTaskOutputAsync() : Task.CompletedTask;
        });
        Children.Add(review);
        var text = new TextBox { IsReadOnly = true, IsUndoEnabled = false, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxHeight = 220 };
        text.Bind(TextBox.TextProperty, new Binding(nameof(SessionsViewModel.TaskOutputReviewText)));
        AutomationProperties.SetName(text, "Exact one-task output review with complete unchanged original input");
        Children.Add(text);
        var confirm = new Button { Name = "ConfirmTaskOutput", Content = "Send this message once" };
        confirm.Bind(IsEnabledProperty, new Binding(nameof(SessionsViewModel.CanConfirmTaskOutput)));
        var cancel = new Button { Name = "CancelTaskOutput", Content = "Cancel" };
        BindDecision(confirm, true);
        BindDecision(cancel, false);
        Children.Add(new WrapPanel { Children = { confirm, cancel } });
    }

    private void BindDecision(Button button, bool confirm)
    {
        NativeSessionGesture.Bind(button, () =>
        {
            if (DataContext is not SessionsViewModel model) { return () => Task.CompletedTask; }
            var current = model.CaptureDraftPresentationEligibility();
            var decision = model.CaptureTaskOutputDecision(confirm);
            return async () =>
            {
                if (!IsEffectivelyVisible || !ReferenceEquals(DataContext, model) || !current()
                    || confirm && !model.CanConfirmTaskOutput) { return; }
                var pending = decision();
                if (confirm || Operation.IsCompleted) { Operation = pending; }
                await pending;
                if (IsEffectivelyVisible && current() && ReferenceEquals(DataContext, model) && !model.CanConfirmTaskOutput)
                { Dismissed?.Invoke(this, EventArgs.Empty); }
            };
        });
    }
}
