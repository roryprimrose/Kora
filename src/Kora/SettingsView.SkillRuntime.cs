using Avalonia.Controls;
using Avalonia.Interactivity;

using Kora.Windows.Skills.RuntimeSetup;

namespace Kora;

// Settings > Readiness > PowerShell: the built-in skills' PowerShell registration (D13), reviewed and approved in place.
public sealed partial class SettingsView
{
    private static readonly string[] SkillRuntimeMenuItems =
        ["CheckSkillRuntime", "PrepareSkillRuntime", "VerifySkillRuntime", "ForgetSkillRuntime"];
    private BundledRuntimeSetupCard? skillRuntimeSetup;

    internal BundledRuntimeSetupCard? SkillRuntimeSetup => skillRuntimeSetup;

    internal void BindSkillRuntimeSetup(WindowsBundledRuntimeSetup setup, Func<long> ownershipRevision)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(ownershipRevision);
        if (skillRuntimeSetup is not null) { return; }
        var revision = ownershipRevision();
        skillRuntimeSetup = new(model, setup,
            () => !disposed && IsNativePresented && ownershipRevision() == revision && settingsTabs.IsSettingVisible("settings.readiness"));
        this.FindControl<StackPanel>("SkillRuntimeSetupHost")!.Children.Add(skillRuntimeSetup);
        foreach (var name in SkillRuntimeMenuItems) { this.FindControl<MenuItem>(name)!.IsVisible = true; }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native menu boundary; busy refusals are reported and the card reports its own operation failures.")]
    private async void OnSkillRuntimeAction(object? sender, RoutedEventArgs args)
    {
        if (skillRuntimeSetup is not { IsBusy: false } card || sender is not MenuItem { Name: { } name }) { return; }
        BundledRuntimeSetupOperation? operation = name switch
        {
            "PrepareSkillRuntime" => BundledRuntimeSetupOperation.Prepare,
            "VerifySkillRuntime" => BundledRuntimeSetupOperation.Verify,
            "ForgetSkillRuntime" => BundledRuntimeSetupOperation.Forget,
            _ => null,
        };
        try { await card.RunAsync(operation); }
        catch (InvalidOperationException)
        {
            model.ReportHostInteractionFailure("PowerShell setup for built-in skills is busy. Wait for it to finish, then try again.");
        }
    }
}
