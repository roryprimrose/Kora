using Avalonia.Controls;
using System.ComponentModel;

using Kora.Core.Hosting;

namespace Kora;

public sealed partial class ResponseWindow
{
    private readonly HashSet<QuestionView> sessionQuestions = [];
    private QuestionView[] sessionQuestionSnapshot = [];
    private SessionsViewModel? questionSessions;
    private Kora.Core.Storage.SessionWorkspaceEntry? questionSelection;

    internal bool CanUseSessionQuestion(NativeQuestionViewModel model) =>
        questionSessions?.CaptureQuestionSession(model.Key.Request).Invoke() == true
        && questionSessions.SelectedSessionRecord?.Authority.Generation == model.Question.SessionGeneration
        && IsSessionWorkspacePresented && viewModel.CanRevealPrivatePresentation;

    internal Func<bool> CaptureSessionQuestionInput(HostRequest request)
    {
        var selected = questionSessions?.CaptureQuestionSession(request) ?? (static () => false);
        var workspace = CaptureSessionWorkspacePresentation();
        var view = Volatile.Read(ref sessionQuestionSnapshot).FirstOrDefault(item => item.State.Key.Request == request);
        var native = view?.CaptureFocusLifetime() ?? (static () => false);
        return () => selected() && native() && view?.IsPresented == true
            && workspace()
            && viewModel.CanRevealPrivatePresentation;
    }

    internal void ShowSessionQuestion(QuestionView view)
    {
        if (sessionWindowClosed || !viewModel.CanRevealPrivatePresentation || questionSessions is null)
        { throw new InvalidOperationException("The original private session question workbench is unavailable."); }
        sessionQuestions.Add(view);
        Volatile.Write(ref sessionQuestionSnapshot, [.. sessionQuestions]);
        view.Closed += OnInlineQuestionClosed;
        questionSessions.MarkAttention(view.State.Key.Request.SessionId,
            view.State.IsApproval ? SessionAttentionReason.Approval : SessionAttentionReason.Question);
        if (CanUseSessionQuestion(view.State))
        {
            InlineQuestions.Children.Add(view);
            UpdateInlineQuestionsVisibility();
            view.PresentSelectedSession();
        }
        UpdateInlineQuestionsVisibility();
    }

    private void BindSessionQuestions(SessionsViewModel model)
    {
        questionSessions = model;
        questionSelection = model.SelectedSessionRecord;
        model.RememberAttentionSession(questionSelection);
        model.PropertyChanged += OnQuestionSessionChanged;
        Closed += (_, _) => model.PropertyChanged -= OnQuestionSessionChanged;
    }

    private void OnQuestionSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!string.Equals(args.PropertyName, nameof(SessionsViewModel.SelectedSessionRecord), StringComparison.Ordinal)
            || ReferenceEquals(questionSelection, questionSessions?.SelectedSessionRecord)) { return; }
        questionSessions?.RememberAttentionSession(questionSelection);
        questionSelection = questionSessions?.SelectedSessionRecord;
        questionSessions?.RememberAttentionSession(questionSelection);
        foreach (var view in sessionQuestions.ToArray())
        {
            if (InlineQuestions.Children.Contains(view))
            {
                view.State.RetireSelectedQuestionPresentation();
                RemoveNativeReview(view);
                InlineQuestions.Children.Remove(view);
            }
            if (view.State.HasPresentation && !view.State.Completion.IsCompleted && CanUseSessionQuestion(view.State))
            {
                InlineQuestions.Children.Add(view);
                UpdateInlineQuestionsVisibility();
                view.PresentSelectedSession();
            }
        }
        UpdateInlineQuestionsVisibility();
    }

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
        sessionQuestions.Remove(view);
        Volatile.Write(ref sessionQuestionSnapshot, [.. sessionQuestions]);
        InlineQuestions.Children.Remove(view);
        UpdateInlineQuestionsVisibility();
        var session = view.State.Key.Request.SessionId;
        if (!InlineQuestions.Children.OfType<QuestionView>().Concat(sessionQuestions)
            .Any(other => other.State.Key.Request.SessionId == session))
        {
            (SessionWorkspace.DataContext as SessionsViewModel)?.ClearAttention(session, SessionAttentionReason.Question);
            (SessionWorkspace.DataContext as SessionsViewModel)?.ClearAttention(session, SessionAttentionReason.Approval);
        }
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
