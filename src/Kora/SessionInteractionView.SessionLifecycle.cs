using Avalonia.Controls;
using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private NativeViewLifetime? lifecyclePresentation;
    private SessionsViewModel? lifecycleModel;
    private long lifecycleInputRevision;

    private void BindSessionLifecycle()
    {
        BindSessionRowActions();
        BindLifecycleButton(ConversationPermissions, OpenConversationPermissionsAsync);
        BindLifecycleButton(ChatMarkSessionDone, (model, current, running) =>
            model.ChangeNativeLifecycleAsync(model.SelectedSessionRecord!, active: false, current, running));
        BindLifecycleButton(ResumeDoneConversation, (model, current) =>
            model.ChangeNativeLifecycleAsync(model.SelectedSessionRecord!, active: true, current));
        BindLifecycleButton(ChatDeleteSession, ShowDeleteQuestionAsync);
        DeleteQuestion.TrackOperation = operation => Operation = operation;
        DeleteQuestion.ReturnFocus = ConversationScroll;
        RowDeleteQuestion.TrackOperation = DeleteQuestion.TrackOperation;
        RowDeleteQuestion.Confirm = ConfirmRowDeletionAsync;
        SessionLayout.GotFocus += (_, _) =>
        {
            if (RowDeleteQuestion.IsEffectivelyVisible) { RowDeleteQuestion.FocusCancel(); }
        };
        AttachedToVisualTree += (_, _) =>
        {
            ObserveLifecycleModel();
            lifecyclePresentation?.Dispose();
            if (TopLevel.GetTopLevel(this) is not Window owner) { return; }
            lifecyclePresentation = new(this, owner, () => observedModel?.CanPresentDetails == true);
            lifecyclePresentation.PresentationChanged += (_, _) =>
            {
                if (lifecyclePresentation?.IsPresented != true) { observedModel?.CancelSidebarLifecycleReviews(); }
            };
        };
        DetachedFromVisualTree += (_, _) =>
        {
            observedModel?.CancelSidebarLifecycleReviews();
            if (lifecycleModel is not null) { lifecycleModel.PropertyChanged -= OnLifecycleModelChanged; }
            lifecycleModel = null;
            lifecyclePresentation?.Dispose();
            lifecyclePresentation = null;
        };
        PresentationChanged += (_, _) =>
        {
            lifecyclePresentation?.Refresh();
            if (observedModel?.HasRowDeleteReview == true ? !IsSessionSidebarPresented : !IsConversationPresented)
            { observedModel?.CancelSidebarLifecycleReviews(); }
        };
        ConversationTabs.SelectionChanged += (_, _) => observedModel?.CancelSidebarLifecycleReviews();
        DataContextChanged += (_, _) => ObserveLifecycleModel();
    }

    private async Task ConfirmRowDeletionAsync(SessionsViewModel model)
    {
        var presented = lifecyclePresentation?.Capture();
        await model.ConfirmRowDeleteAsync();
        if (!ReferenceEquals(observedModel, model) || presented?.Invoke() != true
            || !model.CanRead || model.HasSessionDeleteReview) { return; }
        if (model.SelectedListSession is { } selected && SessionListFor(selected).ContainerFromItem(selected) is { } row
            && row.IsEffectivelyVisible && row.Focus(NavigationMethod.Tab)) { return; }
        if (IsSessionSidebarPresented && model.Sessions.Count == 0) { NewConversation.Focus(NavigationMethod.Tab); }
    }

    private void ObserveLifecycleModel()
    {
        if (lifecycleModel is not null) { lifecycleModel.PropertyChanged -= OnLifecycleModelChanged; }
        lifecycleModel = DataContext as SessionsViewModel;
        lifecycleInputRevision = lifecycleModel?.SessionLifecycleInputRevision ?? 0;
        if (lifecycleModel is not null) { lifecycleModel.PropertyChanged += OnLifecycleModelChanged; }
    }

    private void OnLifecycleModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (renameCurrent is not null && (!renameCurrent() || lifecycleModel is { HasSessionDeleteReview: true }))
        { CloseSessionRename(); }
        if (args.PropertyName is nameof(SessionsViewModel.ComposerBody) && lifecycleModel is { } model
            && model.SessionLifecycleInputRevision != lifecycleInputRevision)
        {
            lifecycleInputRevision = model.SessionLifecycleInputRevision;
            model.CancelSidebarLifecycleReviews();
        }
    }

    private async Task ShowDeleteQuestionAsync(SessionsViewModel model, Func<bool> current)
    {
        if (IsNarrow && narrowSidebarRequested) { OnToggleSessionSidebar(this, new RoutedEventArgs()); }
        if (IsNarrow && DetailsVisible) { OnShowChatPane(this, new RoutedEventArgs()); }
        ConversationTabs.SelectedItem = ConversationTab;
        var revision = ConversationPresentationRevision;
        bool Presented() => current() && revision == ConversationPresentationRevision;
        if (!IsConversationPresented || !Presented()) { model.ReportSessionLifecycleStale(); return; }
        await model.ReviewNativeDeleteAsync(Presented);
    }

    private void BindLifecycleButton(Button button, Func<SessionsViewModel, Func<bool>, Task> action) =>
        BindLifecycleButton(button, (model, current, _) => action(model, current));

    private void BindLifecycleButton(Button button, Func<SessionsViewModel, Func<bool>, Kora.Application.Hosting.SessionConversationService.MarkDoneTarget?, Task> action)
    {
        NativeSessionGesture.Bind(button, () =>
        {
            var model = observedModel;
            var target = model?.SelectedSessionRecord;
            var running = button == ChatMarkSessionDone ? model?.CaptureMarkDoneTarget(target) : null;
            var navigation = model?.CaptureDraftPresentationEligibility();
            var input = model?.SessionLifecycleInputRevision;
            lifecyclePresentation?.Refresh();
            var presentation = lifecyclePresentation?.Capture();
            var revision = ConversationPresentationRevision;
            bool Current() => model is not null && target is not null && ReferenceEquals(observedModel, model)
                && model.SelectedSessionRecord == target && navigation?.Invoke() == true && presentation?.Invoke() == true;
            return () =>
            {
                if (!Current() || revision != ConversationPresentationRevision || input != model!.SessionLifecycleInputRevision)
                { model?.ReportSessionLifecycleStale(); return Task.CompletedTask; }
                CloseSessionRename();
                return Operation = action(model, Current, running);
            };
        });
    }
}
