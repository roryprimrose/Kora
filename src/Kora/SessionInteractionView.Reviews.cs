using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private TabItem? reviewSurface;
    internal event EventHandler? ReviewSurfaceChanged;
    internal bool HasReviewSurface => reviewSurface is not null;

    internal void ShowRequests()
    {
        FindActivity.IsChecked = false;
        ActivityList.IsVisible = false;
        WorkResults.IsVisible = true;
        AnswerReviews.IsVisible = false;
    }

    private void ShowRecordedActivity()
    {
        WorkResults.IsVisible = false;
        ActivityList.IsVisible = true;
        AnswerReviews.IsVisible = false;
    }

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
            CompletionNotices.IsVisible = false;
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
        ShowCompletionNotices.Click += (_, _) =>
        {
            ShowReviewTarget(activity: false);
            if (!IsConversationPresented) { return; }
            CompletionNotices.IsVisible = true;
            observedModel?.SetChatNoticeSurfaceOpen(true);
            CloseCompletionNotices.Focus();
        };
        CloseCompletionNotices.Click += (_, _) =>
        {
            CompletionNotices.IsVisible = false;
            observedModel?.SetChatNoticeSurfaceOpen(false);
        };
        EnableCompletionNotices.Click += async (_, _) => await Run(model => model.EnableCompletionNoticesAsync());
        EnableNotificationSpeech.Click += async (_, _) => await Run(model => model.EnableNotificationSpeechAsync());
        DisableCompletionNotices.Click += async (_, _) => await Run(model => model.DisableCompletionNoticesAsync());
        FindActivity.IsCheckedChanged += (_, _) =>
        {
            HistorySearch.IsVisible = FindActivity.IsChecked == true;
            if (HistorySearch.IsVisible) { HistoryQuery.Focus(); }
            else if (observedModel is { CanCancelHistorySearch: true } active) { active.CancelHistorySearch(); }
        };
        SearchHistory.Click += async (_, _) => await Run(model => model.SearchHistoryAsync());
        NextHistorySearch.Click += async (_, _) => await Run(model => model.SearchHistoryAsync(next: true));
        CancelHistorySearch.Click += (_, _) => observedModel?.CancelHistorySearch();
        ClearHistorySearch.Click += (_, _) => { observedModel?.ClearHistorySearchInputs(); HistoryQuery.Focus(); };
        HistoryQuery.KeyDown += async (_, args) =>
        {
            if (args.Key == Key.Enter && observedModel?.CanSearchHistory == true)
            {
                args.Handled = true;
                await Run(model => model.SearchHistoryAsync());
            }
            else if (args.Key == Key.Escape)
            {
                args.Handled = true;
                observedModel?.ClearHistorySearchInputs();
                HistoryQuery.Focus();
            }
        };
        WorkRecords.SelectionChanged += (_, _) =>
        {
            if (WorkResults.IsEffectivelyVisible) { observedModel?.SelectWorkRecord(WorkRecords.SelectedItem as SessionWorkRow); }
        };
        ReadQueue.Click += async (_, _) => await Run(model => model.RefreshWorkAsync());
        AnswerRemainingWork.Click += async (_, _) =>
        {
            var current = CaptureChatSource();
            if (current()) { await Run(model => model.ShowRemainingWorkAsync(current)); }
        };
        InspectWork.Click += async (_, _) => await Run(model => model.InspectWorkAsync());
        NativeSessionGesture.Bind(CancelQueueEntry, () => CaptureWorkDecision(remove: false));
        NativeSessionGesture.Bind(RemoveQueueEntry, () => CaptureWorkDecision(remove: true));
        NativeSessionGesture.Bind(ConversationKnowledgeSource, () =>
        {
            var current = CaptureChatSource();
            return () => current() && observedModel?.CanCompose == true
                ? Run(model => model.OpenKnowledgeSourceAsync(current, TopLevel.GetTopLevel(this) as Window)) : Task.CompletedTask;
        });
        BindLifecycleButton(ShowRetention, async (model, current) =>
        {
            ShowReviewTarget(activity: false);
            if (!current() || !HasReviewSurface) { return; }
            RevealRetention();
            await model.RefreshRetentionAsync();
        });
        CloseRetention.Click += (_, _) => CloseRetentionPanel();
        NativeSessionGesture.Bind(ReadExactRetention, () =>
        {
            var model = observedModel;
            var source = model?.CaptureListSearchVoiceAdmission();
            var visible = auditPresentation?.Capture();
            return () => model is { CanReadListedRetention: true } && ReferenceEquals(observedModel, model)
                && ReadExactRetention.IsEffectivelyVisible && source?.Invoke() == true && visible?.Invoke() == true
                ? Operation = ReadListedRetentionAsync(model, source) : Task.CompletedTask;
        });
        NativeSessionGesture.Bind(KeepSession, () => CaptureDecision(model => model.CaptureRetentionPreview(true)));
        NativeSessionGesture.Bind(OrdinaryRetention, () => CaptureDecision(model => model.CaptureRetentionPreview(false)));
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

    private async Task ReadListedRetentionAsync(SessionsViewModel model, Func<bool> source)
    {
        ShowReviewTarget(activity: false);
        if (!source() || !ReferenceEquals(observedModel, model) || !IsConversationPresented || !model.CanReadListedRetention) { return; }
        var revision = ConversationPresentationRevision;
        await model.ReadExactRetentionAsync(fromList: true);
        if (ReferenceEquals(observedModel, model) && IsConversationPresented && revision == ConversationPresentationRevision
            && model.CanRefreshRetention && model.SelectedSessionRecord is null)
        { RevealRetention(); }
    }

    private Func<Task> CaptureWorkDecision(bool remove)
    {
        var current = CaptureChatSource();
        var row = observedModel?.SelectedWorkRecord;
        var queue = row?.Queue;
        var task = row?.Task;
        return () =>
        {
            if (current() && WorkResults.IsEffectivelyVisible && row is not null && observedModel is { } model
                && ReferenceEquals(row, model.SelectedWorkRecord) && row.Queue == queue && row.Task == task
                && (remove ? model.CanRemoveQueueEntry : model.CanCancelWork))
            { return Operation = remove ? model.RemoveQueueEntryAsync() : model.CancelWorkAsync(); }
            observedModel?.ReportNavigationStatus("The request changed. Choose Refresh requests and select it again.");
            return Task.CompletedTask;
        };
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
