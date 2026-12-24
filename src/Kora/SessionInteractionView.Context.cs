using Avalonia.Controls;
using Avalonia.VisualTree;

using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private IDisposable? sourceReview;
    private SessionsViewModel? chatReviewOwner;

    private void BindContextActions()
    {
        BindRequestChoices();
        NativeSessionGesture.Bind(ChooseTaskOutput, () =>
        {
            var current = CaptureChatSource();
            var input = observedModel?.SessionLifecycleInputRevision;
            return () =>
            {
                if (!current() || observedModel is not { CanReviewTaskOutput: true } model
                    || model.SessionLifecycleInputRevision != input) { return Task.CompletedTask; }
                ChatMenu.IsOpen = false;
                ShowReviewTarget(activity: false);
                if (!IsConversationPresented || observedModel != model) { return Task.CompletedTask; }
                TaskOutputOptions.IsVisible = true;
                TaskOutputPanel.FocusChoice();
                return Task.CompletedTask;
            };
        });
        TaskOutputPanel.Dismissed += (_, _) =>
        {
            if (!TaskOutputOptions.IsVisible) { return; }
            TaskOutputOptions.IsVisible = false;
            if (IsConversationPresented) { SessionComposer.Focus(); }
        };
        NativeSessionGesture.Bind(ReviewUnsent, () =>
        {
            var current = CaptureChatSource();
            var review = observedModel?.CaptureComposerRequestReview(current);
            return () => current() && review is not null ? Operation = review() : Task.CompletedTask;
        });
        NativeSessionGesture.Bind(DiscardComposer, () =>
        {
            var model = observedModel;
            var current = CaptureChatSource();
            var input = model?.SessionLifecycleInputRevision;
            return () => model is not null && current() && model.SessionLifecycleInputRevision == input && model.ComposerDirty
                ? Operation = model.DiscardComposerBufferAsync(current) : Task.CompletedTask;
        });
        NativeSessionGesture.Bind(ReloadOriginalMessages, () =>
        {
            var current = CaptureChatSource();
            return () => current() ? Run(model => model.ReadConversationAsync(admitted: current, repairTitle: false)) : Task.CompletedTask;
        });
        NativeSessionGesture.Bind(ConfirmFailedRetry, () => CaptureDecision(model => model.CaptureFailedRetryDecision()));
        NativeSessionGesture.Bind(ConfirmExpiredOrdinary, () => CaptureDecision(model => model.CaptureExpiredOrdinaryDecision(true)));
        NativeSessionGesture.Bind(SubmitInstruction, () => CaptureDecision(model => model.CaptureInstructionDecision()));
        CancelFailedRetry.Click += (_, _) => observedModel?.CancelFailedRetry();
        CancelExpiredOrdinary.Click += (_, _) => observedModel?.CancelExpiredOrdinary();
        CancelAnswerRead.Click += (_, _) => observedModel?.CancelAnswerRead();
        ClearInstruction.Click += (_, _) => CloseInstruction();
        ReviewInstruction.Click += async (_, _) =>
        {
            var current = CaptureChatSource();
            if (current()) { await Run(model => model.ReviewInstructionAsync(current)); }
        };
        foreach (var button in new[] { UseInstruction, SessionInstructionScopes, ReviewHistoryContext, OpenMixedContext, ShowMemories })
        {
            NativeSessionGesture.Bind(button, () =>
            {
                var current = CaptureChatSource();
                return () => current() && button.IsEffectivelyEnabled
                    ? Run(model => OpenSourceAsync(model, button)) : Task.CompletedTask;
            });
        }
        PresentationChanged += (_, _) => UpdateChatReviewPresentation();
        ToggleRoutineNotices.Click += async (_, _) => await Run(model => model.ToggleRoutineNoticesAsync());
    }

    private Func<bool> CaptureChatSource()
    {
        var model = observedModel;
        var source = model?.CaptureDraftPresentationEligibility();
        var presentation = auditPresentation?.Capture();
        var revision = ConversationPresentationRevision;
        return () => ReferenceEquals(model, observedModel) && source?.Invoke() == true
            && presentation?.Invoke() == true && revision == ConversationPresentationRevision;
    }

    private Func<Task> CaptureDecision(Func<SessionsViewModel, Func<Task>> capture)
    {
        var current = CaptureChatSource();
        var decide = observedModel is { } model ? capture(model) : null;
        return () => decide is not null && current() ? Operation = decide() : Task.CompletedTask;
    }

    private async Task OpenNoticeAsync(SessionsViewModel model, SessionsViewModel.ChatNotice notice, Button choice)
    {
        var current = CaptureChatSource();
        if (!current() || !ActivityTab.IsSelected || !choice.IsEffectivelyVisible || !model.ChatNotices.Contains(notice))
        { model.ReportNavigationStatus("This notice changed. Choose the current notice in Activity."); return; }
        model.SelectLocalEvent(notice.Source);
        if (model.SelectedLocalEvent != notice.Source || !model.CanControlLocalEvent) { return; }
        switch (choice.Name)
        {
            case "OpenNoticeQuestion" when notice.HasQuestion:
                await model.ReviewLocalEventAsync();
                if (current() && model.SelectedLocalEvent?.Event == notice.Source.Event && model.CanAnswerConversationNotice)
                { await model.AnswerConversationNoticeAsync(); }
                break;
            case "OpenNoticeResult" when notice.HasAnswer:
                await model.ReadExactNoticeResultAsync(() =>
                {
                    var original = ActivityNotices.GetVisualDescendants().OfType<Button>().FirstOrDefault(button =>
                        button.Name is "OpenNoticeResult" && notice.Equals(button.DataContext) && button.IsEffectivelyVisible);
                    if (!current() || original is null) { return false; }
                    original.BringIntoView();
                    return original.Focus();
                });
                break;
            case "LaterNotice": await model.DeferLocalEventAsync(); break;
            case "DismissNotice": await model.DismissLocalEventAsync(); break;
        }
    }

    private async Task ReviewMessageAsync(SessionsViewModel model, ConversationMessage source, Button choice)
    {
        var current = CaptureChatSource();
        if (!current() || !choice.IsEffectivelyVisible || !choice.IsEffectivelyEnabled
            || !model.ObservedConversationMessages.Any(item => ReferenceEquals(item, source)))
        { model.ReportSessionLifecycleStale(); return; }
        chatReviewOwner = model;
        model.SelectedAnswerRecord = source;
        switch (choice.Name)
        {
            case "ReadSelectedAnswer":
                await model.ReadSelectedAnswerAsync();
                break;
            case "ReviewFailedRetry":
                await model.ReviewFailedRetryAsync(current);
                if (current() && model.CanConfirmFailedRetry) { FailedRetryReview.BringIntoView(); FailedRetryReview.Focus(); }
                break;
            case "TryOnDevice":
                await OpenRequestModelAsync(model, failed: true);
                break;
            case "ReviewExpiredOrdinary":
                if (!model.CanReviewExpiredOrdinary) { model.ReportSessionLifecycleStale(); return; }
                await model.ReviewExpiredOrdinaryAsync(current);
                if (current() && model.CanConfirmExpiredOrdinary) { ExpiredOrdinaryReview.BringIntoView(); ExpiredOrdinaryReview.Focus(); }
                break;
            case "ReviewModelHistoryContext":
                await OpenSourceAsync(model, choice);
                break;
        }
    }

    private async Task OpenSourceAsync(SessionsViewModel model, Button button)
    {
        try
        {
            ChatMenu.IsOpen = false;
            ConversationTabs.SelectedItem = ConversationTab;
            chatReviewOwner = model;
            CloseInstruction();
            CloseChatMemory();
            CloseSourceReview();
            if (button == ShowMemories) { await OpenChatMemoryAsync(model); return; }
            if (button == SessionInstructionScopes) { model.OpenInstructionScope(); return; }
            if (button == UseInstruction)
            {
                await model.RefreshInstructionsAsync();
                if (chatReviewOwner != model || !IsConversationPresented) { return; }
                InstructionPanel.IsVisible = true;
                if (model.InstructionChoices.Count == 0) { ClearInstruction.Focus(); }
                else { InstructionSelection.Focus(); }
                return;
            }
            if (TopLevel.GetTopLevel(this) is not ResponseWindow owner || !IsConversationPresented)
            { throw new InvalidOperationException("The conversation is no longer visible."); }
            if (button == ReviewHistoryContext)
            {
                model.OpenHistoryContext();
                var view = new ConversationHistoryView(model, owner);
                sourceReview = view;
                view.CloseRequested += (_, _) => CloseSourceReview();
                view.Show();
            }
            else if (button == OpenMixedContext)
            {
                var current = CaptureChatSource();
                await model.ReadChatMemoriesAsync(device: false, current);
                if (!current() || !model.CanOpenMixedContext) { return; }
                model.OpenMixedContext();
                var view = new ReviewedContextView(model, owner);
                sourceReview = view;
                view.CloseRequested += (_, _) => CloseSourceReview();
                view.Show();
            }
            else
            {
                var current = CaptureChatSource();
                await model.OpenModelHistoryContextAsync(current);
                if (!current() || !model.HasModelHistoryContext) { model.ClearHistoryContext(); return; }
                var view = new ModelHistoryContextView(model, owner);
                sourceReview = view;
                view.CloseRequested += (_, _) => CloseSourceReview();
                view.Show();
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException)
        {
            CloseSourceReview();
            if (button == OpenMixedContext) { model.ReportMixedContextFailure(exception); }
            else { model.ReportModelHistoryContextFailure(exception); }
        }
    }

    private void UpdateChatReviewPresentation()
    {
        var visible = auditPresentation?.IsPresented == true;
        UpdateReviewSurface(visible && ReadingPanes.IsEffectivelyVisible && ConversationPane.IsEffectivelyVisible);
        if (!visible || !ConversationTab.IsSelected || !ReadingPanes.IsEffectivelyVisible) { RetireChatReviews(); }
    }

    internal void CloseSourceReview()
    {
        var previous = sourceReview;
        sourceReview = null;
        previous?.Dispose();
    }

    private void CloseInstruction()
    {
        if (!InstructionPanel.IsVisible) { return; }
        InstructionPanel.IsVisible = false;
        observedModel?.ClearInstructionReview();
    }

    private async Task OpenChatMemoryAsync(SessionsViewModel model)
    {
        var view = new ChatMemoryView(model, CaptureChatSource(), CloseChatMemory);
        ChatMemoryHost.Content = view;
        ChatMemoryHost.IsVisible = true;
        await view.ReadAsync(device: false);
    }

    private void CloseChatMemory()
    {
        if (ChatMemoryHost.Content is not ChatMemoryView view) { return; }
        ChatMemoryHost.Content = null;
        ChatMemoryHost.IsVisible = false;
        view.Retire();
    }

    private void RetireChatReviews()
    {
        var model = chatReviewOwner;
        chatReviewOwner = null;
        if (TaskOutputOptions.IsVisible)
        {
            TaskOutputOptions.IsVisible = false;
            observedModel?.CancelTaskOutputReview();
        }
        CloseProfileChoice();
        CloseInstruction();
        CloseChatMemory();
        CloseSourceReview();
        model?.RetireChatMessageReview();
    }
}
