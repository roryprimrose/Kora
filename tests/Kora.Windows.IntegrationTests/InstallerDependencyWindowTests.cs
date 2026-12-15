using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Setup;
using Kora.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using WixToolset.BootstrapperApplicationApi;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class InstallerDependencyWindowTests
{
    private static readonly string[] otherOptionalControlNames =
        ["CopilotOption", "PowerShellOption", "InferenceOption", "KokoroOption"];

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SpeechIsRecommendedButAnOptOutSurvivesDependencyRechecks(bool repair) => HeadlessSession.RunAsync(async () =>
    {
        using var listener = Listen();
        var speech = new SpeechComponentSetupFixture();
        var window = CreateSpeechWindow(speech, out var session, repair: repair);
        try
        {
            window.Show();
            await window.DependencyCheck.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            window.UpdateLayout();
            var panel = window.FindControl<StackPanel>("SpeechComponentOptions")!;
            var option = panel.GetVisualDescendants().OfType<CheckBox>().Should().ContainSingle().Subject;
            option.Content.Should().Be("Prepare speech data for Kora (recommended)");
            option.IsChecked.Should().BeTrue();
            var text = string.Join(" ", panel.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));
            text.Should().Contain("Stored privately for this Windows user")
                .And.Contain("does not turn on the microphone or automatic listening")
                .And.Contain($"Download: {speech.Component.DownloadBytes} bytes")
                .And.Contain(speech.Component.Assets[0].Source.AbsoluteUri)
                .And.Contain(speech.Component.Licence);
            foreach (var name in otherOptionalControlNames)
            {
                window.FindControl<CheckBox>(name)!.IsChecked.Should().BeFalse();
            }
            speech.Store.Prepares.Should().Be(0);
            speech.RuntimeAdapter.Checks.Should().Be(0);
            speech.AuditLog.Events.Should().BeEmpty();

            option.IsChecked = false;
            window.FindControl<Button>("RetryDetectionButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await window.DependencyCheck.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            window.UpdateLayout();
            panel.GetVisualDescendants().OfType<CheckBox>().Should().ContainSingle()
                .Which.IsChecked.Should().BeFalse();
            window.FindControl<Button>("ActionButton")!.IsEnabled.Should().BeTrue();
            speech.Store.Prepares.Should().Be(0);
            speech.AuditLog.Events.Should().BeEmpty();
        }
        finally { window.Close(); await session.DisposeAsync(); }
    });

    [Theory]
    [InlineData("foreign")]
    [InlineData("corrupt")]
    [InlineData("removing")]
    [InlineData("unknown")]
    [InlineData("native")]
    public Task UnusableSpeechDataIsNotSelectedAndDoesNotBlockKoraOnlySetup(string state) => HeadlessSession.RunAsync(async () =>
    {
        using var listener = Listen();
        var speech = new SpeechComponentSetupFixture();
        if (string.Equals(state, "unknown", StringComparison.Ordinal)) { speech.Store.InspectionFailure = new IOException("Fixture storage is unreadable."); }
        else if (string.Equals(state, "native", StringComparison.Ordinal)) { speech.RuntimeAdapter.ObservationFailure = new IOException("Fixture native identity is unknown."); }
        else
        {
            speech.Store.State = new(true, false, state switch
            {
                "foreign" => SpeechComponentOwnership.Foreign,
                "removing" => SpeechComponentOwnership.RemovalPending,
                _ => SpeechComponentOwnership.Managed,
            }, state);
        }
        var window = CreateSpeechWindow(speech, out var session);
        try
        {
            window.Show();
            await window.DependencyCheck.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            window.UpdateLayout();
            var panel = window.FindControl<StackPanel>("SpeechComponentOptions")!;
            panel.GetVisualDescendants().OfType<CheckBox>().Should().BeEmpty();
            panel.GetVisualDescendants().OfType<TextBlock>().Should().Contain(block =>
                block.Text != null && block.Text.Contains("without", StringComparison.Ordinal));
            window.FindControl<Button>("ActionButton")!.IsEnabled.Should().BeTrue();
            speech.Store.Prepares.Should().Be(0);
            speech.Store.Removals.Should().Be(0);
            speech.AuditLog.Events.Should().BeEmpty();
        }
        finally { window.Close(); await session.DisposeAsync(); }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PreviewAndUninstallNeverInspectOrPrepareSpeech(bool preview) => HeadlessSession.RunAsync(async () =>
    {
        using var listener = Listen();
        var speech = new SpeechComponentSetupFixture();
        var window = CreateSpeechWindow(speech, out var session, preview: preview, uninstall: !preview);
        try
        {
            window.Show();
            await window.DependencyCheck.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            window.UpdateLayout();
            var panel = window.FindControl<StackPanel>("SpeechComponentOptions")!;
            if (preview)
            {
                panel.GetVisualDescendants().OfType<CheckBox>().Should().ContainSingle()
                    .Which.IsChecked.Should().BeTrue();
                panel.GetVisualDescendants().OfType<TextBlock>().Should().Contain(block =>
                    block.Text != null && block.Text.Contains("Sample only", StringComparison.Ordinal));
                window.FindControl<Button>("ActionButton")!.IsEnabled.Should().BeFalse();
            }
            else { panel.IsEffectivelyVisible.Should().BeFalse(); }
            speech.Store.Inspections.Should().Be(0);
            speech.Store.Prepares.Should().Be(0);
            speech.RuntimeAdapter.Checks.Should().Be(0);
            speech.AuditLog.Events.Should().BeEmpty();
        }
        finally { window.Close(); await session.DisposeAsync(); }
    });

    private static SetupWindow CreateSpeechWindow(SpeechComponentSetupFixture speech, out InstallerSession session,
        bool repair = false, bool preview = false, bool uninstall = false)
    {
        session = new InstallerSession(new Engine());
        session.Detected(0, repair || uninstall, installedScope: repair || uninstall ? InstallScope.CurrentUser : null);
        return new(session, "test",
            new InstallerPreflightState(new Probe { HasWinget = true }, NullLogger<InstallerPreflightState>.Instance),
            preview: preview, requestedAction: uninstall ? LaunchAction.Uninstall : repair ? LaunchAction.Repair : LaunchAction.Install,
            speechComponents: speech.Service);
    }

    private static ActivityListener Listen()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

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
