using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using System.ComponentModel;

using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Controls;

public sealed class FeedbackActionsView : WrapPanel, IDisposable
{
    public static readonly StyledProperty<MainViewModel?> ModelProperty =
        AvaloniaProperty.Register<FeedbackActionsView, MainViewModel?>(nameof(Model));
    public static readonly StyledProperty<SettingsFeedbackActions?> FeedbackProperty =
        AvaloniaProperty.Register<FeedbackActionsView, SettingsFeedbackActions?>(nameof(Feedback));
    public static readonly StyledProperty<Action<Exception>?> ReportFailureProperty =
        AvaloniaProperty.Register<FeedbackActionsView, Action<Exception>?>(nameof(ReportFailure));
    public static readonly StyledProperty<KoraConversationEntry?> EntryProperty =
        AvaloniaProperty.Register<FeedbackActionsView, KoraConversationEntry?>(nameof(Entry));
    public static readonly StyledProperty<Func<KoraConversationEntry, SettingsFeedbackActions?>?> FeedbackFactoryProperty =
        AvaloniaProperty.Register<FeedbackActionsView, Func<KoraConversationEntry, SettingsFeedbackActions?>?>(nameof(FeedbackFactory));

    private readonly List<PendingAction> pending = [];
    private SettingsFeedbackActions? renderedFeedback;
    private NativeViewLifetime? lifetime;
    private MainViewModel? lifetimeModel;
    private TextBlock? statusOwner;
    private SettingsFeedbackActions? statusFrame;
    private bool attached;
    private bool disposed;
    private long bindingRevision;

    public MainViewModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }
    public SettingsFeedbackActions? Feedback
    {
        get => GetValue(FeedbackProperty);
        set => SetValue(FeedbackProperty, value);
    }
    public Action<Exception>? ReportFailure
    {
        get => GetValue(ReportFailureProperty);
        set => SetValue(ReportFailureProperty, value);
    }
    public KoraConversationEntry? Entry
    {
        get => GetValue(EntryProperty);
        set => SetValue(EntryProperty, value);
    }
    public Func<KoraConversationEntry, SettingsFeedbackActions?>? FeedbackFactory
    {
        get => GetValue(FeedbackFactoryProperty);
        set => SetValue(FeedbackFactoryProperty, value);
    }

    public FeedbackActionsView()
    {
        Orientation = Orientation.Horizontal;
        AttachedToVisualTree += (_, _) => { if (!disposed) { attached = true; bindingRevision++; Render(); } };
        DetachedFromVisualTree += (_, _) =>
        {
            attached = false;
            RetireStatusFeedback();
            Retire();
        };
    }

#pragma warning disable VSTHRD003 // Observe only this view's retained native operations through their final cleanup.
    public Task WhenIdleAsync() => Task.WhenAll(pending.Select(action => action.Completion.Task));
