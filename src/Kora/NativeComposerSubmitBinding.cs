using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Kora;

internal static class NativeComposerSubmitBinding
{
    internal static void Bind(TextBox composer, Button submit, Func<bool> enterSubmits)
    {
        composer.AddHandler(InputElement.KeyDownEvent, (_, args) =>
        {
            if (args.Handled || args.Key != Key.Enter
                || !(args.KeyModifiers == KeyModifiers.Control
                    || args.KeyModifiers == KeyModifiers.None && enterSubmits())
                || !composer.IsKeyboardFocusWithin || !composer.IsEffectivelyEnabled || !composer.IsEffectivelyVisible
                || TopLevel.GetTopLevel(composer) is not Window { IsVisible: true } window
                || !ReferenceEquals(TopLevel.GetTopLevel(submit), window)
                || composer.GetVisualDescendants().OfType<TextPresenter>()
                    .FirstOrDefault(part => string.Equals(part.Name, "PART_TextPresenter", StringComparison.Ordinal)) is not { } presenter
                // Match TextBox's own preedit guard so Enter can commit IME text without sending it.
                || !string.IsNullOrEmpty(presenter.PreeditText))
            { return; }

            args.Handled = true;
            if (submit.IsEffectivelyEnabled && submit.IsEffectivelyVisible)
            { submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        }, RoutingStrategies.Tunnel);
    }
}
