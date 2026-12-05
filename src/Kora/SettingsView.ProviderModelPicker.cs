using Kora.Application.ViewModels;
using Kora.Controls;

namespace Kora;

// Settings > Providers model picker: a row fills the unsaved app-default draft; Save and field review keep their semantics.
public sealed partial class SettingsView
{
    private void OnProviderModelRow(object? sender, ModelPickerRowEventArgs args) => (DataContext as MainViewModel)?.SelectProviderModel(args.Row);

    private void OnProviderModelPin(object? sender, ModelPickerRowEventArgs args) => (DataContext as MainViewModel)?.ToggleProviderModelPin(args.Row);
}
