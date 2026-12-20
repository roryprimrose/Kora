using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Core.Dependencies;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private const CopilotSetupStepState P = CopilotSetupStepState.Pending;
    private const CopilotSetupStepState C = CopilotSetupStepState.Current;
    private const CopilotSetupStepState D = CopilotSetupStepState.Done;
    private const CopilotSetupStepState F = CopilotSetupStepState.Failed;

    public static TheoryData<DependencyReadiness?, CopilotSignInPhase, bool, CopilotSetupStepState[]> CopilotSetupCases => new()
    {
        { null, CopilotSignInPhase.Idle, false, [C, P, P, P] },
        { DependencyReadiness.Failed, CopilotSignInPhase.Idle, false, [F, P, P, P] },
        { DependencyReadiness.Missing, CopilotSignInPhase.Idle, false, [D, C, P, P] },
        { DependencyReadiness.Incompatible, CopilotSignInPhase.Finishing, false, [D, C, P, P] },
        { DependencyReadiness.Blocked, CopilotSignInPhase.Idle, false, [D, P, P, P] },
        { DependencyReadiness.Ready, CopilotSignInPhase.Idle, false, [D, D, C, P] },
        { DependencyReadiness.Ready, CopilotSignInPhase.WaitingForApproval, false, [D, D, C, P] },
        { DependencyReadiness.Ready, CopilotSignInPhase.Finishing, false, [D, D, D, C] },
        { DependencyReadiness.Ready, CopilotSignInPhase.SignInFailed, false, [D, D, F, P] },
        { DependencyReadiness.Ready, CopilotSignInPhase.FinishFailed, false, [D, D, D, F] },
        { DependencyReadiness.Ready, CopilotSignInPhase.FinishFailed, true, [D, D, D, D] },
    };

    [Theory]
    [MemberData(nameof(CopilotSetupCases))]
    public async Task Copilot_setup_steps_follow_the_cli_and_sign_in_progress(
        DependencyReadiness? cli, CopilotSignInPhase phase, bool signedIn, CopilotSetupStepState[] expected)
    {
        var f = await Fixture.CreateInitializedAsync();
        if (cli is { } readiness) { f.ViewModel.ApplyCopilotCliStatus(CopilotCliStatus(readiness, "CLI detail.")); }
        var changed = new List<string?>();
        f.ViewModel.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        f.ViewModel.PublishCopilotSignInPhase(phase);
        if (signedIn) { f.ViewModel.PublishCopilotAccount(true, "Signed in to GitHub as octocat."); }

        f.ViewModel.CopilotSignInPhase.Should().Be(phase);
        var steps = f.ViewModel.CopilotSetupSteps;
        steps.Select(step => step.Title).Should().Equal("Check CLI version", "Install latest CLI", "Sign in", "Finish setup");
        steps.Select(step => step.State).Should().Equal(expected);
        steps.Select(step => step.IsLast).Should().Equal(false, false, false, true);
        changed.Should().Contain(["CopilotSetupSteps", "CopilotSetupStatus", "CopilotSignInPhase"]);
        f.ViewModel.CopilotSetupStatus.Should().Be(cli switch
        {
            null or DependencyReadiness.Ready => string.Empty,
            _ => "CLI detail.",
        });
    }

    [Fact]
    public async Task Copilot_sign_in_action_returns_when_browser_approval_times_out_or_setup_ends()
    {
        var f = await Fixture.CreateInitializedAsync();
        var states = new List<bool>();
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(MainViewModel.IsCopilotSignInActive))
            { states.Add(f.ViewModel.IsCopilotSignInActive); }
        };
        f.ViewModel.PublishCopilotSignInPhase(CopilotSignInPhase.WaitingForApproval);
        f.ViewModel.PublishCopilotSignInPhase(CopilotSignInPhase.Idle);
        f.ViewModel.CopilotAccountAction.Should().Be("Sign in with GitHub");
        f.ViewModel.PublishCopilotSignInPhase(CopilotSignInPhase.WaitingForApproval);
        f.ViewModel.PublishCopilotSignInPhase(CopilotSignInPhase.Finishing);
        f.ViewModel.PublishCopilotSignInPhase(CopilotSignInPhase.FinishFailed);
        states.Should().Equal(true, false, true, true, false);
    }

    [Fact]
    public async Task Refused_renewal_offers_sign_in_without_reporting_setup_complete()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.HostedModelsEnabled = true;
        await f.ViewModel.PreferenceUpdate;
        f.ViewModel.PublishCopilotAccount(true, "Renewal failed.", renewalRefused: true);
        f.ViewModel.CopilotSetupStatus.Should().BeEmpty();
        f.ViewModel.ApplyCopilotCliStatus(CopilotCliStatus(DependencyReadiness.Ready));
        f.ViewModel.HasCopilotAccessIssue.Should().BeTrue();
        f.ViewModel.CopilotSetupStatus.Should().BeEmpty();
        f.ViewModel.CopilotSetupSteps.Select(step => step.State).Should().Equal(D, D, D, P);
        f.ViewModel.CopilotAccountStatus.Should().Be("GitHub is not signed in.");
        f.ViewModel.CopilotAccountAction.Should().Be("Sign in with GitHub");
        f.ViewModel.IsCopilotAccountActionAvailable.Should().BeTrue();
        f.ViewModel.HostedModelsEnabled = false;
        await f.ViewModel.PreferenceUpdate;
        f.ViewModel.HasCopilotAccessIssue.Should().BeFalse();
        f.ViewModel.CopilotRenewalRefused.Should().BeTrue();
        f.ViewModel.CopilotAccountAction.Should().Be("Sign out");
        f.ViewModel.HostedModelsEnabled = true;
        await f.ViewModel.PreferenceUpdate;
        f.ViewModel.HasCopilotAccessIssue.Should().BeTrue();
        f.ViewModel.CopilotAccountAction.Should().Be("Sign in with GitHub");
        f.ViewModel.PublishCopilotAccount(false, "Signed out.");
        f.ViewModel.HasCopilotAccessIssue.Should().BeFalse();
        f.ViewModel.CopilotSetupSteps.Select(step => step.State).Should().Equal(D, D, C, P);
        f.ViewModel.CopilotAccountAction.Should().Be("Sign in with GitHub");
        f.ViewModel.PublishCopilotAccount(true, "Signed in.");
        f.ViewModel.HasCopilotAccessIssue.Should().BeFalse();
        f.ViewModel.CopilotRenewalRefused.Should().BeFalse();
        f.ViewModel.CopilotAccountAction.Should().Be("Sign out");
        f.ViewModel.CopilotSetupSteps.Select(step => step.State).Should().Equal(D, D, D, D);
    }

    [Fact]
    public async Task Copilot_account_row_owns_the_status_and_distinguishes_an_unavailable_account()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.ApplyCopilotCliStatus(CopilotCliStatus(DependencyReadiness.Ready));

        f.ViewModel.PublishCopilotAccount(false, "Not signed in.");
        f.ViewModel.CopilotAccountStatus.Should().Be("GitHub is not signed in.");
        f.ViewModel.CanSignOutOfCopilot.Should().BeFalse();
        f.ViewModel.PublishCopilotAccount(false, "Windows Credential Manager is unavailable.", needsAttention: true);
        f.ViewModel.CopilotAccountStatus.Should().Be("Windows Credential Manager is unavailable.");
        f.ViewModel.CopilotSetupStatus.Should().BeEmpty();
        f.ViewModel.PublishCopilotAccount(true, "Signed in to GitHub as octocat.", needsAttention: true);
        f.ViewModel.CanSignOutOfCopilot.Should().BeTrue();
        f.ViewModel.CopilotAccountStatus.Should().Be("Signed in to GitHub as octocat.");
        f.ViewModel.CopilotSetupStatus.Should().BeEmpty();
        Assert.Throws<ArgumentOutOfRangeException>(() => f.ViewModel.PublishCopilotSignInPhase((CopilotSignInPhase)99));
    }

    [Theory]
    [InlineData(CopilotSetupStepState.Pending, "Sign in: not started", true, false, false, false)]
    [InlineData(CopilotSetupStepState.Current, "Sign in: current step", false, true, false, false)]
    [InlineData(CopilotSetupStepState.Done, "Sign in: done", false, false, true, false)]
    [InlineData(CopilotSetupStepState.Failed, "Sign in: didn't finish", false, false, false, true)]
    public void Copilot_setup_step_names_its_state_without_relying_on_colour(
        CopilotSetupStepState state, string name, bool pending, bool current, bool done, bool failed)
    {
        var step = new CopilotSetupStep("Sign in", state, false);

        step.AccessibleName.Should().Be(name);
        (step.IsPending, step.IsCurrent, step.IsDone, step.IsFailed).Should().Be((pending, current, done, failed));
    }
}
