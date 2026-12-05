using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Configuration.RegisteredSettings;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private StartupPresentationConfigurationService? startupPresentation;
    private StartupPresentationReview? startupPresentationReview;
    private Func<bool> startupPresentationNativeLifetime = static () => false;
    private bool startupPresentationActive;
    private Func<bool>? startupVoiceCurrent;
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
                var candidate = startupPresentationReview ?? throw new InvalidOperationException("Review this exact startup change first.");
                var current = startupVoiceCurrent ?? throw new InvalidOperationException("The original startup command review is unavailable.");
                await startupPresentation.ConfirmAsync(candidate, communicationPolicy, () => Eligible() && current(),
                    CancellationToken.None, origin, initiator);
                startupPresentationReview = null;
                startupVoiceCurrent = null;
            }
            else
            {
                CancelStartupPresentationReview();
                StartupPresentation? value = operation switch
                { StartupVoiceOperation.ReviewTray => StartupPresentation.Tray,
                    StartupVoiceOperation.ReviewWorkspace => StartupPresentation.Workspace, _ => null };
                startupPresentationReview = await startupPresentation.ReviewAsync(value, call, communicationPolicy,
                    Eligible, CancellationToken.None, origin, SpeakExactQuestionAsync);
                startupVoiceCurrent = Eligible;
            }
            if (!Eligible()) { throw new InvalidOperationException("Startup admission changed before presentation."); }
            Transcript = startupPresentationReview?.Description ?? StartupPresentationStatus;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException
            or ArgumentException or OperationCanceledException)
        {
            CancelStartupPresentationReview();
            ApplicationLog.Error(logger, exception, "Controlling reviewed manual startup presentation by original command");
            if (!disposed) { Transcript = "Manual startup presentation not confirmed. " + exception.Message; }
        }
        finally { startupPresentationActive = false; NotifyStartupPresentation(); }
    }
    public AsyncCommand InspectStartupPresentationCommand { get; private set; } = null!;
    public AsyncCommand ReviewTrayStartupCommand { get; private set; } = null!;
    public AsyncCommand ReviewWorkspaceStartupCommand { get; private set; } = null!;
    public AsyncCommand ResetStartupPresentationCommand { get; private set; } = null!;
    public AsyncCommand ConfirmStartupPresentationCommand { get; private set; } = null!;
    public AsyncCommand CancelStartupPresentationCommand { get; private set; } = null!;
    public string StartupPresentationStatus => startupPresentation?.Status ?? "Manual startup presentation is unavailable. No saved intent is assumed.";
    public string StartupPresentationReviewText => startupPresentationReview?.Description ?? "No manual startup presentation change is awaiting confirmation.";
    public bool CanControlStartupPresentation => startupPresentation is not null && !startupPresentationActive
        && IsCallMutationHostEligible && !IsProtectedCall && !IsResponseInteractionPending && startupPresentationNativeLifetime();

    public void BindStartupPresentationNativeLifetime(Func<bool> lifetime)
    {
        startupPresentationNativeLifetime = lifetime;
        CancelStartupPresentationReview();
        NotifyStartupPresentation();
    }

    private void InitializeStartupPresentation(StartupPresentationConfigurationService? service, Func<Func<Task>, AsyncCommand> create)
    {
        startupPresentation = service;
        InspectStartupPresentationCommand = create(() => ControlStartupPresentation(null, inspect: true));
        ReviewTrayStartupCommand = create(() => ControlStartupPresentation(StartupPresentation.Tray));
        ReviewWorkspaceStartupCommand = create(() => ControlStartupPresentation(StartupPresentation.Workspace));
        ResetStartupPresentationCommand = create(() => ControlStartupPresentation(null));
        ConfirmStartupPresentationCommand = create(() => ControlStartupPresentation(null, confirm: true));
        CancelStartupPresentationCommand = create(() => { CancelStartupPresentationReview(); return Task.CompletedTask; });
    }

    private void CancelStartupPresentationReview()
    {
        startupVoiceCurrent = null;
        startupPresentationReview = null;
        startupPresentation?.Cancel();
        OnPropertyChanged(nameof(StartupPresentationReviewText));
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

    private async Task ControlStartupPresentation(StartupPresentation? value, bool inspect = false, bool confirm = false)
    {
        var native = startupPresentationNativeLifetime;
        if (!CanControlStartupPresentation || OriginalOrigin() != RequestOrigin.LocalUi)
        {
            CancelStartupPresentationReview();
            Transcript = "Manual startup presentation requires this native Settings view on the owning unlocked private host, with no active call or pending decision.";
            return;
        }
        var host = CaptureStartupPresentationEligibility();
        bool Eligible() => host() && ReferenceEquals(native, startupPresentationNativeLifetime) && native();
        startupPresentationActive = true;
        NotifyStartupPresentation();
        try
        {
            if (inspect)
            {
                CancelStartupPresentationReview();
                await startupPresentation!.InspectAsync(Eligible, CancellationToken.None);
            }
            else if (confirm)
            {
                var candidate = startupPresentationReview ?? throw new InvalidOperationException("Review this exact startup presentation change first; confirmation is separate.");
                startupPresentationReview = null;
                await startupPresentation!.ConfirmAsync(candidate, communicationPolicy, Eligible, CancellationToken.None);
            }
            else
            {
                CancelStartupPresentationReview();
                startupPresentationReview = await startupPresentation!.ReviewAsync(value, CallPolicyRevision, communicationPolicy, Eligible, CancellationToken.None);
            }
            if (!Eligible()) { throw new InvalidOperationException("Startup presentation admission changed before native readback."); }
            Transcript = startupPresentationReview?.Description ?? StartupPresentationStatus;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException
            or InvalidDataException or OperationCanceledException)
        {
            CancelStartupPresentationReview();
            ApplicationLog.Error(logger, exception, "Controlling reviewed manual startup presentation");
            if (!disposed) { Transcript = "Manual startup presentation not confirmed. " + exception.Message + " Inspect saved intent and audit before manual recovery."; }
        }
        finally
        {
            startupPresentationActive = false;
            NotifyStartupPresentation();
        }
    }

    private void NotifyStartupPresentation()
    {
        OnPropertyChanged(nameof(StartupPresentationStatus));
        OnPropertyChanged(nameof(StartupPresentationReviewText));
        OnPropertyChanged(nameof(CanControlStartupPresentation));
    }
}
