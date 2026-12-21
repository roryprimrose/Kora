using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private void BindContentSearch()
    {
        SearchList.Click += async (_, _) => await Run(model => model.SearchListAsync());
        NextListSearch.Click += async (_, _) => await Run(model => model.SearchListAsync(next: true));
        CancelListSearch.Click += (_, _) => observedModel?.CancelListSearch();
        ClearListSearch.Click += (_, _) => { observedModel?.ClearListSearch(); ListQuery.Focus(); };
        ListQuery.KeyDown += async (_, args) =>
        {
            if (args.Key == Key.Enter && observedModel is { CanSearchList: true } model)
            {
                args.Handled = true;
                await (Operation = model.SearchListAsync());
            }
            else if (args.Key == Key.Escape)
            {
                args.Handled = true;
                observedModel?.ClearListSearch();
                ListQuery.Focus();
            }
        };
        SearchSessionNames.IsCheckedChanged += (_, _) =>
        {
            if (SearchSessionNames.IsChecked == true)
            {
                if (observedModel?.HasContentSearch == true) { observedModel.ClearContentSearch(); }
                ListQuery.Focus();
            }
            else { observedModel?.ClearListSearch(); ContentQuery.Focus(); }
        };
        ClearContentSearch.Click += (_, _) => ClearSearch();
        CancelContentSearch.Click += (_, _) => ClearSearch();
        ContentQuery.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) { args.Handled = true; ClearSearch(); }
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
            if (args.Key != Key.F3 || DataContext is not SessionsViewModel { HasContentSearch: true }) { return; }
            args.Handled = true;
            StartContentMatchNavigation(args.KeyModifiers.HasFlag(KeyModifiers.Shift));
        }, RoutingStrategies.Bubble);
        ToggleSessionSearch.IsCheckedChanged += (_, _) =>
        {
            if (ToggleSessionSearch.IsChecked == true) { return; }
            if (SearchSessionNames.IsChecked == true) { SearchSessionNames.IsChecked = false; }
            else { observedModel?.ClearContentSearch(); }
        };
        DetachedFromVisualTree += (_, _) => (DataContext as SessionsViewModel)?.ClearContentSearch();

        void ClearSearch()
        {
            (DataContext as SessionsViewModel)?.ClearContentSearch();
            ContentQuery.Focus();
        }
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
