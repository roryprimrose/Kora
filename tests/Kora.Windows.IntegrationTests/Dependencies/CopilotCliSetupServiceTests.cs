using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Windows.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed class CopilotCliSetupServiceTests
{
    private const string Installed = @"C:\Users\someone\AppData\Local\GitHubCopilotCLI\copilot.exe";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Winget_installation_uses_the_official_user_package_without_scripting()
    {
        var command = CopilotCliProcessRunner.CreateInstallationStartInfo();

        command.FileName.Should().EndWith(Path.Combine("Microsoft", "WindowsApps", "winget.exe"));
        command.UseShellExecute.Should().BeFalse();
        command.ArgumentList.Should().Equal(
            "install", "--id", "GitHub.Copilot", "--exact",
            "--scope", "user", "--source", "winget",
            "--accept-package-agreements", "--accept-source-agreements",
            "--disable-interactivity");
    }

    [Fact]
    public void Update_runs_only_the_verified_executable_on_the_stable_channel()
    {
        var command = CopilotCliProcessRunner.CreateUpdateStartInfo(Installed);

        command.FileName.Should().Be(Installed);
        command.UseShellExecute.Should().BeFalse();
        command.WorkingDirectory.Should().Be(Path.GetDirectoryName(Installed));
        command.ArgumentList.Should().Equal("update", "stable");
    }

    [Theory]
    [InlineData(CopilotRuntimeState.Ready, DependencyReadiness.Ready)]
    [InlineData(CopilotRuntimeState.NotInstalled, DependencyReadiness.Missing)]
    [InlineData(CopilotRuntimeState.Unsupported, DependencyReadiness.Incompatible)]
    [InlineData(CopilotRuntimeState.Untrusted, DependencyReadiness.Failed)]
    public async Task Runtime_discovery_is_reported_as_the_copilot_cli_readiness_item(
        CopilotRuntimeState state, DependencyReadiness readiness)
    {
        var service = new CopilotCliSetupService(() => new(state, "Observed."), new FakeProcesses());

        var status = await service.ProbeAsync(Token);

        status.Should().Be(new DependencyStatus("copilot.cli", "GitHub Copilot CLI", readiness, "Observed."));
        service.TaskId.Should().Be(status.Id);
        service.TaskName.Should().Be(status.Name);
    }

    [Fact]
    public void Unknown_runtime_state_is_not_mapped_to_readiness()
    {
        var describe = () => CopilotCliSetupService.Describe(new((CopilotRuntimeState)99, "Unknown."));
        describe.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Ready_runtime_is_reused_without_running_anything()
    {
        var processes = new FakeProcesses();
        var service = new CopilotCliSetupService(() => new(CopilotRuntimeState.Ready, "Ready."), processes);

        await service.InstallAsync(Token);

        processes.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Missing_runtime_is_installed_with_winget_then_verified()
    {
        var observations = new Queue<CopilotRuntimeStatus>([
            new(CopilotRuntimeState.NotInstalled, "Missing."), new(CopilotRuntimeState.Ready, "Ready.")]);
        var processes = new FakeProcesses();
        var service = new CopilotCliSetupService(observations.Dequeue, processes);

        await service.InstallAsync(Token);

        processes.Calls.Should().Equal("install");
        observations.Should().BeEmpty();
    }

    [Fact]
    public async Task Older_verified_runtime_is_updated_by_itself_then_verified()
    {
        var observations = new Queue<CopilotRuntimeStatus>([
            new(CopilotRuntimeState.Unsupported, "Too old.", Installed), new(CopilotRuntimeState.Ready, "Ready.")]);
        var processes = new FakeProcesses();
        var service = new CopilotCliSetupService(observations.Dequeue, processes);

        await service.InstallAsync(Token);

        processes.Calls.Should().Equal("update " + Installed);
    }

    [Theory]
    [InlineData(CopilotRuntimeState.Untrusted)]
    [InlineData(CopilotRuntimeState.Unsupported)]
    public async Task Untrusted_or_unupdatable_runtime_is_never_run(CopilotRuntimeState state)
    {
        var processes = new FakeProcesses();
        var service = new CopilotCliSetupService(() => new(state, "Reinstall guidance."), processes);

        var install = () => service.InstallAsync(Token);

        await install.Should().ThrowAsync<InvalidOperationException>().WithMessage("Reinstall guidance.");
        processes.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Failed_package_manager_exit_is_not_reported_ready()
    {
        var processes = new FakeProcesses { ExitCode = 1603 };
        var service = new CopilotCliSetupService(() => new(CopilotRuntimeState.NotInstalled, "Missing."), processes);

        var install = () => service.InstallAsync(Token);

        await install.Should().ThrowAsync<InvalidOperationException>().WithMessage("*exit code 1603*");
    }

    [Fact]
    public async Task Successful_exit_without_a_verified_runtime_fails()
    {
        var observations = new Queue<CopilotRuntimeStatus>([
            new(CopilotRuntimeState.Unsupported, "Too old.", Installed), new(CopilotRuntimeState.Unsupported, "Still too old.", Installed)]);
        var service = new CopilotCliSetupService(observations.Dequeue, new FakeProcesses());

        var install = () => service.InstallAsync(Token);

        await install.Should().ThrowAsync<InvalidOperationException>().WithMessage("*didn't pass verification: Still too old.");
    }

    [Fact]
    public async Task Cancelled_setup_never_observes_or_starts_a_process()
    {
        var processes = new FakeProcesses();
        var observed = 0;
        var service = new CopilotCliSetupService(() => { observed++; return new(CopilotRuntimeState.NotInstalled, "Missing."); }, processes);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await FluentActions.Awaiting(() => service.InstallAsync(cancellation.Token)).Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => service.ProbeAsync(cancellation.Token).AsTask()).Should().ThrowAsync<OperationCanceledException>();

        observed.Should().Be(0);
        processes.Calls.Should().BeEmpty();
    }

    private sealed class FakeProcesses : ICopilotCliProcessRunner
    {
        public List<string> Calls { get; } = [];

        public int ExitCode { get; init; }

        public Task<int> InstallAsync(CancellationToken cancellationToken)
        {
            Calls.Add("install");
            return Task.FromResult(ExitCode);
        }

        public Task<int> UpdateAsync(string executable, CancellationToken cancellationToken)
        {
            Calls.Add("update " + executable);
            return Task.FromResult(ExitCode);
        }
    }
}
