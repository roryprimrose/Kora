using Kora.Application.ViewModels;
using Kora.Controls;

namespace Kora;

// Settings > Providers model picker: a row fills the app-default draft, which saves once model, thinking level and size are chosen.
public sealed partial class SettingsView
{
    private void OnProviderModelRow(object? sender, ModelPickerRowEventArgs args)
    {
        if (DataContext is not MainViewModel model) { return; }
        model.SelectProviderModel(args.Row);
        if (model.ApplyProviderProfileCommand.CanExecute(null)) { model.ApplyProviderProfileCommand.Execute(null); }
    }

    private void OnProviderModelPin(object? sender, ModelPickerRowEventArgs args) => (DataContext as MainViewModel)?.ToggleProviderModelPin(args.Row);
}
