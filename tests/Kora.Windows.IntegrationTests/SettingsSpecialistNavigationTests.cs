using Avalonia.Controls;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Application.Infrastructure;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SettingsSpecialistNavigationTests
{
    [Fact]
    public Task OpeningReadinessRechecksItAndRefreshRechecksAgain() => HeadlessSession.RunAsync(async () =>
    {
        using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
        var probe = new CountingProbe();
        await fixture.InitializeAsync(null, modelProbe: probe);
        using var controller = new SettingsWindowController(fixture.Main, NullLogger<SettingsWindowController>.Instance);
        SettingsWindow? window = null;
        using var observe = Window.WindowOpenedEvent.AddClassHandler<SettingsWindow>((view, _) => window = view);
        fixture.Main.ShowSettings();
        await WaitForReadinessAsync(fixture);
        var opened = probe.Probes;

        fixture.Main.ShowReadiness();
        await WaitForReadinessAsync(fixture);
        probe.Probes.Should().Be(opened + 1, "opening Readiness re-checks it once");

        var cog = window!.FindControl<Kora.Controls.SettingActionsButton>("ReadinessActions")!;
        cog.IsEffectivelyVisible.Should().BeTrue();
        var flyout = (MenuFlyout)cog.Flyout!;
        flyout.ShowAt(cog);
        window.UpdateLayout();
        var refresh = flyout.Items.OfType<MenuItem>().Single(item => item.Header is "Refresh");
        refresh.Command.Should().BeSameAs(fixture.Main.RefreshCommand);
        refresh.Command!.Execute(null);
        flyout.Hide();
        await WaitForReadinessAsync(fixture);
        probe.Probes.Should().Be(opened + 2);
        fixture.Main.ResponseBody.Should().NotContain("Readiness check is busy");
    });

    private static async Task WaitForReadinessAsync(NativeUxFixtureSession fixture)
    {
        for (var attempt = 0; attempt < 200 && !fixture.Main.RefreshCommand.CanExecute(null); attempt++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        fixture.Main.RefreshCommand.CanExecute(null).Should().BeTrue();
    }

    private sealed class CountingProbe : Kora.Core.Dependencies.ISetupDependencyProbe
    {
        private int probes;
        internal int Probes => Volatile.Read(ref probes);
        public string TaskId => "local.inference";
        public string TaskName => "Synthetic readiness";
        public ValueTask<Kora.Core.Dependencies.DependencyStatus> ProbeAsync(CancellationToken token)
        {
            Interlocked.Increment(ref probes);
            return ValueTask.FromResult(new Kora.Core.Dependencies.DependencyStatus(TaskId, TaskName,
                Kora.Core.Dependencies.DependencyReadiness.Ready, "Synthetic ready provider"));
        }
    }

    [Fact]
    public Task SessionsOpensCrossSessionAttachmentCatalogueWithoutSelectingASession() => HeadlessSession.RunAsync(async () =>
    {
        using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
        await fixture.InitializeAsync();
        var opens = 0;
        using var controller = new SessionsWindowController(fixture.Main, fixture.Sessions, fixture.Evidence,
            fixture.Access, NullLogger<SessionsViewModel>.Instance);
        ResponseWindow? window = null;
        using var observe = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((view, _) => window = view);
        controller.Open();
        opens.Should().Be(0);
        var chat = window!.SessionView;
        chat.BindChatActions(() => throw new InvalidOperationException("Draft navigation is independent."), () =>
        {
            HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.LocalUi);
            opens++;
        });
        var state = (SessionsViewModel)chat.DataContext!;
        state.SelectedSessionRecord.Should().BeNull();
        chat.FindControl<Avalonia.Controls.Primitives.ToggleButton>("AttachmentButton")!.IsChecked = true;
        var button = chat.FindControl<Button>("BrowseAttachments")!;
        button.IsVisible.Should().BeTrue();
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        opens.Should().Be(1);
        state.SelectedSessionRecord.Should().BeNull();
        chat.FindControl<Avalonia.Controls.Primitives.ToggleButton>("AttachmentButton")!.IsChecked = true;
        fixture.Access.SetOpen(false);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        opens.Should().Be(1);
        state.SelectedSessionRecord.Should().BeNull();
        fixture.Main.ResponseTitle.Should().Be("Session attachments can't open right now.");
    });
}
