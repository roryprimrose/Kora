using Kora.Application.Presentation;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<Task<bool>> claudeShutdown = static () => Task.FromResult(true);
    private string claudeAccountStatus = "Not signed in. Use the sign-in button below to connect this account.";
    private bool isClaudeSignedIn;
    public event EventHandler? ClaudeAccountSetupRequested;
    internal HostedModelAccount ClaudePickerAccount { get; set; }
    internal Func<bool>? OpenClaudeSignIn { get; set; }
    public void ConfigureClaudeAccount() => ClaudeAccountSetupRequested?.Invoke(this, EventArgs.Empty);
    public void BindClaudeShutdown(Func<Task<bool>> shutdown) => claudeShutdown = shutdown;

    /// <summary>Content-free Claude sign-in status shown in Settings; never a credential.</summary>
    public string ClaudeAccountStatus => claudeAccountStatus;

    /// <summary>Whether the Settings button opens sign-in or sign-out.</summary>
    public bool IsClaudeSignedIn => isClaudeSignedIn;

    public string ClaudeAccountAction => isClaudeSignedIn ? "Sign out of Claude" : "Sign in to Claude";

    /// <summary>The native Claude account owner publishes its current content-free state.</summary>
    public void PublishClaudeAccount(bool signedIn, string status)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        claudeAccountStatus = status;
        isClaudeSignedIn = signedIn;
        OnPropertyChanged(nameof(ClaudeAccountStatus));
        OnPropertyChanged(nameof(IsClaudeSignedIn));
        OnPropertyChanged(nameof(ClaudeAccountAction));
    }
}
