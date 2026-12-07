using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private StartupPresentationConfigurationService? startupPresentation;
    private Func<bool> startupPresentationNativeLifetime = static () => false;
    private bool startupPresentationActive;
    private StartupPresentationChoice? pendingStartupPresentation;
    private string? startupPresentationError;
    private bool startupPresentationRefreshPending;
    // A typed or spoken review stays pending until its separate confirm or cancel command.
    // A typed or spoken startup review and the admission it was made under; the native dropdown keeps neither.
    private (StartupPresentationReview Review, Func<bool> Current)? startupVoiceReview;
    public static IReadOnlyList<string> StartupVoicePhrases { get; } =
        ["review manual startup tray", "review manual startup workspace", "review manual startup reset",
            "confirm manual startup change", "cancel manual startup review"];
    private enum StartupVoiceOperation { ReviewTray, ReviewWorkspace, ReviewReset, Confirm, Cancel }

    private StartupVoiceOperation? ParseStartupVoiceOperation(string text)
    {
        var command = HasCurrentNameActivation(text)
            ? text.Trim()[AssistantName.Length..].TrimStart(',', ' ') : text.Trim();
        for (var index = 0; index < StartupVoicePhrases.Count; index++)
        {
            if (string.Equals(command, StartupVoicePhrases[index], StringComparison.OrdinalIgnoreCase))
            { return (StartupVoiceOperation)index; }
        }
        return null;
    }

    private async Task ExecuteStartupPresentationVoiceAsync(StartupVoiceOperation operation, SecurityAuditInitiator initiator, bool prefixed)
    {
        if (!timingSuggestionWork.IsCompleted)
        { Transcript = "Wait for the current setting operation before startup presentation review."; return; }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        timingSuggestionWork = completion.Task;
        try { await ControlStartupPresentationVoiceAsync(operation, initiator, prefixed); }
        finally { timingSuggestionWork = Task.CompletedTask; completion.SetResult(); }
    }

    private async Task ControlStartupPresentationVoiceAsync(StartupVoiceOperation operation, SecurityAuditInitiator initiator, bool prefixed)
    {
        var origin = OriginalOrigin(initiator);
        if (startupPresentation is null || startupPresentationActive || !IsCallMutationHostEligible || IsProtectedCall
            || IsResponseInteractionPending || origin == RequestOrigin.ActivatedVoice && (!prefixed || !HasVoiceConsent || !IsVoiceEnabled))
        {
            CancelStartupPresentationReview();
            Transcript = "Manual startup review unavailable. Use fresh original input on the owning private host with current voice consent.";
            return;
        }
        var host = CaptureConfigurationControlEligibility(origin);
        var call = CallPolicyRevision;
        var privacy = privacyObservation.Current.TopologyRevision;
        var owner = settingsOwnershipRevision();
        var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var name = AssistantName;
        bool Eligible() => !disposed && host() && IsCallMutationHostEligible && !IsProtectedCall && !IsResponseInteractionPending
            && call == CallPolicyRevision && privacy == privacyObservation.Current.TopologyRevision
            && owner == settingsOwnershipRevision() && binding == Interlocked.Read(ref settingsOwnershipBindingRevision)
            && recovery == Interlocked.Read(ref voiceRecoveryRevision) && string.Equals(name, AssistantName, StringComparison.Ordinal)
            && (origin != RequestOrigin.ActivatedVoice || HasVoiceConsent && IsVoiceEnabled && CallObservation.AllowActivation);
        startupPresentationActive = true;
        NotifyStartupPresentation();
        try
        {
            if (operation == StartupVoiceOperation.Cancel) { CancelStartupPresentationReview(); }
            else if (operation == StartupVoiceOperation.Confirm)
            {
                if (startupVoiceReview is not { } review)
                {
                    Transcript = "Manual startup presentation not confirmed. Review this exact startup change first.";
                    return;
                }
                var (candidate, current) = review;
                await startupPresentation.ConfirmAsync(candidate, communicationPolicy, () => Eligible() && current(),
                    CancellationToken.None, origin, initiator);
                startupVoiceReview = null;
            }
            else
            {
                CancelStartupPresentationReview();
                StartupPresentation? value = operation switch
                { StartupVoiceOperation.ReviewTray => StartupPresentation.Tray,
                    StartupVoiceOperation.ReviewWorkspace => StartupPresentation.Workspace, _ => null };
                var review = await startupPresentation.ReviewAsync(value, call, communicationPolicy,
                    Eligible, CancellationToken.None, origin, SpeakExactQuestionAsync);
                startupVoiceReview = (review, Eligible);
            }
            if (!Eligible()) { throw new InvalidOperationException("Startup admission changed before presentation."); }
            Transcript = startupVoiceReview?.Review.Description ?? startupPresentation.Status;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException
            or ArgumentException or OperationCanceledException)
        {
            CancelStartupPresentationReview();
            ApplicationLog.Error(logger, exception, "Controlling reviewed manual startup presentation by original command");
            if (!disposed) { Transcript = "Manual startup presentation not confirmed. " + "The cause is unknown. No safe recovery is currently available from this message."; }
        }
        finally { startupPresentationActive = false; NotifyStartupPresentation(); }
    }
    public AsyncCommand ResetStartupPresentationCommand { get; private set; } = null!;
    public Task StartupPresentationUpdate { get; private set; } = Task.CompletedTask;
    public IReadOnlyList<StartupPresentationChoice> StartupPresentationChoices => StartupPresentationChoice.All;

    public StartupPresentationChoice? SelectedStartupPresentation
    {
        get => pendingStartupPresentation
            ?? (startupPresentation is { IsKnown: true } service ? StartupPresentationChoice.For(service.Confirmed) : null);
        set
        {
            if (value is null || value == SelectedStartupPresentation) { return; }
            if (!CanChangeStartupPresentation)
            {
                uiDispatcher.Post(() => OnPropertyChanged(nameof(SelectedStartupPresentation)));
                return;
            }
            pendingStartupPresentation = value;
            OnPropertyChanged();
            StartupPresentationUpdate = RunStartupPresentationAsync(value.Value, apply: true);
        }
    }

    public bool CanControlStartupPresentation => startupPresentation is not null && !startupPresentationActive
        && IsCallMutationHostEligible && !IsProtectedCall && !IsResponseInteractionPending && startupPresentationNativeLifetime();
    public bool CanChangeStartupPresentation => CanControlStartupPresentation && startupPresentation!.IsKnown;
    public string? StartupPresentationNote => startupPresentation is null
        ? "This setting isn't available in this app instance. There is no available setup action here." : startupPresentationError;

    public Presentation.SettingsFeedbackActions? StartupPresentationNoteFeedback
    {
        get
        {
            if (startupPresentationError is not { } error) { return null; }
            var lifetime = startupPresentationNativeLifetime;
            return new([new(ResponseActionKind.OpenSettings, "Open startup display", "settings.appearance.startup.presentation")],
                () => !disposed && ReferenceEquals(error, startupPresentationError)
                    && ReferenceEquals(lifetime, startupPresentationNativeLifetime) && lifetime());
        }
    }

    public void BindStartupPresentationNativeLifetime(Func<bool> lifetime)
    {
        startupPresentationNativeLifetime = lifetime;
        CancelStartupPresentationReview();
        NotifyStartupPresentation();
        // Read the saved choice whenever Settings becomes visible so the dropdown shows it without a separate action.
        // Settings binds more than once while presenting; defer so only the settled binding reads, and never cancel a
        // first admission session mid-creation. A rebind during an active operation reads again when it finishes.
        startupPresentationRefreshPending = lifetime();
        if (startupPresentationRefreshPending)
        {
            uiDispatcher.Post(() =>
            {
                if (ReferenceEquals(lifetime, startupPresentationNativeLifetime) && startupPresentationRefreshPending
                    && !startupPresentationActive && !disposed)
                {
                    StartupPresentationUpdate = RunStartupPresentationAsync(null, apply: false);
                }
            });
        }
    }

    private async Task RunStartupPresentationAsync(StartupPresentation? value, bool apply)
    {
        if (!apply) { startupPresentationRefreshPending = false; }
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => ControlStartupPresentation(value, apply));
        while (startupPresentationRefreshPending && CanControlStartupPresentation)
        {
            startupPresentationRefreshPending = false;
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => ControlStartupPresentation(null, apply: false));
        }
    }

    private void InitializeStartupPresentation(StartupPresentationConfigurationService? service, Func<Func<Task>, AsyncCommand> create)
    {
        startupPresentation = service;
        ResetStartupPresentationCommand = create(() =>
        {
            pendingStartupPresentation = StartupPresentationChoice.For(null);
            OnPropertyChanged(nameof(SelectedStartupPresentation));
            return StartupPresentationUpdate = ControlStartupPresentation(null, apply: true);
        });
    }

    private void CancelStartupPresentationReview()
    {
        startupVoiceReview = null;
        startupPresentation?.Cancel();
        pendingStartupPresentation = null;
        OnPropertyChanged(nameof(SelectedStartupPresentation));
    }

    public Func<bool> CaptureStartupPresentationEligibility()
    {
        var initiallyEligible = IsCallMutationHostEligible && !IsProtectedCall && !IsResponseInteractionPending;
        var host = CaptureConfigurationControlEligibility(RequestOrigin.LocalUi);
        var owner = settingsOwnershipRevision();
        var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var input = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var name = assistantNameConfiguration.Get().Revision;
        return () => initiallyEligible && host() && IsCallMutationHostEligible && !IsProtectedCall && !IsResponseInteractionPending
            && CanRevealPrivatePresentation && settingsOwnershipRevision() == owner
            && Interlocked.Read(ref settingsOwnershipBindingRevision) == binding
            && Interlocked.Read(ref workspaceSurfaceInputRevision) == input
            && assistantNameConfiguration.Get().Revision == name;
    }

    private async Task ControlStartupPresentation(StartupPresentation? value, bool apply)
    {
        var native = startupPresentationNativeLifetime;
        if (!CanControlStartupPresentation || OriginalOrigin() != RequestOrigin.LocalUi)
        {
            pendingStartupPresentation = null;
            NotifyStartupPresentation();
            return;
        }
        var service = startupPresentation!;
        var host = CaptureStartupPresentationEligibility();
        bool Eligible() => host() && ReferenceEquals(native, startupPresentationNativeLifetime) && native();
        startupPresentationActive = true;
        startupPresentationError = null;
        NotifyStartupPresentation();
        try
        {
            if (apply)
            {
                service.Cancel();
                var review = await service.ReviewAsync(value, CallPolicyRevision, communicationPolicy, Eligible, CancellationToken.None);
                // Picking the choice is the user's confirmation; it is recorded as its own request, separate from the review.
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                    () => service.ConfirmAsync(review, communicationPolicy, Eligible, CancellationToken.None));
            }
            else { await service.InspectAsync(Eligible, CancellationToken.None); }
            if (!Eligible()) { throw new InvalidOperationException("Startup presentation admission changed before native readback."); }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException
            or InvalidDataException or OperationCanceledException)
        {
            // A read replaced by a newer Settings view is not a failure; the queued read reports the real state.
            if (apply || !startupPresentationRefreshPending)
            {
                ApplicationLog.Error(logger, exception, "Controlling manual startup presentation");
                if (!disposed)
                {
                    startupPresentationError = apply
                        ? $"{AssistantName} couldn't confirm this change. Close and reopen Settings to check it."
                        : $"{AssistantName} couldn't read this setting. Close and reopen Settings to try again.";
                }
            }
        }
        finally
        {
            pendingStartupPresentation = null;
            startupPresentationActive = false;
            NotifyStartupPresentation();
        }
    }

    private void NotifyStartupPresentation()
    {
        OnPropertyChanged(nameof(SelectedStartupPresentation));
        OnPropertyChanged(nameof(StartupPresentationNote));
        OnPropertyChanged(nameof(StartupPresentationNoteFeedback));
        OnPropertyChanged(nameof(CanControlStartupPresentation));
        OnPropertyChanged(nameof(CanChangeStartupPresentation));
    }
}