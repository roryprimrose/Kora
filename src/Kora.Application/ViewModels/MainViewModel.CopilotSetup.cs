using Kora.Core.Dependencies;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private CopilotSignInPhase copilotSignInPhase;

    public CopilotSignInPhase CopilotSignInPhase => copilotSignInPhase;
    public bool IsCopilotSignInActive => copilotSignInPhase is CopilotSignInPhase.WaitingForApproval or CopilotSignInPhase.Finishing;

    /// <summary>Check the CLI version, install the latest CLI, sign in, then finish setup.</summary>
    public IReadOnlyList<CopilotSetupStep> CopilotSetupSteps
    {
        get
        {
            var cli = CopilotCliDependency?.Readiness;
            var check = cli switch
            {
                null => CopilotSetupStepState.Current,
                DependencyReadiness.Failed => CopilotSetupStepState.Failed,
                _ => CopilotSetupStepState.Done,
            };
            var install = cli switch
            {
                DependencyReadiness.Ready => CopilotSetupStepState.Done,
                DependencyReadiness.Missing or DependencyReadiness.Incompatible => CopilotSetupStepState.Current,
                _ => CopilotSetupStepState.Pending,
            };
            var (signIn, finish) = cli != DependencyReadiness.Ready
                ? (CopilotSetupStepState.Pending, CopilotSetupStepState.Pending)
                : IsCopilotSignedIn
                    ? (CopilotSetupStepState.Done, CopilotRenewalRefused ? CopilotSetupStepState.Pending : CopilotSetupStepState.Done)
                    : copilotSignInPhase switch
                    {
                        CopilotSignInPhase.Finishing => (CopilotSetupStepState.Done, CopilotSetupStepState.Current),
                        CopilotSignInPhase.SignInFailed => (CopilotSetupStepState.Failed, CopilotSetupStepState.Pending),
                        CopilotSignInPhase.FinishFailed => (CopilotSetupStepState.Done, CopilotSetupStepState.Failed),
                        _ => (CopilotSetupStepState.Current, CopilotSetupStepState.Pending),
                    };
            // A ReadOnlyCollection exposes a public indexer, which the Settings step bindings (CopilotSetupSteps[0]) need.
            return Array.AsReadOnly(new CopilotSetupStep[]
            {
                new("Check CLI version", check, false),
                new("Install latest CLI", install, false),
                new("Sign in", signIn, false),
                new("Finish setup", finish, true),
            });
        }
    }

    /// <summary>Only CLI prerequisites belong here. The account row owns sign-in status.</summary>
    public string CopilotSetupStatus => CopilotCliDependency?.Readiness switch
    {
        null or DependencyReadiness.Ready => string.Empty,
        _ => CopilotCliSetupStatus,
    };

    /// <summary>The native sign-in owner reports its progress; the steps follow it.</summary>
    public void PublishCopilotSignInPhase(CopilotSignInPhase phase)
    {
        if (!Enum.IsDefined(phase)) { throw new ArgumentOutOfRangeException(nameof(phase)); }
        copilotSignInPhase = phase;
        OnPropertyChanged(nameof(IsCopilotSignInActive));
        NotifyCopilotSetup();
    }

    private void NotifyCopilotSetup()
    {
        OnPropertyChanged(nameof(CopilotSignInPhase));
        OnPropertyChanged(nameof(CopilotSetupSteps));
        OnPropertyChanged(nameof(CopilotSetupStatus));
    }
}
