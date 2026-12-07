using AwesomeAssertions;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Platform;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static DependencyStatus CopilotCliStatus(DependencyReadiness readiness, string detail = "Observed.") =>
        new("copilot.cli", "GitHub Copilot CLI", readiness, detail);

    [Theory]
    [InlineData(DependencyReadiness.Missing, true, "Install GitHub Copilot CLI", false)]
    [InlineData(DependencyReadiness.Incompatible, true, "Update GitHub Copilot CLI", false)]
    [InlineData(DependencyReadiness.Failed, false, "Install GitHub Copilot CLI", false)]
    [InlineData(DependencyReadiness.Ready, false, "Install GitHub Copilot CLI", true)]
    public async Task Copilot_cli_observation_drives_the_offered_action_and_sign_in_availability(
        DependencyReadiness readiness, bool offered, string action, bool signInAvailable)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.CopilotCliDependency.Should().BeNull();
        f.ViewModel.ShouldOfferCopilotCliSetup.Should().BeFalse();
        f.ViewModel.CopilotCliSetupAction.Should().Be("Install GitHub Copilot CLI");
        f.ViewModel.IsCopilotAccountActionAvailable.Should().BeTrue("the sign-in window performs its own check before observation");

        f.ViewModel.ApplyCopilotCliStatus(CopilotCliStatus(readiness, "CLI detail."));

        f.ViewModel.ShouldOfferCopilotCliSetup.Should().Be(offered);
        f.ViewModel.CopilotCliSetupAction.Should().Be(action);
        f.ViewModel.CopilotCliSetupStatus.Should().Be("CLI detail.");
        f.ViewModel.IsCopilotAccountActionAvailable.Should().Be(signInAvailable);
        f.ViewModel.OtherDependencies.Should().NotContain(status => string.Equals(status.Id, "copilot.cli", StringComparison.Ordinal));
        f.ViewModel.PublishCopilotAccount(true, "Signed in.");
        f.ViewModel.IsCopilotAccountActionAvailable.Should().BeTrue("signing out never needs the CLI");
    }

    [Fact]
    public async Task Copilot_cli_observation_rejects_other_items_and_never_overwrites_running_setup()
    {
        var f = await Fixture.CreateInitializedAsync();
        Assert.Throws<ArgumentNullException>(() => f.ViewModel.ApplyCopilotCliStatus(null!));
        Assert.Throws<ArgumentException>(() => f.ViewModel.ApplyCopilotCliStatus(
            new DependencyStatus("powershell.runtime", "PowerShell", DependencyReadiness.Ready, "Other.")));
        f.CopilotCli.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var install = f.ViewModel.InstallCopilotCliAsync();
        await f.CopilotCli.Started.Task;

        f.ViewModel.ApplyCopilotCliStatus(CopilotCliStatus(DependencyReadiness.Missing, "Stale observation."));

        f.ViewModel.CopilotCliDependency.Should().BeNull();
        f.CopilotCli.Gate.SetResult();
        await install;
        f.ViewModel.CopilotCliDependency!.Readiness.Should().Be(DependencyReadiness.Ready);
    }

    [Fact]
    public async Task Readiness_refresh_projects_the_copilot_cli_card()
    {
        var f = new Fixture();
        f.Probe.Status = CopilotCliStatus(DependencyReadiness.Incompatible, "Too old.");

        await f.ViewModel.InitializeAsync();

        f.ViewModel.CopilotCliDependency!.Readiness.Should().Be(DependencyReadiness.Incompatible);
        f.ViewModel.CopilotCliSetupStatus.Should().Be("Too old.");
        f.ViewModel.CopilotCliSetupAction.Should().Be("Update GitHub Copilot CLI");
    }

    [Fact]
    public async Task Approved_copilot_cli_setup_is_exclusive_and_verified_before_success()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.ApplyCopilotCliStatus(CopilotCliStatus(DependencyReadiness.Missing));
        f.CopilotCli.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var install = f.ViewModel.InstallCopilotCliAsync();
        await f.CopilotCli.Started.Task;

        f.ViewModel.IsCopilotCliSetupActive.Should().BeTrue();
        f.ViewModel.CanInstallCopilotCli.Should().BeFalse();
        f.ViewModel.CanInstallPowerShell.Should().BeFalse();
        f.ViewModel.CanInstallLocalModel.Should().BeFalse();
        f.ViewModel.RefreshCommand.CanExecute(null).Should().BeFalse();
        await FluentActions.Awaiting(f.ViewModel.InstallCopilotCliAsync).Should().ThrowAsync<InvalidOperationException>();
        await f.ViewModel.DetectMicrophonesAsync();
        f.ViewModel.ResponseTitle.Should().Be("GitHub Copilot CLI setup is running.");
        f.CopilotCli.Gate.SetResult();
        await install;

        f.CopilotCli.InstallCalls.Should().Be(1);
        f.ViewModel.ResponseTitle.Should().Be("GitHub Copilot CLI is ready.");
        f.ViewModel.CopilotCliSetupStatus.Should().Be("Copilot CLI verified.");
        f.ViewModel.ShouldOfferCopilotCliSetup.Should().BeFalse();
        f.ViewModel.IsCopilotAccountActionAvailable.Should().BeTrue();
        f.ViewModel.SetupTasks.Single(task => string.Equals(task.Id, "copilot.cli", StringComparison.Ordinal)).State.Should().Be(SetupTaskState.Completed);
        AssertAuditPair(f, SecurityAuditCategory.ResourceWrite, "copilot.cli.install",
            SecurityAuditInitiator.LocalUser, SecurityAuditOutcome.Succeeded);
    }

    [Fact]
    public async Task Cancelling_copilot_cli_setup_leaves_a_cancelled_task()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.CopilotCli.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var install = f.ViewModel.InstallCopilotCliAsync();
        await f.CopilotCli.Started.Task;

        await f.RunAsync("cancel task");
        await install;

        f.ViewModel.SetupTasks.Single(task => string.Equals(task.Id, "copilot.cli", StringComparison.Ordinal)).State.Should().Be(SetupTaskState.Cancelled);
        f.ViewModel.IsCopilotCliSetupActive.Should().BeFalse();
        f.ViewModel.ResponseTitle.Should().Be("GitHub Copilot CLI setup cancelled.");
        f.ViewModel.ResponseBody.Should().Be(
            "Open Readiness and choose Refresh to check what changed before installing or updating again.");
        f.ViewModel.ResponseActions.Should().ContainSingle().Which.SettingsPath.Should().Be("settings.readiness");
        AssertAuditPair(f, SecurityAuditCategory.ResourceWrite, "copilot.cli.install",
            SecurityAuditInitiator.LocalUser, SecurityAuditOutcome.Cancelled, "user-cancelled");
    }

    [Theory]
    [InlineData("verification")]
    [InlineData("installer")]
    public async Task Failed_copilot_cli_setup_never_claims_readiness(string failure)
    {
        var f = await Fixture.CreateInitializedAsync();
        if (failure is "verification") { f.CopilotCli.Readiness = DependencyReadiness.Incompatible; }
        else { f.CopilotCli.Failure = new InvalidOperationException("winget failed."); }

        await f.ViewModel.InstallCopilotCliAsync();

        f.ViewModel.ResponseTitle.Should().Be("GitHub Copilot CLI setup failed.");
        f.ViewModel.ResponseBody.Should().Be(
            "Setup could not be confirmed. Open Readiness and choose Refresh to check what changed before installing or updating again.");
        f.ViewModel.ResponseBody.Should().NotContain("winget failed.");
        f.ViewModel.ResponseActions.Should().ContainSingle().Which.SettingsPath.Should().Be("settings.readiness");
        f.ViewModel.SetupTasks.Single(task => string.Equals(task.Id, "copilot.cli", StringComparison.Ordinal)).State.Should().Be(SetupTaskState.Failed);
        f.ViewModel.Dependencies.Should().NotContain(status => string.Equals(status.Id, "copilot.cli", StringComparison.Ordinal) && status.Readiness == DependencyReadiness.Ready);
        AssertAuditPair(f, SecurityAuditCategory.ResourceWrite, "copilot.cli.install",
            SecurityAuditInitiator.LocalUser, SecurityAuditOutcome.Failed, "setup-failed");
    }

    [Fact]
    public async Task Copilot_cli_setup_is_denied_without_starting_when_admission_is_lost()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.PrivacyObservation.Current = f.PrivacyObservation.Current with { SessionState = WindowsSessionState.Locked };

        await f.ViewModel.InstallCopilotCliAsync();

        f.CopilotCli.InstallCalls.Should().Be(0);
        f.ViewModel.IsCopilotCliSetupActive.Should().BeFalse();
        AssertAuditPair(f, SecurityAuditCategory.ResourceWrite, "copilot.cli.install",
            SecurityAuditInitiator.LocalUser, SecurityAuditOutcome.Denied, "setup-admission-changed");
    }
}
