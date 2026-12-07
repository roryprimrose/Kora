namespace Kora.Application.ViewModels;

/// <summary>Where GitHub Copilot sign-in is after the CLI is ready; published by the native sign-in owner.</summary>
public enum CopilotSignInPhase
{
    Idle,
    WaitingForApproval,
    Finishing,
    SignInFailed,
    FinishFailed,
}