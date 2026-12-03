using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

using Kora.Application.Infrastructure;
using Kora.Controls;

namespace Kora;

public sealed partial class CaptionDisplaySelector : UserControl
{
    private Window? owner;

    public CaptionDisplaySelector()
    {
        AvaloniaXamlLoader.Load(this);
        // Choosing a screen applies it straight away, like other settings; refreshed choices never apply themselves.
        SettingApply.SetCommand(this.FindControl<ComboBox>("DisplayChoice")!, new AsyncCommand(() =>
        {
            Select(reset: false);
            return Task.CompletedTask;
        }, exception => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception).Throw()));
        AttachedToVisualTree += OnAttached;
        DetachedFromVisualTree += OnDetached;
    }

    internal void Bind(SpeechCaptionWindowController controller) => DataContext = controller;
    private void OnReset(object? sender, RoutedEventArgs args) => Select(reset: true);

    private void Select(bool reset)
    {
        if (DataContext is SpeechCaptionWindowController controller && TopLevel.GetTopLevel(this) is Window owner)
        {
            controller.SelectFromNative(owner, reset);
        }
    }

    private void OnAttached(object? sender, VisualTreeAttachmentEventArgs args)
    {
        owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is not null) { owner.Closed += OnOwnerClosed; }
    }

    private void OnOwnerClosed(object? sender, EventArgs args)
    {
        if (DataContext is SpeechCaptionWindowController controller) { controller.InvalidateNativeChoices(); }
    }

    private void OnDetached(object? sender, VisualTreeAttachmentEventArgs args)
    {
        if (owner is not null) { owner.Closed -= OnOwnerClosed; owner = null; }
        RetireNativeChoices();
    }

    // A retained host hides rather than detaches this selector; either way a pending display choice must not survive.
    internal void RetireNativeChoices()
    {
        if (DataContext is SpeechCaptionWindowController controller) { controller.InvalidateNativeChoices(); }
    }
}