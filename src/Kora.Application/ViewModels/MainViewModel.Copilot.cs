using Kora.Application.Presentation;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<bool> copilotSetupQuiescent = static () => true;
    private const string GitHubSignedOut = "GitHub is not signed in.";
    private string copilotAccountStatus = GitHubSignedOut;
    private bool isCopilotSignedIn;
    public event EventHandler? CopilotAccountSetupRequested;
    internal event Action<Func<bool>>? CopilotSettingsActionRequested;
    internal HostedModelAccount CopilotPickerAccount { get; set; }
    internal Func<bool>? OpenCopilotSignInSettings { get; set; }
    public void ConfigureCopilotAccount() => CopilotAccountSetupRequested?.Invoke(this, EventArgs.Empty);

    internal void ConfigureCopilotAccountFromSettings(Func<bool> current)
    {
        ArgumentNullException.ThrowIfNull(current);
        CopilotSettingsActionRequested?.Invoke(current);
    }

    public void BindCopilotSetupQuiescence(Func<bool> observe) => copilotSetupQuiescent = observe;

    /// <summary>Content-free GitHub Copilot sign-in and runtime status shown in Settings; never a credential.</summary>
    public string CopilotAccountStatus => HasCopilotAccessIssue ? GitHubSignedOut : copilotAccountStatus;

    /// <summary>Whether the broker has a saved account, even if its access needs to be restored.</summary>
    public bool IsCopilotSignedIn => isCopilotSignedIn;
    public bool CopilotRenewalRefused { get; private set; }
    public bool HasCopilotAccessIssue => HostedModelsEnabled && CopilotRenewalRefused;

    public bool CanSignOutOfCopilot => IsCopilotSignedIn && !HasCopilotAccessIssue;
    public string CopilotAccountAction => CanSignOutOfCopilot ? "Sign out" : "Sign in with GitHub";

    private void NotifyCopilotAccountAction()
    {
        OnPropertyChanged(nameof(HasCopilotAccessIssue));
        OnPropertyChanged(nameof(CopilotAccountStatus));
        OnPropertyChanged(nameof(CanSignOutOfCopilot));
        OnPropertyChanged(nameof(CopilotAccountAction));
        OnPropertyChanged(nameof(IsCopilotAccountActionAvailable));
    }

    /// <summary>
    /// The native Copilot account owner publishes its current content-free state. <paramref name="needsAttention"/> marks a
    /// signed-out status the user must act on, such as an expired sign-in, rather than the ordinary "Not signed in".
    /// </summary>
    public void PublishCopilotAccount(bool signedIn, string status, bool needsAttention = false, bool renewalRefused = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        copilotAccountStatus = signedIn || needsAttention ? status : GitHubSignedOut;
        isCopilotSignedIn = signedIn;
        CopilotRenewalRefused = signedIn && renewalRefused;
        OnPropertyChanged(nameof(CopilotRenewalRefused));
        OnPropertyChanged(nameof(IsCopilotSignedIn));
        NotifyCopilotAccountAction();
        NotifyCopilotSetup();
    }
}