#pragma warning restore VSTHRD003

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        attached = false;
        RetireStatusFeedback();
        Retire();
        Children.Clear();
        GC.SuppressFinalize(this);
    }

    public void SetStatusFeedback(TextBlock status, string text, IReadOnlyList<ResponseAction> actions, Func<bool> sourceCurrent)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(sourceCurrent);
        ObjectDisposedException.ThrowIf(disposed, this);
        ClearStatusBinding();
        status.Text = text;
        statusOwner = status;
        status.PropertyChanged += OnStatusChanged;
        var model = Model;
        SettingsFeedbackActions? frame = null;
        frame = new(actions, () => ReferenceEquals(statusOwner, status) && ReferenceEquals(Feedback, frame)
            && ReferenceEquals(Model, model) && string.Equals(status.Text, text, StringComparison.Ordinal) && sourceCurrent());
        statusFrame = frame;
        Feedback = frame;
    }

    private void OnStatusChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (ReferenceEquals(sender, statusOwner) && args.Property == TextBlock.TextProperty)
        { RetireStatusFeedback(); }
    }

    private void RetireStatusFeedback()
    {
        var frame = statusFrame;
        ClearStatusBinding();
        if (frame is not null && ReferenceEquals(Feedback, frame)) { Feedback = null; }
    }

    private void ClearStatusBinding()
    {
        if (statusOwner is { } status) { status.PropertyChanged -= OnStatusChanged; }
        statusOwner = null;
        statusFrame = null;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty) { RetireStatusFeedback(); }
        else if (change.Property == FeedbackProperty && !ReferenceEquals(Feedback, statusFrame))
        { ClearStatusBinding(); }
        if (change.Property == ModelProperty || change.Property == FeedbackProperty
            || change.Property == ReportFailureProperty || change.Property == EntryProperty
            || change.Property == FeedbackFactoryProperty)
        {
            Retire();
            Render();
        }
    }

    private void Retire()
    {
        bindingRevision++;
        renderedFeedback = null;
        if (lifetimeModel is { } model) { model.PropertyChanged -= OnModelPropertyChanged; }
        lifetimeModel = null;
        if (lifetime is { } current)
        {
            current.PresentationChanged -= OnPresentationChanged;
            current.ActivationChanged -= OnActivationChanged;
            current.Dispose();
            lifetime = null;
        }
        CancelPending();
    }

    private void CancelPending()
    {
        foreach (var action in pending.ToArray())
        {
            try { action.Cancellation.Cancel(); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { action.Model.LogSettingsFeedbackFailure(exception); }
        }
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs args) => lifetime?.Refresh();
    private void OnPresentationChanged(object? sender, EventArgs args)
    {
        if (lifetime?.IsPresented != true) { CancelPending(); }
        UpdateEnabled();
    }
    private void OnActivationChanged(object? sender, EventArgs args) => UpdateEnabled();

    private void Render()
    {
        Children.Clear();
        if (!attached) { return; }
        var direct = Feedback;
        var entry = Entry;
        var factory = FeedbackFactory;
        if (direct is null && (entry is null || factory is null)) { return; }
        if (Model is not { } model)
        {
            Children.Add(new TextBlock
            {
                Text = Feedback?.Actions.Any(action => action.Kind == ResponseActionKind.OpenDiagnostics) == true
                    ? "The diagnostic link cannot open because this view is not connected to its host. No safe opening is available here."
                    : "Settings links cannot open because this view is not connected to its host. No safe opening is available here.",
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
            return;
        }
        SettingsFeedbackActions? feedback;
        try { feedback = direct ?? (entry is { } source && factory is { } create ? create(source) : null); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            model.LogSettingsFeedbackFailure(exception);
            ShowFailure();
            return;
        }
        renderedFeedback = feedback;
        if (feedback is null) { return; }
        var failureBinding = ReportFailure;
        Action<Exception> reportFailure = failureBinding ?? (_ =>
        {
            if (feedback.Actions.Any(action => action.Kind == ResponseActionKind.OpenDiagnostics))
            {
                model.ReportHostInteractionFailure("Diagnostics",
                    "Diagnostics could not be opened from this link. No related records were confirmed. You can keep typing.");
            }
            else { model.ShowSettingsFeedbackFailure(); }
        });
        var revision = bindingRevision;
        var window = TopLevel.GetTopLevel(this) as Window;
        if (window is null) { ShowFailure(); return; }
        lifetime = new(this, window, () => model.CanRevealPrivatePresentation);
        lifetimeModel = model;
        model.PropertyChanged += OnModelPropertyChanged;
        lifetime.PresentationChanged += OnPresentationChanged;
        lifetime.ActivationChanged += OnActivationChanged;
        foreach (var action in feedback.Actions)
        {
            var link = new HyperlinkButton
            {
                Content = new TextBlock { Text = action.Label, TextWrapping = TextWrapping.Wrap },
                Margin = new(0, 0, 8, 0),
                Padding = new(0),
                BorderThickness = new(0),
                MinHeight = 0,
                MinWidth = 0,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Top,
            };
            link.Bind(TemplatedControl.FontSizeProperty, this.GetObservable(TextElement.FontSizeProperty));
            bool Current() => attached && bindingRevision == revision && ReferenceEquals(Model, model)
                && ReferenceEquals(renderedFeedback, feedback) && ReferenceEquals(Feedback, direct)
                && ReferenceEquals(Entry, entry) && ReferenceEquals(FeedbackFactory, factory)
                && ReferenceEquals(ReportFailure, failureBinding) && ReferenceEquals(link.Parent, this)
                && feedback.IsCurrent && ReferenceEquals(TopLevel.GetTopLevel(this), window);
            AutomationProperties.SetName(link, action.Label);
            link.Click += (_, _) => Activate(model, feedback, reportFailure, action, Current);
            Children.Add(link);
        }
        UpdateEnabled();
    }

    private void UpdateEnabled()
    {
        foreach (var link in Children.OfType<HyperlinkButton>())
        { link.IsEnabled = attached && pending.Count == 0 && lifetime?.IsPresented == true && lifetime.IsActive; }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native click boundary awaits owned work and reports nonfatal failures through the captured owner.")]
    private async void Activate(MainViewModel model, SettingsFeedbackActions feedback,
        Action<Exception> reportFailure, ResponseAction action, Func<bool> bindingCurrent)
    {
        var native = lifetime;
        var admitted = pending.Count == 0 && native is { IsActive: true, IsPresented: true };
        var nativeCurrent = native?.Capture() ?? (() => false);
        var attempt = new PendingAction(model);
        pending.Add(attempt);
        UpdateEnabled();
        bool Current() => admitted && !attempt.Cancellation.IsCancellationRequested && nativeCurrent() && bindingCurrent();
        var ownedStarted = false;
        Exception? reportedException = null;
        void Report(Exception exception)
        {
            reportedException = exception;
            model.LogSettingsFeedbackFailure(exception);
            if (!Current()) { return; }
            try
            {
                reportFailure(exception);
                if (Current()) { ShowFailure(); }
            }
            catch (Exception publicationFailure) when (publicationFailure is not OutOfMemoryException)
            { model.LogSettingsFeedbackFailure(publicationFailure); }
        }
        void Complete()
        {
            pending.Remove(attempt);
            attempt.Cancellation.Dispose();
            attempt.Completion.TrySetResult();
            UpdateEnabled();
        }
        async Task ExecuteOwnedAsync()
        {
            ownedStarted = true;
            try
            {
                if (!Current() || native is null) { throw new InvalidOperationException("The visible Settings feedback binding changed."); }
                if (ReferenceEquals(feedback, model.ResponseFeedback) && TopLevel.GetTopLevel(this) is ResponseWindow response
                    && response.FindControl<TextBlock>("ResponseBodyText")?.Parent is { } body && ReferenceEquals(Parent, body))
                {
                    await feedback.ExecuteNativeAsync(model, action, Current, native.BeginNavigation, attempt.Cancellation.Token);
                }
                else { await feedback.ExecuteAsync(model, action, Current, native.BeginNavigation, attempt.Cancellation.Token); }
            }
            catch (OperationCanceledException) when (attempt.Cancellation.IsCancellationRequested) { throw; }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { Report(exception); throw; }
            finally { native?.EndNavigation(); Complete(); }
        }
        try
        {
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                () => model.RunNativeSettingsFeedbackOperationAsync(ExecuteOwnedAsync));
        }
        catch (OperationCanceledException) when (ownedStarted) { }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { if (!ReferenceEquals(reportedException, exception)) { Report(exception); } }
        finally
        { if (!ownedStarted) { Complete(); } }
    }

    private void ShowFailure()
    {
        Children.Clear();
        Children.Add(new TextBlock
        {
            Text = (renderedFeedback ?? Feedback)?.Actions.Any(action => action.Kind == ResponseActionKind.OpenDiagnostics) == true
                ? "Diagnostics could not be opened from this link. No related records were confirmed."
                : "Settings could not be opened. Use a link from the current visible message after its review and app access are available.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
    }

    private sealed class PendingAction(MainViewModel model)
    {
        internal CancellationTokenSource Cancellation { get; } = new();
        internal TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal MainViewModel Model { get; } = model;
    }
}
