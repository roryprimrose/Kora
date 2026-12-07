using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private LogonStartupConfigurationService? logonStartup;
    private LogonStartupReview? logonStartupReview;
    private Func<bool> logonStartupNativeLifetime = static () => false;
    private bool logonStartupActive;
    private bool? pendingLogonStartup;
    private string? logonStartupError;
    private bool logonStartupRefreshPending;
    public AsyncCommand ResetLogonStartupCommand { get; private set; } = null!;
    public Task LogonStartupUpdate { get; private set; } = Task.CompletedTask;
    public bool CanControlLogonStartup => logonStartup is not null && !disposed && !logonStartupActive
        && IsCallMutationHostEligible && !IsResponseInteractionPending;
    public bool CanControlLogonStartupNative => CanControlLogonStartup && logonStartupNativeLifetime();
    public bool CanChangeLogonStartup => CanControlLogonStartupNative && logonStartup!.Get().Available;

    /// <summary>Whether Windows currently starts Kora at sign-in, or the value being applied.</summary>
    public bool IsLogonStartupEnabled
    {
        get => pendingLogonStartup ?? logonStartup?.Get().Effective == true;
        set
        {
            if (value == IsLogonStartupEnabled) { return; }
            if (!CanChangeLogonStartup)
            {
                uiDispatcher.Post(() => OnPropertyChanged(nameof(IsLogonStartupEnabled)));
                return;
            }
            pendingLogonStartup = value;
            OnPropertyChanged();
            LogonStartupUpdate = RunLogonStartupNativeAsync(true, value);
        }
    }

    public string? LogonStartupNote
    {
        get
        {
            if (logonStartup is null) { return "Starting automatically isn't available in this app instance. There is no available setup action here."; }
            var observed = logonStartup.Get();
            return logonStartupError ?? (observed.Available ? null : observed.Error);
        }
    }

    public Presentation.SettingsFeedbackActions? LogonStartupNoteFeedback
    {
        get
        {
            if (logonStartupError is not { } error) { return null; }
            var lifetime = logonStartupNativeLifetime;
            return new([new(ResponseActionKind.OpenSettings, "Open automatic startup", "settings.appearance.startup.autostart")],
                () => !disposed && ReferenceEquals(error, logonStartupError)
                    && ReferenceEquals(lifetime, logonStartupNativeLifetime) && lifetime());
        }
    }

    public void BindLogonStartupNativeLifetime(Func<bool> lifetime)
    {
        logonStartupNativeLifetime = lifetime;
        CancelLogonStartupReview();
        pendingLogonStartup = null;
        NotifyLogonStartup();
        // Read the Windows registration whenever Settings becomes visible so the checkbox shows it without a separate action.
        // Settings binds more than once while presenting; defer so only the settled binding reads, and never cancel a
        // first admission session mid-creation. A rebind during an active operation reads again when it finishes.
        logonStartupRefreshPending = lifetime();
        if (logonStartupRefreshPending)
        {
            uiDispatcher.Post(() =>
            {
                if (ReferenceEquals(lifetime, logonStartupNativeLifetime) && logonStartupRefreshPending
                    && !logonStartupActive && !disposed)
                {
                    LogonStartupUpdate = RunLogonStartupNativeAsync(false, null);
                }
            });
        }
    }

    private async Task RunLogonStartupNativeAsync(bool apply, bool? value)
    {
        if (!apply) { logonStartupRefreshPending = false; }
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => ChangeLogonStartupNative(apply, value));
        while (logonStartupRefreshPending && CanControlLogonStartupNative)
        {
            logonStartupRefreshPending = false;
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => ChangeLogonStartupNative(false, null));
        }
    }

    private void InitializeLogonStartup(LogonStartupConfigurationService? service, Func<Func<Task>, AsyncCommand> create)
    {
        logonStartup = service;
        ResetLogonStartupCommand = create(() =>
        {
            pendingLogonStartup = false;
            OnPropertyChanged(nameof(IsLogonStartupEnabled));
            return LogonStartupUpdate = ChangeLogonStartupNative(true, null);
        });
    }

    private void CancelLogonStartupReview()
    {
        logonStartupReview = null;
        logonStartup?.Cancel();
    }

    private Func<bool> CaptureLogonStartupEligibility(SecurityAuditInitiator initiator, RequestOrigin origin,
        ManualCallInput input, Func<bool> admittingInput)
    {
        var native = logonStartupNativeLifetime;
        var host = CaptureConfigurationControlEligibility(origin);
        var owner = settingsOwnershipRevision();
        var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var name = assistantNameConfiguration.Get().Revision;
        return () => !disposed && host() && (!admittingInput() || input.Eligible()) && CanRevealPrivatePresentation
            && settingsOwnershipRevision() == owner && Interlocked.Read(ref settingsOwnershipBindingRevision) == binding
            && assistantNameConfiguration.Get().Revision == name
            && (initiator != SecurityAuditInitiator.LocalUser || ReferenceEquals(native, logonStartupNativeLifetime) && native());
    }

    /// <summary>Settings reads the registration, or applies one checkbox change with its audited review and confirmation together.</summary>
    private async Task ChangeLogonStartupNative(bool apply, bool? value)
    {
        if (!CanControlLogonStartupNative)
        {
            pendingLogonStartup = null;
            NotifyLogonStartup();
            return;
        }
        var service = logonStartup!;
        var origin = OriginalOrigin();
        var eligible = CaptureLogonStartupEligibility(SecurityAuditInitiator.LocalUser, origin,
            CaptureManualCallInput(origin, CallPolicyRevision), static () => true);
        logonStartupActive = true;
        logonStartupError = null;
        NotifyLogonStartup();
        try
        {
            CancelLogonStartupReview();
            if (!apply) { await service.InspectAsync(origin, eligible, CancellationToken.None); }
            else
            {
                var review = await service.ReviewAsync(value, origin, CallPolicyRevision, communicationPolicy, eligible, CancellationToken.None);
                if (!await service.ConfirmAsync(review, origin, SecurityAuditInitiator.LocalUser, communicationPolicy, eligible, CancellationToken.None))
                { throw new InvalidOperationException("The call/channel policy denied the startup change."); }
            }
            if (!eligible()) { throw new InvalidOperationException("Startup host admission changed before presentation."); }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            // A read replaced by a newer Settings view is not a failure; the queued read reports the real state.
            if (apply || !logonStartupRefreshPending)
            {
                ApplicationLog.Error(logger, exception, "Controlling Windows logon startup from Settings");
                if (!disposed && apply) { logonStartupError = $"{AssistantName} couldn't confirm this change. Close and reopen Settings to check it."; }
            }
        }
        finally
        {
            pendingLogonStartup = null;
            logonStartupActive = false;
            NotifyLogonStartup();
        }
    }

    private async Task ExecuteLogonStartup(LogonStartupOperation operation, SecurityAuditInitiator initiator,
        ManualCallInput? originalInput)
    {
        if (operation == LogonStartupOperation.Cancel)
        {
            CancelLogonStartupReview();
            Transcript = "Startup review cancelled. No new registration or preference write was requested.";
            return;
        }
        if (operation == LogonStartupOperation.Invalid || !CanControlLogonStartup)
        {
            CancelLogonStartupReview();
            Transcript = "Start at logon unavailable or input not accepted. Use the owning unlocked host with no pending decision. " + LogonStartupCommand.Syntax;
            return;
        }
        var service = logonStartup!;
        var origin = OriginalOrigin(initiator);
        var input = originalInput ?? CaptureManualCallInput(origin, CallPolicyRevision);
        var admittingInput = true;
        var eligible = CaptureLogonStartupEligibility(initiator, origin, input, () => admittingInput);
        string? failureReason = null;
        logonStartupActive = true;
        NotifyLogonStartup();
        try
        {
            if (operation == LogonStartupOperation.Inspect)
            {
                CancelLogonStartupReview();
                await service.InspectAsync(origin, eligible, CancellationToken.None);
            }
            else if (operation == LogonStartupOperation.Confirm)
            {
                if (logonStartupReview is not { } candidate)
                {
                    failureReason = "Review this exact change first; confirmation is separate.";
                    throw new InvalidOperationException(failureReason);
                }
                logonStartupReview = null;
                var accepted = await service.ConfirmAsync(candidate, origin, initiator, communicationPolicy, eligible, CancellationToken.None);
                if (!accepted)
                {
                    failureReason = "The current call rules denied this startup change. Review call settings, then review and confirm the startup change again.";
                    throw new InvalidOperationException(failureReason);
                }
            }
            else
            {
                CancelLogonStartupReview();
                logonStartupReview = await service.ReviewAsync(operation == LogonStartupOperation.Reset ? null
                    : operation == LogonStartupOperation.Enable, origin, CallPolicyRevision, communicationPolicy, eligible, CancellationToken.None);
            }
            if (!eligible())
            {
                failureReason = "The app's access changed before the result could be shown. The saved outcome is uncertain.";
                throw new InvalidOperationException(failureReason);
            }
            Transcript = logonStartupReview?.Description ?? service.Get().Description;
            // A separate voice confirmation has its own freshly admitted capture generation.
            admittingInput = false;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            CancelLogonStartupReview();
            ApplicationLog.Error(logger, exception, "Controlling reviewed Windows logon startup");
            if (!disposed)
            {
                ReportTranscriptFeedback("Start at logon not confirmed. " + (failureReason ?? "The cause is unknown.")
                    + " Inspect the Windows startup registration, saved startup choice and audit records before making another change.",
                    actions: [new(ResponseActionKind.OpenSettings, "Open automatic startup", "settings.appearance.startup.autostart")]);
            }
        }
        finally
        {
            logonStartupActive = false;
            NotifyLogonStartup();
        }
    }

    private void NotifyLogonStartup()
    {
        OnPropertyChanged(nameof(IsLogonStartupEnabled));
        OnPropertyChanged(nameof(LogonStartupNote));
        OnPropertyChanged(nameof(LogonStartupNoteFeedback));
        OnPropertyChanged(nameof(CanControlLogonStartup));
        OnPropertyChanged(nameof(CanControlLogonStartupNative));
        OnPropertyChanged(nameof(CanChangeLogonStartup));
    }
}