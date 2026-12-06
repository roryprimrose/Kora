using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Kora.Controls;

// Moves keyboard focus into an inline editor as soon as it appears, with its text selected so typing replaces it.
public static class FocusOnShow
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("IsEnabled", typeof(FocusOnShow));

    static FocusOnShow()
    {
        IsEnabledProperty.Changed.AddClassHandler<TextBox>((box, args) =>
        {
            box.AttachedToVisualTree -= OnAttached;
            if (args.NewValue is true) { box.AttachedToVisualTree += OnAttached; }
        });
        Visual.IsVisibleProperty.Changed.AddClassHandler<TextBox>((box, _) => FocusIfShown(box));
    }

    public static bool GetIsEnabled(TextBox control) => control.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(TextBox control, bool value) => control.SetValue(IsEnabledProperty, value);

    private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs args) => FocusIfShown((TextBox)sender!);

    private static void FocusIfShown(TextBox box)
    {
        if (!GetIsEnabled(box) || !box.IsVisible) { return; }
        Dispatcher.UIThread.Post(() =>
        {
            if (!box.IsEffectivelyVisible) { return; }
            box.Focus(NavigationMethod.Tab);
            box.SelectAll();
        }, DispatcherPriority.Loaded);
    }
}
