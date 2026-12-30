using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Configuration;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly SessionRetentionConfigurationService? sessionRetentionConfiguration;
    private int selectedSessionArchiveDays = SessionRetentionSettings.Default.ArchiveDays;
    private int selectedSessionDeleteDays = SessionRetentionSettings.Default.DeleteDays;
    private Func<bool> sessionRetentionNativeLifetime = static () => false;
    private const string CheckSessionLimits = "To check the saved limits, " + SettingsText.RefreshFromActionsMenu + ".";
    private string sessionRetentionStatus = "Session retention is unavailable in this window. The numbers are defaults, not confirmed limits.";
    private SessionRetentionStatusSource sessionRetentionStatusSource;

    private enum SessionRetentionStatusSource { Message, ServiceState, ConfirmedSave }

    public IReadOnlyList<int> SessionRetentionChoices { get; } = Enumerable.Range(1, SessionRetentionSettings.MaximumDays).ToArray();
    public int? SavedSessionArchiveDays => sessionRetentionConfiguration?.Available == true
        ? sessionRetentionConfiguration.Settings.ArchiveDays : null;
    public int? SavedSessionDeleteDays => sessionRetentionConfiguration?.Available == true
        ? sessionRetentionConfiguration.Settings.DeleteDays : null;
    public bool IsSessionRetentionDraftChanged => SavedSessionArchiveDays is { } archive && SavedSessionDeleteDays is { } delete
        && (SelectedSessionArchiveDays != archive || SelectedSessionDeleteDays != delete);
    public int SelectedSessionArchiveDays
    {
        get => selectedSessionArchiveDays;
        set { if (SetProperty(ref selectedSessionArchiveDays, value)) { OnPropertyChanged(nameof(IsSessionRetentionDraftChanged)); } }
    }
    public int SelectedSessionDeleteDays
    {
        get => selectedSessionDeleteDays;
        set { if (SetProperty(ref selectedSessionDeleteDays, value)) { OnPropertyChanged(nameof(IsSessionRetentionDraftChanged)); } }
    }
    public string SessionRetentionStatus
    {
        get => sessionRetentionStatus;
        private set
        {
            sessionRetentionStatusSource = SessionRetentionStatusSource.Message;
            SetProperty(ref sessionRetentionStatus, value);
        }
    }
    public bool CanChangeSessionRetentionNative => sessionRetentionConfiguration is not null
        && CanChangeDiagnosticRetentionNative && sessionRetentionNativeLifetime();
    public AsyncCommand RefreshSessionRetentionCommand { get; }
    public AsyncCommand SaveSessionRetentionCommand { get; }
    public AsyncCommand ResetSessionRetentionCommand { get; }

    public void BindSessionRetentionNativeLifetime(Func<bool> lifetime)
    {
        sessionRetentionPlanner?.Retire("Settings changed or closed. The previous preview was retired.");
        sessionRetentionNativeLifetime = lifetime;
        OnPropertyChanged(nameof(CanChangeSessionRetentionNative));
        NotifySessionRetentionPlan();
    }

    private void SynchronizeSessionRetention()
    {
        if (sessionRetentionConfiguration is null) { return; }
        var limits = sessionRetentionConfiguration.GetDisplayState();
        if (limits.Effective is { } current)
        {
            // Publish both limits together so refreshing a saved pair never previews a half-updated draft.
            selectedSessionArchiveDays = current.ArchiveDays;
            selectedSessionDeleteDays = current.DeleteDays;
        }
        sessionRetentionStatus = DescribeSessionRetention(limits);
        sessionRetentionStatusSource = SessionRetentionStatusSource.ServiceState;
    }

    private static string DescribeSessionRetention(
        (bool Checked, SessionRetentionSettings? Effective, bool UsingDefaults) limits) =>
        limits.Effective is not { } current
            ? (limits.Checked
                ? "Session retention is unavailable. The numbers are defaults, not confirmed limits. "
                : "These are the default limits. Saved limits haven't been checked yet. ") + CheckSessionLimits
            : (limits.UsingDefaults ? "Using the defaults. " : "Saved on this device. ")
                + $"Days of inactivity before archiving: {current.ArchiveDays}. Before deletion: {current.DeleteDays}. "
                + "Applies to new sessions or after activity in an existing session. Existing dates are not changed immediately.";

    private void OnSessionRetentionConfigurationChanged(object? sender, EventArgs args) => uiDispatcher.Post(() =>
    {
        if (!disposed) { PresentSessionRetentionAvailability(); }
    });

    // Typed, spoken and native paths share the service, so status that claims saved limits follows its current
    // availability. Draft values and explicit command outcomes stay as the user last saw them.
    private void PresentSessionRetentionAvailability()
    {
        var limits = sessionRetentionConfiguration!.GetDisplayState();
        if (sessionRetentionStatusSource == SessionRetentionStatusSource.ServiceState
            || sessionRetentionStatusSource == SessionRetentionStatusSource.ConfirmedSave && limits.Effective is null)
        {
            SessionRetentionStatus = DescribeSessionRetention(limits);
            sessionRetentionStatusSource = SessionRetentionStatusSource.ServiceState;
        }
        OnPropertyChanged(nameof(SavedSessionArchiveDays));
        OnPropertyChanged(nameof(SavedSessionDeleteDays));
        OnPropertyChanged(nameof(IsSessionRetentionDraftChanged));
        NotifySessionRetentionPlan();
    }

    private async Task ConfigureSessionRetentionAsync(bool save, bool reset)
    {
        RetireSessionRetentionPolicy();
        sessionRetentionPlanner?.Retire("Checking the current limits discarded the previous preview. The preview did not change any sessions.");
        if (!CanChangeSessionRetentionNative)
        {
            SessionRetentionStatus = $"Open Settings in the active, unlocked {AssistantName} window to change these limits.";
            return;
        }
        var lifetime = sessionRetentionNativeLifetime;
        var hostEligible = CaptureConfigurationControlEligibility(RequestOrigin.LocalUi);
        bool Eligible() => hostEligible() && ReferenceEquals(lifetime, sessionRetentionNativeLifetime) && lifetime();
        try
        {
            sessionRetentionConfiguration!.Observe();
            if (save)
            {
                var settings = reset ? (SessionRetentionSettings?)null : new(SelectedSessionArchiveDays, SelectedSessionDeleteDays);
                if (!await sessionRetentionConfiguration.SaveAsync(settings, communicationPolicy, CallPolicyRevision,
                    Eligible, CancellationToken.None))
                {
                    SessionRetentionStatus = "The change was not allowed because access changed. No settings were changed. " + CheckSessionLimits;
                    return;
                }
            }
            SynchronizeSessionRetention();
            OnPropertyChanged(nameof(SelectedSessionArchiveDays));
            OnPropertyChanged(nameof(SelectedSessionDeleteDays));
            OnPropertyChanged(nameof(SessionRetentionStatus));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or ArgumentOutOfRangeException)
        {
            var recovery = exception is ArgumentOutOfRangeException
                ? "Choose 1 to 365 days for each limit. Deletion must be later than archiving."
                : "The numbers shown aren't confirmed. " + CheckSessionLimits;
            var title = save ? "Session retention change unconfirmed." : "Session retention unavailable.";
            SessionRetentionStatus = title + " " + recovery;
            ApplicationLog.Error(logger, exception, "Configuring future-only session retention");
            ShowFailure(title, "In Settings > Sessions, check Archive and delete inactive sessions. " + recovery);
        }
        finally
        {
            OnPropertyChanged(nameof(SavedSessionArchiveDays));
            OnPropertyChanged(nameof(SavedSessionDeleteDays));
            OnPropertyChanged(nameof(IsSessionRetentionDraftChanged));
            NotifySessionRetentionPlan();
        }
    }
}
