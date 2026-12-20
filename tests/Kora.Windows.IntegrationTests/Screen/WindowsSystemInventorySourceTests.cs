using AwesomeAssertions;

using Kora.Windows.Screen;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Screen;

public sealed class WindowsSystemInventorySourceTests
{
    private static readonly string[] Statuses =
        ["Stopped", "StartPending", "StopPending", "Running", "ContinuePending", "PausePending", "Paused"];
    private static readonly string[] StartTypes = ["Boot", "System", "Automatic", "Manual", "Disabled", "Unknown"];
    private readonly WindowsSystemInventorySource source = new(NullLogger<WindowsSystemInventorySource>.Instance);

    [Fact]
    public async Task ListsTheCurrentProcessWithBasicDetailOnly()
    {
        var processes = await source.GetProcessesAsync(TestContext.Current.CancellationToken);

        processes.Select(process => process.ProcessId).Should().OnlyHaveUniqueItems();
        processes.Should().OnlyContain(process => process.Name.Length > 0 && process.WorkingSetMegabytes >= 0);
        var current = processes.Should().ContainSingle(process => process.ProcessId == Environment.ProcessId).Subject;
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        current.Name.Should().Be(self.ProcessName);
        current.WorkingSetMegabytes.Should().BePositive();
        current.StartedAt.Should().NotBeNull();
        current.StartedAt!.Value.Offset.Should().Be(TimeSpan.Zero);
        current.StartedAt.Value.Should().BeOnOrBefore(DateTimeOffset.UtcNow);
        processes.Should().NotContain(process => (process.Description ?? string.Empty).Any(char.IsControl)
            || (process.WindowTitle ?? string.Empty).Any(char.IsControl), "native text is sanitized");
    }

    [Fact]
    public async Task ListsServicesWithKnownStatusAndStartType()
    {
        var services = await source.GetServicesAsync(TestContext.Current.CancellationToken);

        services.Should().NotBeEmpty();
        services.Should().OnlyContain(service => service.Name.Length > 0 && service.DisplayName.Length > 0
            && Statuses.Contains(service.Status) && StartTypes.Contains(service.StartType));
        var rpc = services.Should().ContainSingle(service =>
            string.Equals(service.Name, "RpcSs", StringComparison.OrdinalIgnoreCase)).Subject;
        rpc.Status.Should().Be("Running");
        rpc.StartType.Should().Be("Automatic");
    }

    [Fact(Explicit = true)]
    public async Task ListsApplicationWindowsWithTheirMonitorAndOneForegroundAtMost()
    {
        var monitors = await new WindowsScreenCaptureSource(NullLogger<WindowsScreenCaptureSource>.Instance)
            .GetMonitorsAsync(TestContext.Current.CancellationToken);
        if (monitors.Count == 0)
        {
            Assert.Skip("No interactive display monitors are attached to this session.");
        }
        using var window = await SolidColorTestWindow.ShowAsync(SolidColorTestWindow.PerMonitorAwareV2);

        var applications = await source.GetApplicationsAsync(TestContext.Current.CancellationToken);

        applications.Count(application => application.IsForeground).Should().BeLessThanOrEqualTo(1);
        applications.Should().OnlyContain(application => application.Title.Length > 0
            && application.ProcessName.Length > 0 && application.ApplicationName.Length > 0
            && (application.MonitorNumber == null || monitors.Any(monitor => monitor.Number == application.MonitorNumber)));
        var own = applications.Should().ContainSingle(application => string.Equals(application.Title, window.Title, StringComparison.Ordinal)).Subject;
        own.ProcessId.Should().Be(Environment.ProcessId);
        own.MonitorNumber.Should().Be(monitors.Single(monitor => monitor.IsPrimary).Number);
    }
}
