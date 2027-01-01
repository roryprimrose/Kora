using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Tools;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private ISettingsSectionNavigation? settingsSectionNavigation;
    private Func<long> settingsOwnershipRevision = static () => 0;
    private long settingsOwnershipBindingRevision;
    private long settingsNavigationBindingRevision;
    private readonly Lock nativeSettingsFeedbackGate = new();
    private readonly HashSet<Task> nativeSettingsFeedbackOperations = [];
    private bool NativeSettingsFeedbackAdmissionClosed => Volatile.Read(ref disposed)
        || Volatile.Read(ref voluntaryShutdownRunning) || Volatile.Read(ref hostExitRequested)
        || Volatile.Read(ref lifecycleAdmissionClosed);

    public async Task RunNativeSettingsFeedbackOperationAsync(Func<Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (HostActivity.Current?.Request is not { Origin: RequestOrigin.LocalUi, InvocationId: null })
        { throw new InvalidOperationException("Native Settings feedback requires its original local UI request."); }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (nativeSettingsFeedbackGate)
        {
            if (NativeSettingsFeedbackAdmissionClosed)
            { throw new InvalidOperationException("Native Settings feedback cannot start while the host is closing."); }
            nativeSettingsFeedbackOperations.Add(completion.Task);
        }
        try { await operation(); }
        finally
        {
            lock (nativeSettingsFeedbackGate)
            {
                nativeSettingsFeedbackOperations.Remove(completion.Task);
                completion.TrySetResult();
            }
        }
    }

    private Task JoinNativeSettingsFeedbackOperationsAsync()
    {
        lock (nativeSettingsFeedbackGate)
        { return Task.WhenAll(nativeSettingsFeedbackOperations); }
    }

    public void BindSettingsSectionNavigation(ISettingsSectionNavigation? navigation)
    {
        settingsSectionNavigation = navigation;
        Interlocked.Increment(ref settingsNavigationBindingRevision);
    }

    public Task ExecuteSettingsFeedbackActionAsync(ResponseAction action, Func<bool> sourceCurrent,
        CancellationToken token = default) => ExecuteSettingsFeedbackActionAsync(action, sourceCurrent, null, token);

    internal Task ExecuteSettingsFeedbackActionAsync(ResponseAction action, Func<bool> sourceCurrent,
        Action? navigating, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(sourceCurrent);
        if (!HostActivity.HasScope)
        {
            Transcript = action.Kind == ResponseActionKind.OpenDiagnostics
                ? "Diagnostics did not open. Use the link in the current visible message in the unlocked app."
                : "Settings were not opened. Use the link in the current visible message in the unlocked app.";
            return Task.CompletedTask;
        }
        var request = HostActivity.RequireCurrent().Request;
        if (request.Origin != RequestOrigin.LocalUi || request.InvocationId is not null)
        {
            Transcript = action.Kind == ResponseActionKind.OpenDiagnostics
                ? "Diagnostics did not open. Use the link in the current visible message in the unlocked app."
                : "Settings were not opened. Use the link in the current visible message in the unlocked app.";
            return Task.CompletedTask;
        }
        return action.Kind == ResponseActionKind.OpenDiagnostics && action.IsDiagnosticNavigation
            ? ExecuteDiagnosticsFeedbackAsync(action, sourceCurrent, navigating, token)
            : ExecuteSettingsFeedbackCoreAsync(action, sourceCurrent, navigating, token);
    }

    private async Task ExecuteSettingsFeedbackCoreAsync(ResponseAction action, Func<bool> sourceCurrent,
        Action? navigating, CancellationToken token)
    {
        const string unavailable = "Settings were not opened because the message or app access changed. Use a current Settings link in the unlocked app. No setting or permission changed.";
        var input = CaptureManualCallInput(RequestOrigin.LocalUi, CallPolicyRevision);
        var privacy = privacyObservation.Current.TopologyRevision;
        var revision = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var initiallyAdmitted = sourceCurrent() && CanUseSettingsFeedback;
        bool Current() => initiallyAdmitted && sourceCurrent() && CanUseSettingsFeedback && input.Eligible()
            && input.Revision == CallPolicyRevision && privacyObservation.Current.TopologyRevision == privacy
            && revision == Interlocked.Read(ref workspaceSurfaceInputRevision);
        if (action.Kind != ResponseActionKind.OpenSettings || !SettingsNavigationTool.IsValidNamespace(action.SettingsPath)
            || !Current())
        {
            Transcript = unavailable;
            return;
        }
        try
        {
            await ShowSettingFilterAsync(action.SettingsPath!, Current, navigating, token);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Opening Settings from current feedback");
            if (Current() && !token.IsCancellationRequested)
            { Transcript = "The requested Settings section could not be confirmed. Use the Settings tree in the current unlocked app. No setting or permission changed."; }
        }
    }

    private bool CanUseSettingsFeedback => !NativeSettingsFeedbackAdmissionClosed
        && CanRevealPrivatePresentation && IsCallMutationHostEligible
        && !IsProtectedCall && !IsBusy && !IsResponseInteractionPending
        && responseReadDecisionsEligible() && ClipboardPreview is null
        && FileReview is null && FolderReview is null && FileRevision is null && FolderRevision is null
        && providerFieldPreview is null && auditImpactPreview?.Get().ProposedDays is null
        && diagnosticImpactPreview?.Get().ProposedDays is null && sessionRetentionPlanner?.Get().Proposed is null;

    private Func<bool> CaptureSettingsFeedbackSource()
    {
        var owner = settingsOwnershipRevision();
        var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var name = assistantNameConfiguration.Get().Revision;
        var privacy = privacyObservation.Current.TopologyRevision;
        var call = CallPolicyRevision;
        return () => settingsOwnershipRevision() == owner
            && Interlocked.Read(ref settingsOwnershipBindingRevision) == binding
            && assistantNameConfiguration.Get().Revision == name
            && privacyObservation.Current.TopologyRevision == privacy && CallPolicyRevision == call;
    }

    private async Task ExecuteSettingsSectionCommand(SettingsSectionCommand command, string original,
        SecurityAuditInitiator initiator, ManualCallInput? originalInput)
    {
        var origin = OriginalOrigin(initiator);
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || initiator is not (SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || !isAssistantNameAvailable
            || origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(original))
        {
            ReportSettingsCommandFeedback($"Settings were not opened from this request. Type the command yourself, or start a new voice command with {AssistantName}. If the name is unavailable, review the assistant name.",
                "settings.speech-audio.input.name");
            return;
        }
        if (command.Section is null && command.Filter is null)
        {
            ReportSettingsCommandFeedback("Choose a Settings page, group or full setting ID. " + SettingsSectionCommand.Syntax,
                "settings");
            return;
        }
        var presenter = settingsSectionNavigation;
        if (presenter is null)
        {
            Transcript = "The Settings window is unavailable in this app session. No setting changed. Use Documentation for recovery guidance.";
            return;
        }
        var input = originalInput ?? CaptureManualCallInput(origin, CallPolicyRevision);
        var ownerRevision = settingsOwnershipRevision();
        var ownerBinding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var nameRevision = assistantNameConfiguration.Get().Revision;
        var navigationBinding = Interlocked.Read(ref settingsNavigationBindingRevision);
        bool Admitted() => input.Origin == origin && input.Eligible()
            && CanRevealPrivatePresentation && settingsOwnershipRevision() == ownerRevision
            && Interlocked.Read(ref settingsOwnershipBindingRevision) == ownerBinding
            && assistantNameConfiguration.Get().Revision == nameRevision
            && navigationBinding == Interlocked.Read(ref settingsNavigationBindingRevision)
            && ReferenceEquals(presenter, settingsSectionNavigation);
        try
        {
            await NavigateSettingsAsync(presenter, command.Section, command.Filter, Admitted, null, CancellationToken.None);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Navigating the native Settings section");
            Transcript = "Settings could not be confirmed open. No setting or permission changed. Use Settings from the unlocked app; if it still cannot open, use Documentation for recovery guidance.";
        }
    }

    public Task ShowSettingFilterAsync(string query, Func<bool> admitted, CancellationToken token) =>
        ShowSettingFilterAsync(query, admitted, null, token);

    private Task ShowSettingFilterAsync(string query, Func<bool> admitted, Action? navigating, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(admitted);
        if (!SettingsNavigationTool.IsValidQuery(query)) { throw new ArgumentException("Invalid settings search filter.", nameof(query)); }
        var presenter = settingsSectionNavigation
            ?? throw new InvalidOperationException("The native Settings presenter is not bound.");
        var ownerRevision = settingsOwnershipRevision();
        var ownerBinding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var callRevision = CallPolicyRevision;
        var nameRevision = assistantNameConfiguration.Get().Revision;
        var navigationBinding = Interlocked.Read(ref settingsNavigationBindingRevision);
        bool Current() => admitted() && !token.IsCancellationRequested && CanRevealPrivatePresentation && IsHostInputEligible
            && settingsOwnershipRevision() == ownerRevision
            && Interlocked.Read(ref settingsOwnershipBindingRevision) == ownerBinding
            && CallPolicyRevision == callRevision && assistantNameConfiguration.Get().Revision == nameRevision
            && navigationBinding == Interlocked.Read(ref settingsNavigationBindingRevision)
            && ReferenceEquals(presenter, settingsSectionNavigation);
        return NavigateSettingsAsync(presenter, null, query.Trim(), Current, navigating, token);
    }

    private async Task NavigateSettingsAsync(ISettingsSectionNavigation presenter, SettingsSection? section,
        string? query, Func<bool> admitted, Action? navigating, CancellationToken token)
    {
        var origin = HostActivity.RequireCurrent().Request.Origin;
        var continuation = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Presentation, origin);
        var nativeLifetime = presenter.CaptureLifetime();
        await uiDispatcher.InvokeAsync(() =>
        {
            using var activity = continuation();
            if (token.IsCancellationRequested)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                token.ThrowIfCancellationRequested();
            }
            if (!admitted() || !nativeLifetime())
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                throw new OperationCanceledException("Settings navigation lost its original host or native lifetime.");
            }
            try
            {
                // Only the admitted synchronous navigation may hide its originating native view.
                navigating?.Invoke();
                if (query is not null) { presenter.ShowFilter(query, admitted); }
                else { presenter.Navigate(section!.Value, admitted); }
                if (!admitted() || !nativeLifetime()) { throw new InvalidOperationException("Settings navigation admission changed."); }
                Transcript = "Settings opened. No setting or permission changed.";
                activity.Complete(HostOperationOutcome.Completed);
            }
            catch
            {
                activity.Complete(HostOperationOutcome.Failed);
                throw;
            }
            return Task.CompletedTask;
        });
    }
}
