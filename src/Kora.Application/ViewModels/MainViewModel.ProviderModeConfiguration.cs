using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly ProviderModeConfigurationService? providerModeConfiguration;
    private ProviderModeChoice? selectedProviderModeChoice;
    private bool providerModeControlActive;

    public AsyncCommand RefreshProviderModeCommand { get; }
    public AsyncCommand SaveProviderModeCommand { get; }
    public AsyncCommand ResetProviderModeCommand { get; }
    public IReadOnlyList<ProviderModeChoice> ProviderModeChoices => providerModeConfiguration?.Choices ?? [];
    public ProviderModeChoice? SelectedProviderModeChoice
    {
        get => selectedProviderModeChoice;
        set => SetProperty(ref selectedProviderModeChoice, value);
    }
    public bool CanChangeProviderMode => providerModeConfiguration is not null && !disposed
        && IsCallMutationHostEligible && !providerModeControlActive && !IsResponseInteractionPending;
    public bool NeedsProviderModePreparation => providerModeConfiguration is { Choices.Count: 0 } configuration
        && (configuration.Get().Available || configuration.Get().Revision == 0);

    public async Task PrepareProviderModeAsync(Func<bool> presentationCurrent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentationCurrent);
        if (!CanChangeProviderMode || !presentationCurrent()) { return; }
        var admitted = CaptureAudioControlEligibility(RequestOrigin.LocalUi);
        bool Eligible() => !disposed && admitted() && presentationCurrent();
        providerModeControlActive = true;
        OnPropertyChanged(nameof(CanChangeProviderMode));
        try
        {
            await providerModeConfiguration!.RefreshAsync(RequestOrigin.LocalUi, Eligible, cancellationToken);
            if (Eligible()) { SynchronizeProviderModeConfiguration(); }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException or TimeoutException or ArgumentOutOfRangeException)
        {
            ApplicationLog.Error(logger, exception, "Preparing device-local provider mode choices");
            if (!disposed && presentationCurrent())
            { ReportHostInteractionFailure("AI service mode couldn't be read.", "Use Refresh beside AI service mode for new sessions to check the saved mode. Your saved choice is unchanged."); }
        }
        finally
        {
            providerModeControlActive = false;
            SynchronizeProviderModeConfiguration();
        }
    }
    public string ProviderModeConfigurationStatus => providerModeConfiguration is null
        ? "AI service mode settings are unavailable. Your saved choice is unchanged."
        : SettingsText.Describe(providerModeConfiguration.Get(CallPolicyRevision))
            + (providerModeConfiguration.Get().Available && ProviderModeChoices.Count == 0
                ? " To change it, " + ProviderModeConfigurationService.RefreshFromProvidersHeading + "." : string.Empty);

    private void OnProviderModeConfigurationChanged(object? sender, EventArgs args) =>
        uiDispatcher.Post(SynchronizeProviderModeConfiguration);

    private void SynchronizeProviderModeConfiguration()
    {
        if (disposed) { return; }
        // Publish the new choices first: a selector given a choice from a list it has not received yet shows no selection.
        OnPropertyChanged(nameof(ProviderModeChoices));
        SelectedProviderModeChoice = ProviderModeChoices.FirstOrDefault(choice => choice.Mode == providerModeConfiguration!.Get().Desired);
        OnPropertyChanged(nameof(ProviderModeConfigurationStatus));
        OnPropertyChanged(nameof(CanChangeProviderMode));
        OnPropertyChanged(nameof(NeedsProviderModePreparation));
        OnPropertyChanged(nameof(ProviderDefaultPolicyStatus));
    }

    private Task RunNativeProviderModeAsync(AppearanceCommandOperation operation) =>
        ExecuteProviderModeCommandAsync(new(operation), SecurityAuditInitiator.LocalUser,
            operation == AppearanceCommandOperation.Set
                ? SelectedProviderModeChoice ?? throw new InvalidOperationException("Inspect and choose one exact provider mode.")
                : null, settingsPage: true);

    /// <summary>
    /// Runs one provider-mode command. A Settings page action shows its result in the page's status text and presents
    /// only a change that wasn't saved; typed and spoken commands keep their exact readback.
    /// </summary>
    internal async Task ExecuteProviderModeCommandAsync(ProviderModeCommand command, SecurityAuditInitiator initiator,
        ProviderModeChoice? nativeChoice = null, bool settingsPage = false, CancellationToken cancellationToken = default)
    {
        if (!CanChangeProviderMode)
        {
            if (!disposed) { Transcript = "To change the default AI service mode, finish the pending question or approval and use the unlocked window that owns Settings."; }
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            ShowFailure("Clarify the provider setting.", command.Error!);
            return;
        }
        var service = providerModeConfiguration!;
        var origin = OriginalOrigin(initiator);
        if (initiator == SecurityAuditInitiator.VoiceCommand && HostActivity.Current is null) { origin = RequestOrigin.ActivatedVoice; }
        var remainsAdmitted = CaptureAudioControlEligibility(origin);
        bool Eligible() => !disposed && remainsAdmitted();
        var callRevision = CallPolicyRevision;
        providerModeControlActive = true;
        OnPropertyChanged(nameof(CanChangeProviderMode));
        try
        {
            if (nativeChoice is null) { await service.RefreshAsync(origin, Eligible, cancellationToken); }
            var saved = false;
            if (command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                var mode = command.Operation == AppearanceCommandOperation.Reset ? ModelProviderModePreference.Default : command.Value;
                var choice = nativeChoice ?? service.Choices.Single(item => item.Mode == mode);
                saved = await service.SelectAsync(choice, callRevision, origin, initiator, communicationPolicy, Eligible, cancellationToken);
            }
            // A save retires the issued choices; reading the saved mode again keeps the dropdown showing it.
            if (settingsPage && saved) { await service.RefreshAsync(origin, Eligible, cancellationToken); }
            // A refusal also ends this request's admission, so it is reported before that check turns it into a generic failure.
            if (settingsPage && !saved && command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                ReportSettingNotSaved();
                return;
            }
            if (!Eligible()) { throw new InvalidOperationException("Provider-mode host admission changed before presentation."); }
            SynchronizeProviderModeConfiguration();
            // A Settings page result shows in the page's status text; typed and spoken commands present it here.
            if (settingsPage) { return; }
            var result = ProviderModeCommandResult.Serialize(service.Get(callRevision,
                command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset ? saved ? "saved" : "denied" : "observed"));
            if (IsSpeaking)
            {
                Transcript = result;
                PreserveSpokenResponseFailure("Provider preference result is in Settings/transcript; the complete response remains visual.");
            }
            else
            {
                PresentResponse(AssistantState.Information, "Provider configuration.", result, refreshOutput: false);
                forceVisualResponse = true;
                NotifyOutputPolicyChanged();
                if (CanRevealPrivatePresentation) { WindowActionRequested?.Invoke(this, WindowAction.Show); }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException or TimeoutException or ArgumentOutOfRangeException)
        {
            service.HoldUnavailable();
            ApplicationLog.Error(logger, exception, "Inspecting or saving device-local provider mode");
            if (!disposed)
            {
                if (IsSpeaking || IsResponseInteractionPending)
                {
                    Transcript = "Provider preference not confirmed. " + "The cause is unknown. No safe recovery is currently available from this message.";
                    PreserveSpokenResponseFailure("Provider preference not confirmed; the complete response remains visual.");
                }
                else { ShowFailure("Provider preference not confirmed.", "The cause is unknown. No safe recovery is currently available from this message."); }
            }
        }
        finally
        {
            providerModeControlActive = false;
            SynchronizeProviderModeConfiguration();
        }
    }
}
