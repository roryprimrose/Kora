using Avalonia.Interactivity;

using Kora.Application.ViewModels;

namespace Kora;

// Kora messages that aren't kept in a chat appear on one dismissible status line above the chat's message box.
public sealed partial class ResponseWindow
{
    private void ObserveKoraStatus(string? property)
    {
        if (string.Equals(property, nameof(MainViewModel.ResponseTitle), StringComparison.Ordinal)
            || string.Equals(property, nameof(MainViewModel.ResponseBody), StringComparison.Ordinal))
        {
            koraStatusDismissed = false;
            UpdateKoraStatusLine();
        }
        else if (string.Equals(property, nameof(MainViewModel.IsResponseInChat), StringComparison.Ordinal))
        { UpdateKoraStatusLine(); }
    }

    private void UpdateKoraStatusLine() =>
        KoraStatusLine.IsVisible = !koraStatusDismissed && !viewModel.IsResponseInChat
            && !string.IsNullOrWhiteSpace(viewModel.ResponseTitle);

    private void OnDismissKoraStatus(object? sender, RoutedEventArgs args)
    {
        koraStatusDismissed = true;
        UpdateKoraStatusLine();
    }
}
