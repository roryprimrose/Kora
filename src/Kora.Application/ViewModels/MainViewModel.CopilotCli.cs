using Kora.Application.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private const string CopilotCliInstallAction = "copilot.cli.install";
    private bool isCopilotCliSetupActive;
    private CancellationTokenSource? copilotCliSetupCancellation;
    private string copilotCliSetupStatus = "Checking the GitHub Copilot CLI.";

    /// <summary>The latest GitHub Copilot CLI readiness item, or null before it has been observed.</summary>
    public DependencyStatus? CopilotCliDependency => Dependencies.FirstOrDefault(status =>
        string.Equals(status.Id, dependencySetup.CopilotCliTaskId, StringComparison.Ordinal));

    /// <summary>Install applies to a missing CLI and Update to an older verified one; an untrusted CLI has no action.</summary>
    public bool ShouldOfferCopilotCliSetup => CopilotCliDependency?.Readiness
        is DependencyReadiness.Missing or DependencyReadiness.Incompatible;

    public string CopilotCliSetupAction => CopilotCliDependency?.Readiness == DependencyReadiness.Incompatible
        ? "Update GitHub Copilot CLI" : "Install GitHub Copilot CLI";

    /// <summary>Signing in needs a verified CLI; signing out is always available. Unobserved state defers to the sign-in window's own check.</summary>
    public bool IsCopilotAccountActionAvailable => IsCopilotSignedIn
        || CopilotCliDependency is null or { Readiness: DependencyReadiness.Ready };

    public bool IsCopilotCliSetupActive
    {
        get => isCopilotCliSetupActive;
        private set
        {
            SetProperty(ref isCopilotCliSetupActive, value);
            NotifySetupAvailability();
        }
    }

    public bool CanInstallCopilotCli => !IsBusy && !IsDependencyCheckActive && !IsCopilotCliSetupActive
        && !IsPowerShellSetupActive && !IsLocalModelSetupActive;

    public string CopilotCliSetupStatus
    {
        get => copilotCliSetupStatus;
        private set
        {
            if (SetProperty(ref copilotCliSetupStatus, value)) { OnPropertyChanged(nameof(CopilotSetupStatus)); }
        }
    }

    /// <summary>Publishes a content-free CLI observation from its Windows owner, for example when Settings opens.</summary>
    public void ApplyCopilotCliStatus(DependencyStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (!string.Equals(status.Id, dependencySetup.CopilotCliTaskId, StringComparison.Ordinal))
        {
            throw new ArgumentException("The status is not the GitHub Copilot CLI readiness item.", nameof(status));
        }
        if (IsCopilotCliSetupActive) { return; }
        UpsertDependencyStatus(status, value => CopilotCliSetupStatus = value);
    }

    public async Task InstallCopilotCliAsync()
    {
        if (!CanInstallCopilotCli)
        {
            throw new InvalidOperationException("GitHub Copilot CLI setup cannot run while another task is active.");
        }

        using var cancellation = new CancellationTokenSource();
        var eligible = CaptureConfigurationControlEligibility(OriginalOrigin());
        copilotCliSetupCancellation = cancellation;
        IsCopilotCliSetupActive = true;
        var audit = CreateAudit(
            SecurityAuditCategory.ResourceWrite,
            CopilotCliInstallAction,
            SecurityAuditInitiator.LocalUser,
            dependencySetup.CopilotCliTaskId);
        try
        {
            await WriteAuditAsync(audit);
            if (!eligible())
            {
                await CompleteAuditAsync(audit, SecurityAuditOutcome.Denied, "setup-admission-changed");
                return;
            }
            var progress = new DispatcherProgress<string>(uiDispatcher, value => CopilotCliSetupStatus = value);
            var status = await dependencySetup.InstallCopilotCliAsync(progress, cancellation.Token);
            UpsertDependencyStatus(status, value => CopilotCliSetupStatus = value);
            await CompleteAuditAsync(audit, SecurityAuditOutcome.Succeeded);
            ShowInformation("GitHub Copilot CLI is ready.", "You can now sign in with GitHub under Settings, Providers.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            await CompleteAuditAsync(audit, SecurityAuditOutcome.Cancelled, "user-cancelled");
            ShowInformation("GitHub Copilot CLI setup cancelled.",
                "Open Readiness and choose Refresh to check what changed before installing or updating again.",
                actions: [new(ResponseActionKind.OpenSettings, "Open readiness settings", "settings.readiness")]);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            await CompleteAuditAsync(audit, SecurityAuditOutcome.Failed, "setup-failed");
            ApplicationLog.Error(logger, exception, "Installing the GitHub Copilot CLI");
            ShowFailure("GitHub Copilot CLI setup failed.",
                "Setup could not be confirmed. Open Readiness and choose Refresh to check what changed before installing or updating again.",
                [new(ResponseActionKind.OpenSettings, "Open readiness settings", "settings.readiness")]);
        }
        finally
        {
            copilotCliSetupCancellation = null;
            IsCopilotCliSetupActive = false;
        }
    }

    private void NotifySetupAvailability()
    {
        OnPropertyChanged(nameof(CanInstallCopilotCli));
        OnPropertyChanged(nameof(CanInstallPowerShell));
        OnPropertyChanged(nameof(CanInstallLocalModel));
        RefreshCommand.NotifyCanExecuteChanged();
    }
}
