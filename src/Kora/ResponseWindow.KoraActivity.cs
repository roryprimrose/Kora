using Avalonia.Interactivity;

using Kora.Application.ViewModels;
using Kora.Core;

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
        else if (string.Equals(property, nameof(MainViewModel.IsResponseInChat), StringComparison.Ordinal)
            || string.Equals(property, nameof(MainViewModel.State), StringComparison.Ordinal))
        { UpdateKoraStatusLine(); }
    }

    private void UpdateKoraStatusLine()
    {
        KoraStatusLine.IsVisible = !koraStatusDismissed && !viewModel.IsResponseInChat
            && !string.IsNullOrWhiteSpace(viewModel.ResponseTitle);
        var failure = viewModel.State == AssistantState.Failure;
        KoraStatusLine.Classes.Set("failure", failure);
        KoraStatusWarningIcon.IsVisible = failure;
        KoraStatusInfoIcon.IsVisible = !failure;
    }

    private void OnDismissKoraStatus(object? sender, RoutedEventArgs args)
    {
        koraStatusDismissed = true;
        UpdateKoraStatusLine();
    }
}
