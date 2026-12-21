using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Kora;

internal static class NativeSessionGesture
{
    // Capture on press, not release: a changed selection or replacement review cannot inherit the gesture.
    internal static void Bind(Button button, Func<Func<Task>> capture)
    {
        Func<Task>? pending = null;
        button.AddHandler(InputElement.PointerPressedEvent, (_, _) => pending = capture(), RoutingStrategies.Tunnel);
        button.AddHandler(InputElement.KeyDownEvent, (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Space) { pending = capture(); }
        }, RoutingStrategies.Tunnel);
        button.Click += async (_, _) =>
        {
            var execute = pending ?? capture();
            pending = null;
            await execute();
        };
    }
}
