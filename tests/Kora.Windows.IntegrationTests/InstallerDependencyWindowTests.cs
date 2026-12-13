using Avalonia.Controls;
using AwesomeAssertions;
using Kora.Setup;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class InstallerDependencyWindowTests
{
    [Fact]
    public Task WingetRecoveryIsVisibleAndRetryOffersAnUncheckedCopilotChoice() => HeadlessSession.RunAsync(async () =>
    {
        var probe = new Probe();
        var preflight = new InstallerPreflightState(probe, NullLogger<InstallerPreflightState>.Instance);
        await preflight.CheckAsync(TestContext.Current.CancellationToken);
        var session = new InstallerSession(new Engine());
        session.Detected(0, false);
        var window = new SetupWindow(session, "test", preflight);
        var option = window.FindControl<CheckBox>("CopilotOption")!;
        option.IsVisible.Should().BeFalse();
        window.FindControl<TextBlock>("CopilotStatus")!.Text.Should().Contain("Repair App Installer");
        window.FindControl<Button>("ActionButton")!.IsEnabled.Should().BeTrue("Kora-only installation remains available");
        window.FindControl<CheckBox>("KokoroOption")!.IsEnabled.Should().BeTrue();
        probe.HasWinget = true;
        await preflight.CheckAsync(TestContext.Current.CancellationToken);
        option.IsVisible.Should().BeTrue();
        option.IsEnabled.Should().BeTrue();
        option.IsChecked.Should().BeFalse();
        option.IsChecked = true;
        window.FindControl<Border>("CopilotDetails")!.IsVisible.Should().BeTrue();
        window.Close();
        await session.DisposeAsync();
    });

    private sealed class Probe : IInstallerPreflight
    {
        public bool HasWinget { get; set; }
        public Task<InstallerPreflightResult> ProbeAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var missing = new InstallerDependencyStatus(InstallerDependencyState.Missing, "Not installed.");
            var startup = new InstallerStartupStatus(InstallerStartupState.NotRegistered, "No startup entry.");
            return Task.FromResult(new InstallerPreflightResult(missing, missing, missing, missing,
                new(HasWinget ? InstallerDependencyState.Installed : InstallerDependencyState.Missing,
                    HasWinget ? "Executable found." : "Repair App Installer, then choose Check dependencies again."),
                startup, startup));
        }
    }

    private sealed class Engine : IInstallerEngine
    {
        public void Plan(SetupAction action, InstallScope scope, bool startAtLogin) =>
            throw new InvalidOperationException("Inspection must not plan installation.");
        public void Apply() => throw new InvalidOperationException("Inspection must not install anything.");
        public void LogFailure(int status) => throw new InvalidOperationException("Unexpected installer failure.");
    }
}
