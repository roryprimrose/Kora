namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<bool> copilotSetupQuiescent = static () => true;
    private Func<bool> ollamaEvaluationQuiescent = static () => true;
    private string copilotAccountStatus = "Not signed in.";
    private bool isCopilotSignedIn;
    public event EventHandler? CopilotAccountSetupRequested;
    public void ConfigureCopilotAccount() => CopilotAccountSetupRequested?.Invoke(this, EventArgs.Empty);
    public void BindCopilotSetupQuiescence(Func<bool> observe) => copilotSetupQuiescent = observe;
    public void BindOllamaEvaluationQuiescence(Func<bool> observe) => ollamaEvaluationQuiescent = observe;

    /// <summary>Content-free GitHub Copilot sign-in and runtime status shown in Settings; never a credential.</summary>
    public string CopilotAccountStatus => copilotAccountStatus;

    /// <summary>Whether the Settings button opens sign-in or sign-out.</summary>
    public bool IsCopilotSignedIn => isCopilotSignedIn;

    public string CopilotAccountAction => isCopilotSignedIn ? "Sign out of GitHub Copilot" : "Sign in with GitHub";

    /// <summary>The native Copilot account owner publishes its current content-free state.</summary>
    public void PublishCopilotAccount(bool signedIn, string status)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        copilotAccountStatus = status;
        isCopilotSignedIn = signedIn;
        OnPropertyChanged(nameof(CopilotAccountStatus));
        OnPropertyChanged(nameof(IsCopilotSignedIn));
        OnPropertyChanged(nameof(CopilotAccountAction));
    }
}
