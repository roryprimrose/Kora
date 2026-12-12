using Kora.Application.ViewModels;
using Kora.Controls;
using Kora.Application.Infrastructure;

namespace Kora;

// Settings > Providers model picker: a row fills the app-default draft, which saves once model, thinking level and size are chosen.
public sealed partial class SettingsView
{
    internal Task ProviderModelOperation { get; private set; } = Task.CompletedTask;

    private void OnProviderModelRow(object? sender, ModelPickerRowEventArgs args)
    {
        if (DataContext is not MainViewModel model) { return; }
        if (!model.SelectProviderModel(args.Row) || !model.ApplyProviderProfileCommand.CanExecute(null)) { return; }
        new AsyncCommand(() => ProviderModelOperation = model.ApplyProviderProfileCommand.ExecuteAsync(),
            exception => model.ReportHostInteractionFailure(exception, "Default model couldn't be confirmed.",
                "Check the saved default in Settings, Providers, then choose a current model and its options.")).Execute(null);
    }

    private void OnProviderModelPin(object? sender, ModelPickerRowEventArgs args) => (DataContext as MainViewModel)?.ToggleProviderModelPin(args.Row);
}
