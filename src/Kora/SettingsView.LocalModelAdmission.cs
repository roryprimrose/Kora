using Avalonia.Controls;
using Avalonia.Interactivity;

using Kora.Application.ViewModels;
using Kora.Application.Dependencies;
using Kora.Core.Hosting;

using Microsoft.Extensions.DependencyInjection;

namespace Kora;

public sealed partial class SettingsView
{
    private bool localAdmissionBusy;

    // Checking reviews the exact running runtime and allows it for this run; it stays checked only once allowed.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; RunLocalAdmission reports failures to diagnostics and the native status.")]
    private async void OnLocalAdmissionClick(object? sender, RoutedEventArgs args)
    {
        if (sender is not CheckBox toggle) { return; }
        var allow = toggle.IsChecked == true;
        toggle.IsChecked = false;
        var allowed = false;
        await RunLocalAdmission(async (workflow, eligible) =>
        {
            if (!allow)
            {
                await workflow.Revoke(RequestOrigin.LocalUi, eligible, CancellationToken.None);
                return;
            }
            if (await workflow.Review(RequestOrigin.LocalUi, eligible, CancellationToken.None) is not { } review) { return; }
            await workflow.Confirm(review, RequestOrigin.LocalUi, eligible, CancellationToken.None);
            allowed = true;
        });
        toggle.IsChecked = allowed;
    }
    private async Task RunLocalAdmission(Func<OllamaAdmissionWorkflow, Func<bool>, Task> operation)
    {
        if (localAdmissionBusy) { return; }
        localAdmissionBusy = true;
        var status = this.FindControl<TextBlock>("LocalAdmissionStatus")!;
        try
        {
            var workflow = App.Services.GetRequiredService<OllamaAdmissionWorkflow>();
            var presentation = CapturePresentation();
            bool Eligible() => presentation() && DataContext is MainViewModel { CanChangeProviderProfile: true };
            if (!Eligible()) { throw new InvalidOperationException("Local model admission requires the current unlocked owning host."); }
            await operation(workflow, Eligible);
            status.Text = workflow.Status;
        }
        catch (Exception exception)
        {
            status.Text = "Local admission failed or remains unavailable. Inspect diagnostics/audit, revoke any unconfirmed saved choice, then review again.";
            Kora.Application.Diagnostics.ApplicationLog.Error(
                App.Services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SettingsWindow>>(),
                exception, "Reviewing local model admission");
        }
        finally { localAdmissionBusy = false; }
    }
}