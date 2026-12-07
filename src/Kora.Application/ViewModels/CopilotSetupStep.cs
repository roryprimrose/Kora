namespace Kora.Application.ViewModels;

/// <summary>One step of the GitHub Copilot setup progress line in Settings, Providers.</summary>
public sealed record CopilotSetupStep(string Title, CopilotSetupStepState State, bool IsLast)
{
    public bool IsPending => State == CopilotSetupStepState.Pending;
    public bool IsCurrent => State == CopilotSetupStepState.Current;
    public bool IsDone => State == CopilotSetupStepState.Done;
    public bool IsFailed => State == CopilotSetupStepState.Failed;

    /// <summary>The step and its state, so screen readers don't depend on colour.</summary>
    public string AccessibleName => Title + ": " + State switch
    {
        CopilotSetupStepState.Done => "done",
        CopilotSetupStepState.Current => "current step",
        CopilotSetupStepState.Failed => "didn't finish",
        _ => "not started",
    };
}