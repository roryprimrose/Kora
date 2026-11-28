using Avalonia.Controls;

namespace Kora;

public sealed partial class ResponseWindow
{
    internal void ShowInlineQuestion(QuestionView view)
    {
        if (sessionWindowClosed || !viewModel.CanRevealPrivatePresentation || !IsVisible)
        { throw new InvalidOperationException("The original owning question workbench is not presented."); }
        if (InlineQuestions.Children.Contains(view)) { view.Activate(); return; }
        InlineQuestions.Children.Add(view);
        UpdateInlineQuestionsVisibility();
        view.Closed += OnInlineQuestionClosed;
        (SessionWorkspace.DataContext as SessionsViewModel)?.MarkAttention(
            view.State.Key.Request.SessionId, SessionAttentionReason.Question);
        UpdateLayout();
    }

    private void OnInlineQuestionClosed(object? sender, EventArgs args)
    {
        if (sender is not QuestionView view) { return; }
        view.Closed -= OnInlineQuestionClosed;
        InlineQuestions.Children.Remove(view);
        UpdateInlineQuestionsVisibility();
        var session = view.State.Key.Request.SessionId;
        if (!InlineQuestions.Children.OfType<QuestionView>().Any(other => other.State.Key.Request.SessionId == session))
        { (SessionWorkspace.DataContext as SessionsViewModel)?.ClearAttention(session, SessionAttentionReason.Question); }
    }

    // With a chat attached, questions live in it above the message box; hiding the chat withdraws them.
    private void MoveInlineQuestionsIntoChat()
    {
        InlineQuestionViewport.Content = null;
        WorkbenchContent.Children.Remove(InlineQuestionViewport);
        InlineQuestions.Margin = default;
        SessionWorkspace.FindControl<ContentControl>("QuestionHost")!.Content = InlineQuestions;
        UpdateInlineQuestionsVisibility();
    }

    private void UpdateInlineQuestionsVisibility()
    {
        var pending = InlineQuestions.Children.Count != 0;
        InlineQuestionViewport.IsVisible = pending;
        SessionWorkspace.FindControl<ContentControl>("QuestionHost")!.IsVisible = pending;
    }
}
