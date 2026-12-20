using Avalonia.Controls;
using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private NativeViewLifetime? lifecyclePresentation;
    private SessionsViewModel? lifecycleModel;
    private long lifecycleInputRevision;

    private void BindSessionLifecycle()
    {
        BindSessionRowActions();
        BindLifecycleButton(MarkSessionDone, (model, current) => { model.ReviewSessionLifecycle(false, current); return Task.CompletedTask; });
        BindLifecycleButton(ChatMarkSessionDone, (model, current) => { model.ReviewSessionLifecycle(false, current); return Task.CompletedTask; });
        BindLifecycleButton(ResumeSession, (model, current) => { model.ReviewSessionLifecycle(true, current); return Task.CompletedTask; });
        BindLifecycleButton(ChatResumeSession, (model, current) => { model.ReviewSessionLifecycle(true, current); return Task.CompletedTask; });
        BindLifecycleButton(ResumeDoneConversation, (model, current) => { model.ReviewSessionLifecycle(true, current); return Task.CompletedTask; });
        BindLifecycleButton(DeleteSession, (model, current) => model.ReviewSidebarDeleteAsync(current));
        BindLifecycleButton(ChatDeleteSession, (model, current) => model.ReviewSidebarDeleteAsync(current));
        BindLifecycleButton(ConfirmSessionLifecycle, (model, current) => model.ConfirmSessionLifecycleAsync(current), confirmation: true);
        BindLifecycleButton(ConfirmSessionDelete, (model, current) => model.ConfirmSidebarDeleteAsync(current), confirmation: true);
        CancelSessionLifecycle.Click += (_, _) => observedModel?.CancelSidebarLifecycleReviews();
        CancelSessionDelete.Click += (_, _) => observedModel?.CancelSidebarLifecycleReviews();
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
            if (!IsConversationPresented) { observedModel?.CancelSidebarLifecycleReviews(); }
        };
        ConversationTabs.SelectionChanged += (_, _) => observedModel?.CancelSidebarLifecycleReviews();
        DataContextChanged += (_, _) => ObserveLifecycleModel();
        AddHandler(PointerPressedEvent, (_, args) =>
        {
            if (args.Source is Avalonia.Visual source
                && source.GetSelfAndVisualAncestors().OfType<Control>().Any(control => control.Classes.Contains("session-group")))
            { args.Handled = true; }
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, (_, args) =>
        {
            if (args.Source is Avalonia.Visual source
                && source.GetSelfAndVisualAncestors().OfType<Control>().Any(control => control.Classes.Contains("session-group")))
            { args.Handled = true; }
        }, RoutingStrategies.Tunnel);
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
        if (renameCurrent is not null && (!renameCurrent() || lifecycleModel is { HasSessionLifecycleReview: true }
            or { HasSessionDeleteReview: true }))
        { CloseSessionRename(); }
        if (args.PropertyName is nameof(SessionsViewModel.ComposerBody) && lifecycleModel is { } model
            && model.SessionLifecycleInputRevision != lifecycleInputRevision)
        {
            lifecycleInputRevision = model.SessionLifecycleInputRevision;
            model.CancelSidebarLifecycleReviews();
        }
    }

    private void BindLifecycleButton(Button button, Func<SessionsViewModel, Func<bool>, Task> action, bool confirmation = false)
    {
        Func<Task>? pending = null;
        button.AddHandler(PointerPressedEvent, (_, _) => pending = Capture(), RoutingStrategies.Tunnel);
        button.AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Space) { pending = Capture(); }
        }, RoutingStrategies.Tunnel);
        button.Click += async (_, _) =>
        {
            var execute = pending ?? Capture();
            pending = null;
            await (Operation = execute());
        };

        Func<Task> Capture()
        {
            var model = IsConversationPresented ? observedModel : null;
            var target = model?.SelectedSessionRecord;
            var navigation = model?.CaptureNavigationEligibility();
            var review = confirmation ? model?.CaptureSidebarReviewEligibility() : null;
            lifecyclePresentation?.Refresh();
            var presentation = lifecyclePresentation?.Capture();
            bool Current() => model is not null && ReferenceEquals(observedModel, model)
                && model.SelectedSessionRecord == target && navigation?.Invoke() == true && presentation?.Invoke() == true
                && (review?.Invoke() ?? true);
            return () =>
            {
                if (!Current()) { model?.ReportSessionLifecycleStale(); return Task.CompletedTask; }
                return action(model!, Current);
            };
        }
    }
}
