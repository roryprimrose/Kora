using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private void BindContentSearch()
    {
        SearchClear.Attach(ContentQuery, "Clear search", () => (DataContext as SessionsViewModel)?.ClearContentSearch());
        SearchClear.Attach(ChatModelSearchBox, "Clear model search");
        SearchClear.Attach(HistoryQuery, "Clear activity search", () => observedModel?.ClearHistorySearchInputs());
        ContentQuery.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                (DataContext as SessionsViewModel)?.ClearContentSearch();
            }
            else if (args.Key == Key.Enter && DataContext is SessionsViewModel model)
            {
                args.Handled = true;
                if (Operation.IsCompleted) { Operation = model.ContentSearchOperation; }
            }
        };
        PreviousContentMatch.Click += (_, _) => StartContentMatchNavigation(previous: true);
        NextContentMatch.Click += (_, _) => StartContentMatchNavigation(previous: false);
        AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key != Key.F3 || DataContext is not SessionsViewModel { SelectedContentOccurrence: not null }) { return; }
            args.Handled = true;
            StartContentMatchNavigation(args.KeyModifiers.HasFlag(KeyModifiers.Shift));
        }, RoutingStrategies.Bubble);
        ToggleSessionSearch.IsCheckedChanged += (_, _) =>
        {
            if (ToggleSessionSearch.IsChecked != true) { observedModel?.ClearContentSearch(); return; }
            Dispatcher.UIThread.Post(() =>
            {
                if (ToggleSessionSearch.IsChecked == true && ContentQuery.IsEffectivelyVisible) { ContentQuery.Focus(); }
            }, DispatcherPriority.Input);
        };
        DetachedFromVisualTree += (_, _) => (DataContext as SessionsViewModel)?.ClearContentSearch();
    }
    private void StartContentMatchNavigation(bool previous)
    {
        if (!Operation.IsCompleted || DataContext is not SessionsViewModel model) { return; }
        Operation = MoveContentMatchFromInputAsync(model, previous);
    }

    private async Task MoveContentMatchFromInputAsync(SessionsViewModel model, bool previous)
    {
        try
        {
            await model.MoveContentMatchAsync(previous);
            if (ReferenceEquals(DataContext, model)) { RevealContentOccurrence(); }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or UnauthorizedAccessException or OperationCanceledException)
        { model.ReportDetailPresentationFailure(exception); }
    }

    private void RevealContentOccurrence()
    {
        if (DataContext is not SessionsViewModel model || model.SelectedContentOccurrence is not { } match) { return; }
        UpdateLayout();
        var text = this.GetVisualDescendants().OfType<ContentSearchText>()
            .FirstOrDefault(control => ReferenceEquals(control.CurrentMatch, match) && control.IsEffectivelyVisible);
        if (text is null)
        {
            model.ReportNavigationStatus("The exact match loaded, but its text isn't visible. Select the session again to locate it.");
            return;
        }
        text.UpdateLayout();
        var rectangles = text.TextLayout.HitTestTextRange(match.Span.Start, match.Span.Length).ToArray();
        if (rectangles.Length == 0)
        {
            model.ReportNavigationStatus("The exact match loaded, but its position couldn't be shown. Select the session again.");
            return;
        }
        var presentation = ConversationPresentationRevision;
        bool Current() => ReferenceEquals(model.SelectedContentOccurrence, match)
            && ReferenceEquals(DataContext, model) && model.CanPresentDetails
            && presentation == ConversationPresentationRevision && text.IsEffectivelyVisible;
        Rect? Rectangle()
        {
            var current = text.TextLayout.HitTestTextRange(match.Span.Start, match.Span.Length).ToArray();
            return current.Length == 0 ? null : current[0];
        }
        conversationReader.RevealContentMatch(text, Rectangle, Current);
        if (Current() && text.Focus()) { return; }
        model.ReportNavigationStatus("The exact match loaded, but keyboard focus couldn't move to it. Select the session again.");
    }
}
