using Avalonia.Interactivity;

using Kora.Application.Presentation;

namespace Kora.Controls;

public sealed class ModelPickerRowEventArgs(RoutedEvent routedEvent, ChatModelRow row) : RoutedEventArgs(routedEvent)
{
    public ChatModelRow Row { get; } = row;
}
