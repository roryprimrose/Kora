using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

using Kora.Application.Definitions;

namespace Kora;

// Side-by-side reviews for item changes, the passive Compare with saved window and the Update from saved file review.
internal sealed partial class CustomizationView
{
    private Window? activeComparison;
    private OwnedInstructionRebaseReviewWindow? activeRebase;

    /// <summary>Shows the complete current and proposed text with choices; closing the window chooses the last (cancel) choice.</summary>
    internal async Task<int> Choose(string title, string details, string? original, string? proposed,
        string[] choices, CancellationToken token, SpokenDecision? decision = null)
    {
        token.ThrowIfCancellationRequested();
        if (!Dispatcher.UIThread.CheckAccess())
        { return await Dispatcher.UIThread.InvokeAsync(() => Choose(title, details, original, proposed, choices, token, decision)); }
        if (!IsNativePresented) { throw new InvalidOperationException("The Customizations window is no longer shown."); }
        CancelReview();
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var dialog = new Window { Title = title, Width = 960, Height = 700, CanResize = true };
        var closing = false;
        dialog.Closing += (_, _) => closing = true;
        dialog.Deactivated += (_, _) => { if (!closing && !IsActive) { PresentationLost?.Invoke(); } };
        var root = new DockPanel { Margin = new(12) };
        var explanation = new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap };
        var disclosure = new ScrollViewer { Content = explanation, MaxHeight = 200 };
        DockPanel.SetDock(disclosure, Dock.Top);
        root.Children.Add(disclosure);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new(0, 10) };
        for (var index = 0; index < choices.Length; index++)
        {
            var answer = index;
            var button = new Button { Content = choices[index] };
            button.Click += (_, _) =>
            {
                try { decision?.CaptureNative(choices[answer], answer != choices.Length - 1); }
                catch (InvalidOperationException exception) { completion.TrySetException(exception); dialog.Close(); return; }
                completion.TrySetResult(answer); dialog.Close();
            };
            buttons.Children.Add(button);
        }
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        var sources = new Grid { ColumnDefinitions = new("*,*"), RowDefinitions = new("Auto,*") };
        sources.Children.Add(new TextBlock { Text = "Now", FontWeight = FontWeight.SemiBold });
        var changed = new TextBlock { Text = "After", FontWeight = FontWeight.SemiBold };
        Grid.SetColumn(changed, 1);
        sources.Children.Add(changed);
        var before = new TextBox { Text = original ?? "(new file)", IsReadOnly = true, AcceptsReturn = true, FontFamily = new("Consolas") };
        var after = new TextBox { Text = proposed ?? "(deleted)", IsReadOnly = true, AcceptsReturn = true, FontFamily = new("Consolas") };
        Avalonia.Automation.AutomationProperties.SetName(before, "Text now");
        Avalonia.Automation.AutomationProperties.SetName(after, "Text after this change");
        Grid.SetRow(before, 1);
        Grid.SetRow(after, 1);
        Grid.SetColumn(after, 1);
        sources.Children.Add(before);
        sources.Children.Add(after);
        root.Children.Add(sources);
        dialog.Content = root;
        dialog.KeyDown += (_, key) => { if (key.Key == Key.Escape) { key.Handled = true; dialog.Close(); } };
        dialog.Closed += (_, _) =>
        {
            before.Text = string.Empty; after.Text = string.Empty; explanation.Text = string.Empty;
            if (ReferenceEquals(review, dialog)) { review = null; }
            completion.TrySetResult(choices.Length - 1);
        };
        review = dialog;
        using var registration = token.Register(() => Dispatcher.UIThread.Post(dialog.Close));
        openingReview = true;
        try { dialog.Show(owner); dialog.Activate(); }
        finally { openingReview = false; }
        var target = decision is null ? null : BindDecision(decision, choices,
            () => ReferenceEquals(review, dialog) && dialog.IsVisible,
            choice => { completion.TrySetResult(Array.IndexOf(choices, choice)); dialog.Close(); });
        try { return await completion.Task; }
        finally
        {
            if (target is not null) { decision!.Main.ReleaseCustomizationHostedReview(target); }
            dialog.Close();
        }
    }

    /// <summary>Shows the saved and edited text side by side, each with its own Find. It closes when the item changes.</summary>
    internal void ShowComparison(string title, string details, string? saved, string draft, Func<bool> current)
    {
        if (!IsNativePresented || !current()) { return; }
        CloseComparison();
        var dialog = new Window { Title = title, Width = 1000, Height = 720, MinWidth = 640, MinHeight = 500 };
        var root = new DockPanel { Margin = new(12) };
        var explanation = new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(explanation, Dock.Top);
        root.Children.Add(explanation);
        var close = new Button { Content = "Close", Margin = new(0, 10) };
        close.Click += (_, _) => dialog.Close();
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(close);
        var panes = new Grid { ColumnDefinitions = new("*,*") };
        Func<bool>? eligibility = current;
        bool Current() => IsNativePresented && dialog.IsVisible && eligibility?.Invoke() == true;
        var before = new SnapshotComparisonFindPane("Saved", saved, Current, dialog.Close);
        var after = new SnapshotComparisonFindPane("Your changes", draft, Current, dialog.Close);
        Grid.SetColumn(after, 1);
        panes.Children.Add(before); panes.Children.Add(after);
        root.Children.Add(panes);
        dialog.Content = root;
        activeComparison = dialog;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        EventHandler tick = (_, _) => { if (!Current()) { dialog.Close(); } };
        timer.Tick += tick;
        dialog.KeyDown += (_, key) =>
        {
            if (key.Key == Key.Escape) { key.Handled = true; dialog.Close(); }
        };
        dialog.Closed += (_, _) =>
        {
            timer.Stop();
            timer.Tick -= tick;
            eligibility = null;
            before.Dispose(); after.Dispose(); explanation.Text = string.Empty;
            dialog.Content = null;
            if (ReferenceEquals(activeComparison, dialog)) { activeComparison = null; }
        };
        openingReview = true;
        try { dialog.Show(owner); }
        finally { openingReview = false; }
        if (!current())
        {
            // Opening events can retire the item before Avalonia finishes showing the window.
            dialog.Hide();
            dialog.Close();
        }
        else if (dialog.IsVisible) { timer.Start(); }
    }

    internal bool IsComparisonOpen => activeComparison is not null;

    internal void CloseComparison() => activeComparison?.Close();

    internal async Task<bool> ReviewRebase(OwnedDraftRebase proposal, string details, Func<bool> current, CancellationToken token,
        SpokenDecision? decision = null)
    {
        token.ThrowIfCancellationRequested();
        if (!Dispatcher.UIThread.CheckAccess())
        { return await Dispatcher.UIThread.InvokeAsync(() => ReviewRebase(proposal, details, current, token, decision)); }
        if (!IsNativePresented || !current()) { throw new InvalidOperationException("The Customizations window is no longer shown."); }
        var native = CapturePresentation();
        var dialog = new OwnedInstructionRebaseReviewWindow(proposal, details, () => native() && current());
        activeRebase = dialog;
        openingReview = true;
        Task<bool?> reply;
        try { reply = dialog.ShowDialog<bool?>(owner); }
        finally { openingReview = false; }
        if (!native() || !current())
        {
            dialog.Withdraw();
            await dialog.Withdrawal;
        }
        using var registration = token.Register(() => Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(activeRebase, dialog) && dialog.IsVisible) { dialog.Withdraw(); }
        }));
        var target = decision is null ? null : BindDecision(decision, ["Update from saved file", "Cancel"],
            () => ReferenceEquals(activeRebase, dialog) && dialog.IsVisible,
            choice => dialog.Answer(string.Equals(choice, "Update from saved file", StringComparison.Ordinal)));
        try { return await reply == true && current() && !token.IsCancellationRequested; }
        finally
        {
            if (target is not null) { decision!.Main.ReleaseCustomizationHostedReview(target); }
            dialog.Retire();
            if (ReferenceEquals(activeRebase, dialog)) { activeRebase = null; }
        }
    }

    private void CancelDecisions()
    {
        CloseComparison();
        activeRebase?.Withdraw();
    }
}
