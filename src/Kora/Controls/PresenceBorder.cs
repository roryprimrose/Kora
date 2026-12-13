using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.VisualTree;

using Kora.Application.Visuals;
using Kora.Core;

namespace Kora.Controls;

public sealed class PresenceBorder : Border, IDisposable
{
    public static readonly StyledProperty<AssistantState> StateProperty =
        AvaloniaProperty.Register<PresenceBorder, AssistantState>(nameof(State), AssistantState.Information);

    private readonly PresenceRenderLoop loop;
    private readonly List<Visual> ancestors = [];
    private PresenceAnimation animation = new(AssistantState.Information);
    private AssistantState previousState = AssistantState.Information;
    private bool attached;
    private bool transitioning;
    private bool disposed;

    public PresenceBorder()
        : this(new DispatcherPresenceFrameScheduler())
    {
    }

    internal PresenceBorder(IPresenceFrameScheduler scheduler)
    {
        loop = new PresenceRenderLoop(scheduler, CanRender, UpdateFrame,
            () => transitioning ? PresenceRenderLoop.ActiveInterval : null);
    }

    public AssistantState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (disposed) { return; }
        attached = true;
        foreach (var ancestor in this.GetVisualAncestors())
        {
            ancestors.Add(ancestor);
            ancestor.PropertyChanged += OnAncestorPropertyChanged;
        }
        loop.Wake();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        attached = false;
        loop.Stop();
        UnsubscribeAncestors();
        base.OnDetachedFromVisualTree(e);
    }

    public void Dispose()
    {
        disposed = true;
        loop.Dispose();
        UnsubscribeAncestors();
    }

    private void UnsubscribeAncestors()
    {
        foreach (var ancestor in ancestors)
        {
            ancestor.PropertyChanged -= OnAncestorPropertyChanged;
        }
        ancestors.Clear();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (loop is not null && (change.Property == StateProperty || change.Property == IsVisibleProperty
            || change.Property == OpacityProperty || change.Property == BoundsProperty
            || string.Equals(change.Property.Name, "ActualThemeVariant", StringComparison.Ordinal)))
        {
            loop.Wake();
        }
    }

    private void OnAncestorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == IsVisibleProperty || change.Property == OpacityProperty
            || change.Property == Window.WindowStateProperty)
        {
            loop.Wake();
        }
    }

    private bool CanRender() => !disposed && attached && IsEffectivelyVisible && Opacity > 0
        && Bounds.Width > 0 && Bounds.Height > 0
        && ancestors.TrueForAll(static ancestor => ancestor.IsVisible && ancestor.Opacity > 0
            && ancestor is not Window { WindowState: WindowState.Minimized });

    private void UpdateFrame(TimeSpan elapsed, bool resumed, bool isWake)
    {
        if (resumed) { animation = new PresenceAnimation(State); }
        var stateChanged = previousState != State;
        var previousColor = animation.Current.Color;
        animation.Advance(stateChanged ? previousState : State, false, 0, elapsed);
        if (stateChanged) { animation.Advance(State, false, 0, TimeSpan.Zero); }
        previousState = State;
        transitioning = stateChanged || animation.Current.Color != previousColor;
        var color = animation.Current.Color.ForTheme(ActualThemeVariant == ThemeVariant.Light);
        var resolved = Color.FromRgb(color.Red, color.Green, color.Blue);
        if (BorderBrush is not ISolidColorBrush brush || brush.Color != resolved)
        {
            BorderBrush = new ImmutableSolidColorBrush(resolved);
        }
    }
}
