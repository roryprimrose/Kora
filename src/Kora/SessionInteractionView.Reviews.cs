using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private TabItem? reviewSurface;
    internal event EventHandler? ReviewSurfaceChanged;
    internal bool HasReviewSurface => reviewSurface is not null;

    internal void ShowReviewTarget(bool activity)
    {
        if (IsNarrow && narrowSidebarRequested) { OnToggleSessionSidebar(this, new RoutedEventArgs()); }
        if (IsNarrow && DetailsVisible) { OnShowChatPane(this, new RoutedEventArgs()); }
        ConversationTabs.SelectedItem = activity ? ActivityTab : ConversationTab;
        auditPresentation?.Refresh();
        UpdateChatReviewPresentation();
    }

    private void UpdateReviewSurface(bool visible)
    {
        var next = visible && !compactPresentation ? ConversationTabs.SelectedItem as TabItem : null;
        if (ReferenceEquals(next, reviewSurface)) { return; }
        var previous = reviewSurface;
        reviewSurface = next;
        ReviewSurfaceChanged?.Invoke(this, EventArgs.Empty);
        if (observedModel is not { } model) { return; }
        if (previous is not null)
        {
            CloseRetentionPanel();
            model.CancelSidebarLifecycleReviews();
            model.SetStopAndDeleteSurfaceOpen(false);
            model.SetStopAllSurfaceOpen(false);
            model.CancelAnswerRead();
            if (previous == ActivityTab)
            {
                AnswerReviews.IsVisible = false;
                model.RetireQueueReview();
                PendingCancellationEntries.SelectedItems?.Clear();
            }
        }
        model.SetChatNoticeSurfaceOpen(next == ActivityTab);
        if (next is not null)
        {
            model.SetStopAndDeleteSurfaceOpen(true);
            model.SetStopAllSurfaceOpen(next == ActivityTab);
        }
    }

    private void BindSessionReviews()
    {
        NativeSessionGesture.Bind(ConversationKnowledgeSource, () =>
        {
            var current = CaptureChatSource();
            return () => current() && observedModel?.CanCompose == true
                ? Run(model => model.OpenKnowledgeSourceAsync(current)) : Task.CompletedTask;
        });
        BindLifecycleButton(ShowRetention, async (model, current) =>
        {
            ShowReviewTarget(activity: false);
            if (!current() || !HasReviewSurface) { return; }
            RevealRetention();
            await model.RefreshRetentionAsync();
        });
        CloseRetention.Click += (_, _) => CloseRetentionPanel();
        BindLifecycleButton(KeepSession, (model, _) => { model.PreviewRetention(true); return Task.CompletedTask; });
        BindLifecycleButton(OrdinaryRetention, (model, _) => { model.PreviewRetention(false); return Task.CompletedTask; });
        NativeSessionGesture.Bind(ReviewRetentionApply, () =>
        {
            var current = CaptureChatSource();
            var revision = retentionRevision;
            bool Live() => current() && revision == Interlocked.Read(ref retentionRevision);
            return () => Live() ? Run(model => model.ReviewRetentionApplyAsync(Live)) : Task.CompletedTask;
        });
        NativeSessionGesture.Bind(ConfirmRetention, () => CaptureDecision(model => model.CaptureRetentionDecision(false)));
        NativeSessionGesture.Bind(ConfirmRetentionApply, () => CaptureDecision(model => model.CaptureRetentionDecision(true)));
        BindLifecycleButton(ReviewStopAndDelete, (model, _) => model.ReviewStopAndDeleteAsync());
        NativeSessionGesture.Bind(ConfirmStopAndDelete, () => CaptureDecision(model => model.CaptureStopAndDeleteDecision()));
        CancelStopAndDelete.Click += (_, _) => observedModel?.CancelStopAndDeleteReview();
        StopAllSubmittedWork.Click += async (_, _) => await Run(model => model.StopAllAsync());
        ReviewAnswers.Click += async (_, _) =>
        {
            if (reviewSurface != ActivityTab || observedModel?.CanReadConversation != true) { return; }
            AnswerReviews.IsVisible = !AnswerReviews.IsVisible;
            if (!AnswerReviews.IsVisible) { return; }
            await (Operation = AnswerReviews.ShowUnreviewedAsync());
            if (AnswerReviews.IsEffectivelyVisible) { AnswerReviews.BringIntoView(); }
        };
        ActivityNotices.SelectionChanged += (_, _) =>
        {
            if (ActivityNotices.SelectedItem is SessionsViewModel.ChatNotice notice)
            { observedModel?.SelectLocalEvent(notice.Source); }
        };
        PendingCancellationEntries.SelectionChanged += (_, _) =>
        {
            if (reviewSurface == ActivityTab && observedModel is { CanSelectPendingCancellation: true } model)
            { model.SelectPendingCancellationEntries(PendingCancellationEntries.SelectedItems?.OfType<SessionQueueEntry>().ToArray() ?? []); }
        };
        NativeSessionGesture.Bind(ReviewPendingCancellation, () =>
        {
            var current = CaptureChatSource();
            var selection = observedModel?.CaptureQueueCancellationInputEligibility();
            return () => current() && selection?.Invoke() == true
                ? Run(model => model.ReviewPendingCancellationAsync(current)) : Task.CompletedTask;
        });
        NativeSessionGesture.Bind(ConfirmPendingCancellation, () => CaptureDecision(model => model.CaptureQueueDecision(true)));
        NativeSessionGesture.Bind(DiscardPendingCancellation, () => CaptureDecision(model => model.CaptureQueueDecision(false)));
    }

    private long retentionRevision;

    internal void RevealRetention()
    {
        RetentionPanel.IsVisible = true;
        CloseRetention.BringIntoView();
        CloseRetention.Focus();
    }

    private void CloseRetentionPanel()
    {
        Interlocked.Increment(ref retentionRevision);
        RetentionPanel.IsVisible = false;
        observedModel?.RetireRetentionReview();
    }

    internal bool FocusNoticeResult()
    {
        if (reviewSurface != ActivityTab || observedModel?.SelectedLocalEvent is not { } selected) { return false; }
        var origin = ActivityNotices.GetVisualDescendants().OfType<Button>().FirstOrDefault(button =>
            button.Name is "OpenNoticeResult" && button.DataContext is SessionsViewModel.ChatNotice notice
            && notice.Source == selected && button.IsEffectivelyVisible);
        if (origin is null) { return false; }
        origin.BringIntoView();
        return origin.Focus();
    }
}
